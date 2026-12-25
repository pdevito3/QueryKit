namespace QueryKit.Operators;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Binding;
using Configuration;
using Exceptions;
using Trees;

/// <summary>A comparison of a filter, such as <c>==</c>. Two operators are equal when their <see cref="Value"/> is equal, so <c>==</c> equals <c>==*</c>.</summary>
public sealed class ComparisonOperator : IEquatable<ComparisonOperator>, IComparable<ComparisonOperator>
{
    public const char CaseSensitiveAppendix = '*';
    public const char AllPrefix = '%';

    // Indexed by Value
    private static readonly string[] Names =
    [
        "==", "!=", ">", "<", ">=", "<=", "@=", "_=", "_-=", "!@=", "!_=", "!_-=",
        "^^", "~~", "!~", "#==", "#!=", "#>", "#<", "#>=", "#<=", "^$", "!^$", "!^^"
    ];

    private static readonly ComparisonOperator[] Instances = CreateInstances();

    public static readonly ComparisonOperator CaseSensitiveEqualsOperator = Get(OperatorValue.Equal);
    public static readonly ComparisonOperator CaseSensitiveNotEqualsOperator = Get(OperatorValue.NotEqual);
    public static readonly ComparisonOperator CaseSensitiveGreaterThanOperator = Get(OperatorValue.GreaterThan);
    public static readonly ComparisonOperator CaseSensitiveLessThanOperator = Get(OperatorValue.LessThan);
    public static readonly ComparisonOperator CaseSensitiveGreaterThanOrEqualOperator = Get(OperatorValue.GreaterThanOrEqual);
    public static readonly ComparisonOperator CaseSensitiveLessThanOrEqualOperator = Get(OperatorValue.LessThanOrEqual);
    public static readonly ComparisonOperator CaseSensitiveContainsOperator = Get(OperatorValue.Contains);
    public static readonly ComparisonOperator CaseSensitiveStartsWithOperator = Get(OperatorValue.StartsWith);
    public static readonly ComparisonOperator CaseSensitiveEndsWithOperator = Get(OperatorValue.EndsWith);
    public static readonly ComparisonOperator CaseSensitiveNotContainsOperator = Get(OperatorValue.NotContains);
    public static readonly ComparisonOperator CaseSensitiveNotStartsWithOperator = Get(OperatorValue.NotStartsWith);
    public static readonly ComparisonOperator CaseSensitiveNotEndsWithOperator = Get(OperatorValue.NotEndsWith);
    public static readonly ComparisonOperator CaseSensitiveInOperator = Get(OperatorValue.In);
    public static readonly ComparisonOperator CaseSensitiveNotInOperator = Get(OperatorValue.NotIn);
    public static readonly ComparisonOperator CaseSensitiveSoundsLikeOperator = Get(OperatorValue.SoundsLike);
    public static readonly ComparisonOperator CaseSensitiveDoesNotSoundLikeOperator = Get(OperatorValue.DoesNotSoundLike);
    public static readonly ComparisonOperator CaseSensitiveHasCountEqualToOperator = Get(OperatorValue.CountEqual);
    public static readonly ComparisonOperator CaseSensitiveHasCountNotEqualToOperator = Get(OperatorValue.CountNotEqual);
    public static readonly ComparisonOperator CaseSensitiveHasCountGreaterThanOperator = Get(OperatorValue.CountGreaterThan);
    public static readonly ComparisonOperator CaseSensitiveHasCountLessThanOperator = Get(OperatorValue.CountLessThan);
    public static readonly ComparisonOperator CaseSensitiveHasCountGreaterThanOrEqualOperator = Get(OperatorValue.CountGreaterThanOrEqual);
    public static readonly ComparisonOperator CaseSensitiveHasCountLessThanOrEqualOperator = Get(OperatorValue.CountLessThanOrEqual);
    public static readonly ComparisonOperator CaseSensitiveHasOperator = Get(OperatorValue.Has);
    public static readonly ComparisonOperator CaseSensitiveDoesNotHaveOperator = Get(OperatorValue.DoesNotHave);

    private ComparisonOperator(int value, bool caseInsensitive, bool usesAll)
    {
        Value = value;
        CaseInsensitive = caseInsensitive;
        UsesAll = usesAll;
    }

    /// <summary>Each operator once, with no flags.</summary>
    public static IReadOnlyCollection<ComparisonOperator> List { get; } = Array.AsReadOnly(Instances[..Names.Length]);

    public string Name => Names[Value];

    public int Value { get; }

