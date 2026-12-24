namespace QueryKit.Generated;

using System.ComponentModel;
using System.Numerics;
using Operators;

/// <summary>The comparison operators of a value type. The generator picks the kind of each member.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IValueKind<V> where V : struct
{
    /// <summary>Returns null when the type does not have the operator.</summary>
    static abstract Step? Step<TMaker>(TMaker maker, ComparisonOperator op, V value) where TMaker : struct, IStepMaker<V>;
}

/// <summary>Numbers compare with the C# operators, so NaN and -0.0 behave as in C#.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Numbers<V> : IValueKind<V> where V : struct, INumber<V>
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op, V value) where TMaker : struct, IStepMaker<V>
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make(new Equal(value)),
            OperatorValue.NotEqual => maker.Make(new NotEqual(value)),
            OperatorValue.GreaterThan => maker.Make(new GreaterThan(value)),
            OperatorValue.LessThan => maker.Make(new LessThan(value)),
            OperatorValue.GreaterThanOrEqual => maker.Make(new GreaterThanOrEqual(value)),
            OperatorValue.LessThanOrEqual => maker.Make(new LessThanOrEqual(value)),
            _ => null
        };

    private readonly struct Equal(V other) : ITest<V> { public bool Is(V value) => value == other; }
    private readonly struct NotEqual(V other) : ITest<V> { public bool Is(V value) => value != other; }
    private readonly struct GreaterThan(V other) : ITest<V> { public bool Is(V value) => value > other; }
    private readonly struct LessThan(V other) : ITest<V> { public bool Is(V value) => value < other; }
    private readonly struct GreaterThanOrEqual(V other) : ITest<V> { public bool Is(V value) => value >= other; }
    private readonly struct LessThanOrEqual(V other) : ITest<V> { public bool Is(V value) => value <= other; }
}

/// <summary>Dates, times, and Guids. They have the C# operators, but not the generic interfaces of the operators.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Ordered<V> : IValueKind<V> where V : struct, IComparable<V>, IEquatable<V>
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op, V value) where TMaker : struct, IStepMaker<V>
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make(new Equal(value)),
            OperatorValue.NotEqual => maker.Make(new NotEqual(value)),
            OperatorValue.GreaterThan => maker.Make(new GreaterThan(value)),
            OperatorValue.LessThan => maker.Make(new LessThan(value)),
            OperatorValue.GreaterThanOrEqual => maker.Make(new GreaterThanOrEqual(value)),
            OperatorValue.LessThanOrEqual => maker.Make(new LessThanOrEqual(value)),
            _ => null
        };

    private readonly struct Equal(V other) : ITest<V> { public bool Is(V value) => value.Equals(other); }
    private readonly struct NotEqual(V other) : ITest<V> { public bool Is(V value) => !value.Equals(other); }
    private readonly struct GreaterThan(V other) : ITest<V> { public bool Is(V value) => value.CompareTo(other) > 0; }
    private readonly struct LessThan(V other) : ITest<V> { public bool Is(V value) => value.CompareTo(other) < 0; }
    private readonly struct GreaterThanOrEqual(V other) : ITest<V> { public bool Is(V value) => value.CompareTo(other) >= 0; }
    private readonly struct LessThanOrEqual(V other) : ITest<V> { public bool Is(V value) => value.CompareTo(other) <= 0; }
}

/// <summary>bool and enums.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct EqualOnly<V> : IValueKind<V> where V : struct
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op, V value) where TMaker : struct, IStepMaker<V>
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make(new Equal(value)),
            OperatorValue.NotEqual => maker.Make(new NotEqual(value)),
            _ => null
        };

    private readonly struct Equal(V other) : ITest<V> { public bool Is(V value) => EqualityComparer<V>.Default.Equals(value, other); }
    private readonly struct NotEqual(V other) : ITest<V> { public bool Is(V value) => !EqualityComparer<V>.Default.Equals(value, other); }
}

/// <summary>A struct that declares no comparison operator. C# cannot compare it, and QueryKit does not either.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct NoOperators<V> : IValueKind<V> where V : struct
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op, V value) where TMaker : struct, IStepMaker<V> => null;
}

// The values of ComparisonOperator for the comparisons that a value kind can have. Generated kinds use the same numbers.
internal static class OperatorValue
{
    public const int Equal = 0;
    public const int NotEqual = 1;
    public const int GreaterThan = 2;
    public const int LessThan = 3;
    public const int GreaterThanOrEqual = 4;
    public const int LessThanOrEqual = 5;
}
