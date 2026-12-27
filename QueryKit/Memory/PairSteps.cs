namespace QueryKit.Memory;

using Configuration;
using Generated;
using Operators;
using Trees;

/// <summary>Compares two operands. For the items of a collection, the left operand reads an item and the right one reads the row.</summary>
internal abstract class PairStep : Step
{
    public abstract bool Is(object? leftRow, object? rightRow);

    public sealed override bool Test(object? row) => Go(Is(row, row), row);
}

internal readonly struct ValuePairMaker<V>(Operand<V> left, Operand<V> right, ComparisonOperator op) : IComparisonMaker<V> where V : struct
{
    public Step Make<TComparison>() where TComparison : struct, IComparison<V> => new ValuePairStep<V, TComparison>(left, right, op);
}

/// <summary>Two values of one type. Only an equality is true for a null.</summary>
internal sealed class ValuePairStep<V, TComparison>(Operand<V> left, Operand<V> right, ComparisonOperator op) : PairStep
    where V : struct where TComparison : struct, IComparison<V>
{
    public override bool Is(object? leftRow, object? rightRow)
    {
        var hasLeft = left.TryRead(leftRow, out var a);
        if (!hasLeft && LiftedCall.SkipsRight<V>() && !op.IsEquality)
        {
            return false;
        }

        var hasRight = right.TryRead(rightRow, out var b);
        return hasLeft && hasRight ? TComparison.Is(a, b) : op.IsEquality && hasLeft == hasRight != op.IsNegative;
    }
}

internal sealed class TextEqualsPairStep(Operand<object> left, Operand<object> right, bool isNegative) : PairStep
{
    public override bool Is(object? leftRow, object? rightRow)
    {
        left.TryRead(leftRow, out var a);
        right.TryRead(rightRow, out var b);
        return string.Equals((string?)a, (string?)b) != isNegative;
    }
}

/// <summary>Two objects whose type declares no operator.</summary>
internal sealed class ReferencePairStep(Operand<object> left, Operand<object> right, bool isNegative) : PairStep
{
    public override bool Is(object? leftRow, object? rightRow)
    {
        left.TryRead(leftRow, out var a);
        right.TryRead(rightRow, out var b);
        return ReferenceEquals(a, b) != isNegative;
    }
}

/// <summary>A text operator on two texts, or an equality that ignores case.</summary>
/// <param name="left">The left side.</param>
/// <param name="right">The right side.</param>
/// <param name="op">The operator.</param>
/// <param name="mode">How an operator that ignores case changes the texts.</param>
internal sealed class TextPairStep(Operand<object> left, Operand<object> right, ComparisonOperator op, CaseInsensitiveMode mode) : PairStep
{
    public override bool Is(object? leftRow, object? rightRow)
    {
        if (!left.TryRead(leftRow, out var a) || !right.TryRead(rightRow, out var b))
        {
            return op.IsNegative;
        }

        var matches = op.CaseInsensitive
            ? TextMatch.IsWithoutCase(op, (string)a, TextMatch.WithCase((string)b, mode), mode)
            : TextMatch.Is(op, (string)a, (string)b);
        return matches != op.IsNegative;
    }
}

/// <summary>Finds a value in a list that is a property. Nothing is in a null list.</summary>
internal sealed class InPairStep<T>(TypeSteps<T> steps, Operand value, Operand<object> list, bool isNegative) : PairStep
{
    public override bool Is(object? leftRow, object? rightRow)
        => (list.TryRead(rightRow, out var items) && steps.TryRead(value, leftRow, out var item) && ((ICollection<T>)items).Contains(item)) != isNegative;
}

internal sealed class SoundsLikeStep(SoundsLikeFunction function, Operand<object> left, Operand<object> right, bool isNegative) : PairStep
{
    public override bool Is(object? leftRow, object? rightRow)
    {
        left.TryRead(leftRow, out var a);
        right.TryRead(rightRow, out var b);
        return Equals(function.Call((string)a!), function.Call((string)b!)) != isNegative;
    }
}

internal static class Pairs
{
    /// <summary>Compares two operands as they are.</summary>
    /// <param name="op">The comparison.</param>
    /// <param name="left">The left side.</param>
    /// <param name="right">The right side.</param>
    /// <param name="areSameType">True when .NET can compare the two types with one of its own operators.</param>
    /// <exception cref="InvalidOperationException">C# cannot compare the two types.</exception>
    public static PairStep Compare(ComparisonOperator op, Operand left, Operand right, bool areSameType)
    {
        if (areSameType && !left.Type.IsArray)
        {
            var shape = QueryKitMetadata.Of(left.NotNullType);
            var takesNull = BinaryTrees.HasNullableOperator(op.Kind, shape) && (left.IsNullable || right.IsNullable);
            if (!takesNull && shape.InMemory.Compare(op, left, right) is { } step)
            {
                return step;
            }
        }

        var (leftType, rightType) = BinaryTrees.WithSameNull(left.Type, right.Type);
        return BinaryTrees.UserOperator(op.Kind, leftType, rightType)?.Call.Compare(left, right)
            ?? (op.IsEquality && CanBeSameObject(left.Type, right.Type)
                ? new ReferencePairStep((Operand<object>)left, (Operand<object>)right, op.IsNegative)
                : throw OperatorErrors.NotDefined(op.Kind, left.Type, right.Type));
    }

    private static bool CanBeSameObject(Type left, Type right)
        => !left.IsValueType && !right.IsValueType
            && (left.IsInterface || right.IsInterface || left.IsAssignableTo(right) || right.IsAssignableTo(left));
}