    public bool CaseInsensitive { get; }

    public bool UsesAll { get; }

    internal bool TakesList => Value is OperatorValue.In or OperatorValue.NotIn;

    /// <summary>True for <c>!=</c> and for each operator that starts with <c>!</c>.</summary>
    internal bool IsNegative
        => Value is OperatorValue.NotEqual or OperatorValue.CountNotEqual or OperatorValue.DoesNotHave or OperatorValue.NotIn or OperatorValue.DoesNotSoundLike
            or >= OperatorValue.NotContains and <= OperatorValue.NotEndsWith;

    internal bool IsEquality => Value is OperatorValue.Equal or OperatorValue.NotEqual;

    internal ExpressionType Kind => Value switch
    {
        OperatorValue.NotEqual or OperatorValue.CountNotEqual => ExpressionType.NotEqual,
        OperatorValue.GreaterThan or OperatorValue.CountGreaterThan => ExpressionType.GreaterThan,
        OperatorValue.LessThan or OperatorValue.CountLessThan => ExpressionType.LessThan,
        OperatorValue.GreaterThanOrEqual or OperatorValue.CountGreaterThanOrEqual => ExpressionType.GreaterThanOrEqual,
        OperatorValue.LessThanOrEqual or OperatorValue.CountLessThanOrEqual => ExpressionType.LessThanOrEqual,
        _ => ExpressionType.Equal
    };

    /// <summary>True when the operator calls a method of the text on each side, so neither side can be the null of a filter.</summary>
    internal bool NeedsText(bool isText)
        => IsStringComparisonOperator() || CaseInsensitive && isText && (IsEquality || Value is OperatorValue.Has or OperatorValue.DoesNotHave);

