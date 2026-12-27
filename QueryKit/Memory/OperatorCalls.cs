namespace QueryKit.Memory;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Generated;
using Operators;

/// <summary>
/// The order in which a compiled expression tree reads two sides. When a type declares an operator as a method, it does not read the right
/// side after a null on the left, so an error on the right does not show. An equality reads both sides, and so does every operator of a primitive type.
/// </summary>
internal static class LiftedCall
{
    public static bool SkipsRight<V>() => !typeof(V).IsPrimitive;
}

/// <summary>An operator that a type declares as a method, called with no reflection.</summary>
internal abstract class OperatorCall(ExpressionType kind, Type left, Type right)
{
    public ExpressionType Kind { get; } = kind;

    public Type Left { get; } = left;

    public Type Right { get; } = right;

    /// <summary>C# lifts only an operator whose result is a value type that is not nullable.</summary>
    public abstract bool CanLift { get; }

    public bool Fits(ExpressionType kind, Operand left, Operand right)
        => Kind == kind && Left == left.NotNullType && Right == right.NotNullType && (left.IsNullable == right.IsNullable || Left == Right);

    public abstract Operand On(Operand left, Operand right);

    /// <summary>A comparison operator as a clause.</summary>
    public abstract PairStep Compare(Operand left, Operand right);
}

internal sealed class OperatorCall<TLeft, TRight, TResult>(ExpressionType kind, Func<TLeft, TRight, TResult> call)
    : OperatorCall(kind, typeof(TLeft), typeof(TRight))
{
    public override bool CanLift => default(TResult) is not null;

    public override Operand On(Operand left, Operand right)
        => QueryKitMetadata.Of<TResult>().InMemory.Normalize(new CalledOperand<TLeft, TRight, TResult>(Kind, call, left, right));

    public override PairStep Compare(Operand left, Operand right)
        => call is Func<TLeft, TRight, bool> test
            ? new CalledPairStep<TLeft, TRight>(Kind, test, left, right)
            : throw OperatorErrors.NotDefined(Kind, left.Type, right.Type);
}

internal readonly struct OperandPair<TLeft, TRight>(ExpressionType kind, Operand left, Operand right)
{
    private readonly bool _skipsRight = default(TLeft) is not null && kind is not (ExpressionType.Equal or ExpressionType.NotEqual);

    public bool IsLifted => left.IsNullable && default(TLeft) is not null || right.IsNullable && default(TRight) is not null;

    /// <summary>Returns false when C# does not call the operator. <paramref name="areBothNull"/> then gives the result of an equality.</summary>
    public bool TryRead(object? leftRow, object? rightRow, out TLeft a, out TRight b, out bool areBothNull)
    {
        var hasLeft = TryRead(left, leftRow, out a);
        if (!hasLeft && _skipsRight)
        {
            b = default!;
            areBothNull = false;
            return false;
        }

        var hasRight = TryRead(right, rightRow, out b);
        areBothNull = !hasLeft && !hasRight;
        return (hasLeft || default(TLeft) is null) && (hasRight || default(TRight) is null);
    }

    private static bool TryRead<T>(Operand operand, object? row, out T value)
    {
        if (operand is Operand<T> typed)
        {
            return typed.TryRead(row, out value!);
        }

        var steps = typeof(T).IsValueType ? (TypeSteps<T>)QueryKitMetadata.Of<T>().InMemory : ObjectSteps<T>.Instance;
        return steps.TryRead(operand, row, out value) && value is not null;
    }
}

internal sealed class CalledOperand<TLeft, TRight, TResult>(ExpressionType kind, Func<TLeft, TRight, TResult> call, Operand left, Operand right)
    : Operand<TResult>(new OperandPair<TLeft, TRight>(kind, left, right).IsLifted ? QueryKitMetadata.Of<TResult>().OrNull : typeof(TResult))
{
    private readonly OperandPair<TLeft, TRight> _operands = new(kind, left, right);

    public override bool TryRead(object? row, [MaybeNullWhen(false)] out TResult value)
    {
        var isCalled = _operands.TryRead(row, row, out var a, out var b, out _);
        value = isCalled ? call(a, b) : default;
        return isCalled && value is not null;
    }
}

internal sealed class CalledPairStep<TLeft, TRight>(ExpressionType kind, Func<TLeft, TRight, bool> call, Operand left, Operand right) : PairStep
{
    private readonly OperandPair<TLeft, TRight> _operands = new(kind, left, right);

    public override bool Is(object? leftRow, object? rightRow)
        => _operands.TryRead(leftRow, rightRow, out var a, out var b, out var areBothNull) ? call(a, b)
            : areBothNull ? kind == ExpressionType.Equal
            : kind == ExpressionType.NotEqual;
}
