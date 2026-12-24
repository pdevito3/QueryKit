namespace QueryKit.Operators;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Exceptions;

public sealed class LogicalOperator : IEquatable<LogicalOperator>, IComparable<LogicalOperator>
{
    public static readonly LogicalOperator AndOperator = new("&&", 0);
    public static readonly LogicalOperator OrOperator = new("||", 1);

    private LogicalOperator(string name, int value)
    {
        Name = name;
        Value = value;
    }

    public static IReadOnlyCollection<LogicalOperator> List { get; } = Array.AsReadOnly([AndOperator, OrOperator]);

    public string Name { get; }

    public int Value { get; }

    public static LogicalOperator GetByOperatorString(string op) => FromName(op);

    public static LogicalOperator FromName(string name, bool ignoreCase = false)
        => TryFromName(name, ignoreCase, out var found) ? found : throw NotSupported(name);

    public static bool TryFromName(string? name, [NotNullWhen(true)] out LogicalOperator? result) => TryFromName(name, false, out result);

    public static bool TryFromName(string? name, bool ignoreCase, [NotNullWhen(true)] out LogicalOperator? result)
    {
        // The names hold no letters, so the case makes no difference
        result = name switch
        {
            "&&" => AndOperator,
            "||" => OrOperator,
            _ => null
        };
        return result is not null;
    }

    public static LogicalOperator FromValue(int value) => TryFromValue(value, out var found) ? found : throw NotSupported($"{value}");

    public static LogicalOperator FromValue(int value, LogicalOperator defaultValue) => TryFromValue(value, out var found) ? found : defaultValue;

    public static bool TryFromValue(int value, [NotNullWhen(true)] out LogicalOperator? result)
    {
        result = value switch
        {
            0 => AndOperator,
            1 => OrOperator,
            _ => null
        };
        return result is not null;
    }

    public string Operator() => Name;

    public Expression GetExpression<T>(Expression left, Expression right)
        => this == AndOperator ? Expression.AndAlso(left, right) : Expression.OrElse(left, right);

    public int CompareTo(LogicalOperator? other) => other is null ? 1 : Value.CompareTo(other.Value);

    public bool Equals(LogicalOperator? other) => other is not null && Value == other.Value;

    public override bool Equals(object? obj) => Equals(obj as LogicalOperator);

    public override int GetHashCode() => Value.GetHashCode();

    public override string ToString() => Name;

    public static bool operator ==(LogicalOperator? left, LogicalOperator? right) => left?.Value == right?.Value;

    public static bool operator !=(LogicalOperator? left, LogicalOperator? right) => !(left == right);

    public static bool operator <(LogicalOperator left, LogicalOperator right) => left.CompareTo(right) < 0;

    public static bool operator <=(LogicalOperator left, LogicalOperator right) => left.CompareTo(right) <= 0;

    public static bool operator >(LogicalOperator left, LogicalOperator right) => left.CompareTo(right) > 0;

    public static bool operator >=(LogicalOperator left, LogicalOperator right) => left.CompareTo(right) >= 0;

    public static implicit operator int(LogicalOperator? op) => op?.Value ?? 0;

    public static explicit operator LogicalOperator(int value) => FromValue(value);

    private static QueryKitParsingException NotSupported(string op)
        => new($"Operator {op} is not supported", QueryKitParsingReason.UnsupportedOperator, op);
}