    public static ComparisonOperator EqualsOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.Equal, caseInsensitive, usesAll);
    public static ComparisonOperator NotEqualsOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.NotEqual, caseInsensitive, usesAll);
    public static ComparisonOperator GreaterThanOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.GreaterThan, caseInsensitive, usesAll);
    public static ComparisonOperator LessThanOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.LessThan, caseInsensitive, usesAll);
    public static ComparisonOperator GreaterThanOrEqualOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.GreaterThanOrEqual, caseInsensitive, usesAll);
    public static ComparisonOperator LessThanOrEqualOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.LessThanOrEqual, caseInsensitive, usesAll);
    public static ComparisonOperator ContainsOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.Contains, caseInsensitive, usesAll);
    public static ComparisonOperator StartsWithOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.StartsWith, caseInsensitive, usesAll);
    public static ComparisonOperator EndsWithOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.EndsWith, caseInsensitive, usesAll);
    public static ComparisonOperator NotContainsOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.NotContains, caseInsensitive, usesAll);
    public static ComparisonOperator NotStartsWithOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.NotStartsWith, caseInsensitive, usesAll);
    public static ComparisonOperator NotEndsWithOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.NotEndsWith, caseInsensitive, usesAll);
    public static ComparisonOperator InOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.In, caseInsensitive, usesAll);
    public static ComparisonOperator NotInOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.NotIn, caseInsensitive, usesAll);
    public static ComparisonOperator SoundsLikeOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.SoundsLike, caseInsensitive, usesAll);
    public static ComparisonOperator DoesNotSoundLikeOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.DoesNotSoundLike, caseInsensitive, usesAll);
    public static ComparisonOperator HasCountEqualToOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.CountEqual, caseInsensitive, usesAll);
    public static ComparisonOperator HasCountNotEqualToOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.CountNotEqual, caseInsensitive, usesAll);
    public static ComparisonOperator HasCountGreaterThanOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.CountGreaterThan, caseInsensitive, usesAll);
    public static ComparisonOperator HasCountLessThanOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.CountLessThan, caseInsensitive, usesAll);
    public static ComparisonOperator HasCountGreaterThanOrEqualOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.CountGreaterThanOrEqual, caseInsensitive, usesAll);
    public static ComparisonOperator HasCountLessThanOrEqualOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.CountLessThanOrEqual, caseInsensitive, usesAll);
    public static ComparisonOperator HasOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.Has, caseInsensitive, usesAll);
    public static ComparisonOperator DoesNotHaveOperator(bool caseInsensitive = false, bool usesAll = false) => Get(OperatorValue.DoesNotHave, caseInsensitive, usesAll);

    public static ComparisonOperator GetByOperatorString(string op, bool caseInsensitive = false, bool usesAll = false)
        => TryFromName(op, out var found) ? Get(found.Value, caseInsensitive, usesAll) : throw NotSupported(op);

    public static ComparisonOperator FromName(string name, bool ignoreCase = false)
        => TryFromName(name, ignoreCase, out var found) ? found : throw NotSupported(name);

    public static bool TryFromName(string? name, [NotNullWhen(true)] out ComparisonOperator? result) => TryFromName(name, false, out result);

    public static bool TryFromName(string? name, bool ignoreCase, [NotNullWhen(true)] out ComparisonOperator? result)
    {
        // The names hold no letters, so the case makes no difference
        var value = Array.IndexOf(Names, name);
        result = value < 0 ? null : Get(value);
        return result is not null;
    }

    public static ComparisonOperator FromValue(int value) => TryFromValue(value, out var found) ? found : throw NotSupported($"{value}");

    public static ComparisonOperator FromValue(int value, ComparisonOperator defaultValue) => TryFromValue(value, out var found) ? found : defaultValue;

    public static bool TryFromValue(int value, [NotNullWhen(true)] out ComparisonOperator? result)
    {
        result = value >= 0 && value < Names.Length ? Get(value) : null;
        return result is not null;
    }

    internal static ComparisonOperator Get(int value, bool caseInsensitive = false, bool usesAll = false)
        => Instances[value + Names.Length * ((caseInsensitive ? 1 : 0) + (usesAll ? 2 : 0))];

    /// <summary>The operator as a filter writes it. The operators <c>&gt; &lt; &gt;= &lt;= ~~ !~</c> have no form that ignores case.</summary>
    public string Operator()
        => !CaseInsensitive || Value is >= OperatorValue.GreaterThan and <= OperatorValue.LessThanOrEqual or OperatorValue.SoundsLike or OperatorValue.DoesNotSoundLike
            ? Name
            : Name + CaseSensitiveAppendix;

    public bool IsCountOperator() => Value is >= OperatorValue.CountEqual and <= OperatorValue.CountLessThanOrEqual;

    public bool IsStringComparisonOperator()
        => Value is >= OperatorValue.Contains and <= OperatorValue.NotEndsWith or OperatorValue.SoundsLike or OperatorValue.DoesNotSoundLike;

    /// <summary>Compares two expressions as a filter does.</summary>
    /// <exception cref="QueryKitMetadataException">The generator did not serve the type of <paramref name="left"/>.</exception>
    public Expression GetExpression<T>(Expression left, Expression right, Type? dbContextType, CaseInsensitiveMode caseMode = CaseInsensitiveMode.Lower)
    {
        var type = OperandType.Of(left.Type);
        return ComparisonTrees.Compare(this, left, type, TakesList ? ListTrees.FromCaller(this, type, right, caseMode) : right, dbContextType, caseMode);
    }

    public int CompareTo(ComparisonOperator? other) => other is null ? 1 : Value.CompareTo(other.Value);

    public bool Equals(ComparisonOperator? other) => other is not null && Value == other.Value;

    public override bool Equals(object? obj) => Equals(obj as ComparisonOperator);

    public override int GetHashCode() => Value.GetHashCode();

    public override string ToString() => Name;

    public static bool operator ==(ComparisonOperator? left, ComparisonOperator? right) => left?.Value == right?.Value;

    public static bool operator !=(ComparisonOperator? left, ComparisonOperator? right) => !(left == right);

    public static bool operator <(ComparisonOperator left, ComparisonOperator right) => left.CompareTo(right) < 0;

    public static bool operator <=(ComparisonOperator left, ComparisonOperator right) => left.CompareTo(right) <= 0;

    public static bool operator >(ComparisonOperator left, ComparisonOperator right) => left.CompareTo(right) > 0;

    public static bool operator >=(ComparisonOperator left, ComparisonOperator right) => left.CompareTo(right) >= 0;

    public static implicit operator int(ComparisonOperator? op) => op?.Value ?? 0;

    public static explicit operator ComparisonOperator(int value) => FromValue(value);

    private static ComparisonOperator[] CreateInstances()
    {
        var instances = new ComparisonOperator[Names.Length * 4];
        for (var i = 0; i < instances.Length; i++)
        {
            var flags = i / Names.Length;
            instances[i] = new ComparisonOperator(i % Names.Length, (flags & 1) != 0, (flags & 2) != 0);
        }

        return instances;
    }

    private static QueryKitParsingException NotSupported(string op)
        => new($"Operator {op} is not supported", QueryKitParsingReason.UnsupportedOperator, op);
}
