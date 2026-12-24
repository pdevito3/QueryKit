namespace QueryKit.Memory;

using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;
using Binding;
using Configuration;
using Generated;
using Operators;

/// <summary>Compares two texts with a text operator, with <c>==</c>, or with <c>!=</c>, and looks at neither null nor a negative operator.</summary>
internal static class TextMatch
{
    public const int StackLength = 128;

    /// <summary>Changes the case with the current culture first, as <c>ToLower()</c> and <c>ToUpper()</c> do, with no new string.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="text">The text that changes.</param>
    /// <param name="other">A text whose case is already changed.</param>
    /// <param name="mode">The case that <paramref name="text"/> changes to.</param>
    public static bool IsWithoutCase(ComparisonOperator op, ReadOnlySpan<char> text, ReadOnlySpan<char> other, CaseInsensitiveMode mode)
    {
        char[]? rented = null;
        var buffer = text.Length <= StackLength ? stackalloc char[StackLength] : rented = ArrayPool<char>.Shared.Rent(text.Length);
        var result = Is(op, WithCase(text, buffer, mode), other);
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }

        return result;
    }

    // Contains is ordinal. StartsWith and EndsWith use the current culture, as the methods of string with one parameter do.
    public static bool Is(ComparisonOperator op, ReadOnlySpan<char> text, ReadOnlySpan<char> other) => op.Value switch
    {
        OperatorValue.Contains or OperatorValue.NotContains => text.IndexOf(other) >= 0,
        OperatorValue.StartsWith or OperatorValue.NotStartsWith => text.StartsWith(other, StringComparison.CurrentCulture),
        OperatorValue.EndsWith or OperatorValue.NotEndsWith => text.EndsWith(other, StringComparison.CurrentCulture),
        _ => text.SequenceEqual(other)
    };

    public static ReadOnlySpan<char> WithCase(ReadOnlySpan<char> text, Span<char> buffer, CaseInsensitiveMode mode)
    {
        _ = mode == CaseInsensitiveMode.Upper
            ? text.ToUpper(buffer, CultureInfo.CurrentCulture)
            : text.ToLower(buffer, CultureInfo.CurrentCulture);
        return buffer[..text.Length];
    }

    public static string WithCase(string text, CaseInsensitiveMode mode) => mode == CaseInsensitiveMode.Upper ? text.ToUpper() : text.ToLower();
}

/// <summary>A test that also reads a text that is not a string, such as the text of a Guid.</summary>
internal interface ITextTest : ITest<string?>
{
    bool Is(ReadOnlySpan<char> text);
}

/// <summary>Any clause on a text with one value.</summary>
internal readonly struct TextTest(in BoundClause clause) : ITextTest
{
    private readonly ComparisonOperator _op = clause.Operator;
    private readonly CaseInsensitiveMode _mode = clause.CaseMode;
    private readonly NullTest _ofNull = new(clause, isText: true);
    private readonly string _other = (string)clause.Value!;

    // v1 changed the case of the value for each row, so the culture of the thread that reads the rows counts
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly string _changed = clause.Operator.CaseInsensitive ? TextMatch.WithCase((string)clause.Value!, clause.CaseMode) : "";

    public bool Is(string? value) => value is null ? _ofNull.Is() : Is(value.AsSpan());

    public bool Is(ReadOnlySpan<char> text)
    {
        if (!_op.CaseInsensitive)
        {
            return TextMatch.Is(_op, text, _other) != _op.IsNegative;
        }

        var other = ReferenceEquals(_culture, CultureInfo.CurrentCulture) ? _changed : TextMatch.WithCase(_other, _mode);
        return TextMatch.IsWithoutCase(_op, text, other, _mode) != _op.IsNegative;
    }
}

/// <summary>An in operator on a text.</summary>
internal readonly struct TextListTest : ITextTest
{
    private const int MinimumForSet = 8;

    private readonly ComparisonOperator _op;
    private readonly CaseInsensitiveMode _mode;
    private readonly List<string> _items;
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _set;

    public TextListTest(in BoundClause clause)
    {
        _op = clause.Operator;
        _mode = clause.CaseMode;
        _items = (List<string>)clause.Value!;
        if (_op.CaseInsensitive)
        {
            for (var i = 0; i < _items.Count; i++)
            {
                _items[i] = TextMatch.WithCase(_items[i], _mode);
            }
        }

        if (_items.Count >= MinimumForSet)
        {
            _set = new HashSet<string>(_items, StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
        }
    }

    public bool Is(string? value) => value is null ? _op.IsNegative : Is(value.AsSpan());

    public bool Is(ReadOnlySpan<char> text) => (_op.CaseInsensitive ? ContainsWithoutCase(text) : Contains(text)) != _op.IsNegative;

    private bool ContainsWithoutCase(ReadOnlySpan<char> text)
    {
        char[]? rented = null;
        var buffer = text.Length <= TextMatch.StackLength
            ? stackalloc char[TextMatch.StackLength]
            : rented = ArrayPool<char>.Shared.Rent(text.Length);
        var result = Contains(TextMatch.WithCase(text, buffer, _mode));
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }

        return result;
    }

    private bool Contains(ReadOnlySpan<char> text)
    {
        if (_items.Count >= MinimumForSet)
        {
            return _set.Contains(text);
        }

        foreach (var item in _items)
        {
            if (text.SequenceEqual(item))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Reads the text of a Guid with no new string.</summary>
internal readonly struct GuidTextTest<V, TTest>(TTest test) : ITest<V> where V : struct where TTest : struct, ITextTest
{
    private const int Length = 36;

    public bool Is(V value)
    {
        Span<char> text = stackalloc char[Length];
        Unsafe.BitCast<V, Guid>(value).TryFormat(text, out _);
        return test.Is(text);
    }
}

internal static class TextTests
{
    /// <summary>Returns null when text does not have the operator.</summary>
    public static Step? Step<TMaker>(TMaker maker, in BoundClause clause) where TMaker : struct, IStepMaker<string?>
    {
        var op = clause.Operator;
        return op switch
        {
            { TakesList: true } => maker.Make(new TextListTest(clause)),
            { CaseInsensitive: false, Value: OperatorValue.Equal } => maker.Make(new Equal((string?)clause.Value)),
            { CaseInsensitive: false, Value: OperatorValue.NotEqual } => maker.Make(new NotEqual((string?)clause.Value)),
            _ => op.NeedsText(isText: true) ? maker.Make(new TextTest(clause)) : null
        };
    }

    /// <summary>Returns null when text does not have the operator.</summary>
    /// <typeparam name="V">Guid, which the caller cannot prove.</typeparam>
    /// <typeparam name="TMaker">The step that reads the Guid.</typeparam>
    public static Step? OfGuid<V, TMaker>(TMaker maker, in BoundClause clause) where V : struct where TMaker : struct, IStepMaker<V>
        => clause.Operator.TakesList ? maker.Make(new GuidTextTest<V, TextListTest>(new TextListTest(clause)))
            : clause.Operator.IsEquality || clause.Operator.NeedsText(isText: true) ? maker.Make(new GuidTextTest<V, TextTest>(new TextTest(clause)))
            : null;

    // The two operators that a filter uses most have no switch
    private readonly struct Equal(string? other) : ITest<string?> { public bool Is(string? value) => value == other; }
    private readonly struct NotEqual(string? other) : ITest<string?> { public bool Is(string? value) => value != other; }
}
