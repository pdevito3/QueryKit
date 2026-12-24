namespace QueryKit.Generated;

using System.ComponentModel;
using System.Numerics;
using Operators;

/// <summary>The comparison operators of a value type. The generator picks the kind of each member.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IValueKind<V> where V : struct
{
    /// <summary>Returns null when the type does not have the operator.</summary>
    static abstract Step? Step<TMaker>(TMaker maker, ComparisonOperator op) where TMaker : struct, IComparisonMaker<V>;
}

/// <summary>Numbers compare with the C# operators, so NaN and -0.0 behave as in C#.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Numbers<V> : IValueKind<V> where V : struct, INumber<V>
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op) where TMaker : struct, IComparisonMaker<V>
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make<Equal>(),
            OperatorValue.NotEqual => maker.Make<NotEqual>(),
            OperatorValue.GreaterThan => maker.Make<GreaterThan>(),
            OperatorValue.LessThan => maker.Make<LessThan>(),
            OperatorValue.GreaterThanOrEqual => maker.Make<GreaterThanOrEqual>(),
            OperatorValue.LessThanOrEqual => maker.Make<LessThanOrEqual>(),
            _ => null
        };

    private readonly struct Equal : IComparison<V> { public static bool Is(V left, V right) => left == right; }
    private readonly struct NotEqual : IComparison<V> { public static bool Is(V left, V right) => left != right; }
    private readonly struct GreaterThan : IComparison<V> { public static bool Is(V left, V right) => left > right; }
    private readonly struct LessThan : IComparison<V> { public static bool Is(V left, V right) => left < right; }
    private readonly struct GreaterThanOrEqual : IComparison<V> { public static bool Is(V left, V right) => left >= right; }
    private readonly struct LessThanOrEqual : IComparison<V> { public static bool Is(V left, V right) => left <= right; }
}

/// <summary>Dates, times, and Guids. They have the C# operators, but not the generic interfaces of the operators.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Ordered<V> : IValueKind<V> where V : struct, IComparable<V>, IEquatable<V>
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op) where TMaker : struct, IComparisonMaker<V>
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make<Equal>(),
            OperatorValue.NotEqual => maker.Make<NotEqual>(),
            OperatorValue.GreaterThan => maker.Make<GreaterThan>(),
            OperatorValue.LessThan => maker.Make<LessThan>(),
            OperatorValue.GreaterThanOrEqual => maker.Make<GreaterThanOrEqual>(),
            OperatorValue.LessThanOrEqual => maker.Make<LessThanOrEqual>(),
            _ => null
        };

    private readonly struct Equal : IComparison<V> { public static bool Is(V left, V right) => left.Equals(right); }
    private readonly struct NotEqual : IComparison<V> { public static bool Is(V left, V right) => !left.Equals(right); }
    private readonly struct GreaterThan : IComparison<V> { public static bool Is(V left, V right) => left.CompareTo(right) > 0; }
    private readonly struct LessThan : IComparison<V> { public static bool Is(V left, V right) => left.CompareTo(right) < 0; }
    private readonly struct GreaterThanOrEqual : IComparison<V> { public static bool Is(V left, V right) => left.CompareTo(right) >= 0; }
    private readonly struct LessThanOrEqual : IComparison<V> { public static bool Is(V left, V right) => left.CompareTo(right) <= 0; }
}

/// <summary>bool and enums.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct EqualOnly<V> : IValueKind<V> where V : struct
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op) where TMaker : struct, IComparisonMaker<V>
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make<Equal>(),
            OperatorValue.NotEqual => maker.Make<NotEqual>(),
            _ => null
        };

    private readonly struct Equal : IComparison<V> { public static bool Is(V left, V right) => EqualityComparer<V>.Default.Equals(left, right); }
    private readonly struct NotEqual : IComparison<V> { public static bool Is(V left, V right) => !EqualityComparer<V>.Default.Equals(left, right); }
}

/// <summary>A struct that declares no comparison operator. C# cannot compare it, and QueryKit does not either.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct NoOperators<V> : IValueKind<V> where V : struct
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op) where TMaker : struct, IComparisonMaker<V> => null;
}
