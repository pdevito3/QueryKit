namespace QueryKit.Memory;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Generated;
using Operators;

/// <summary>An operator that a type declares as a method, called with no reflection.</summary>
internal abstract class OperatorCall(ExpressionType kind, Type left, Type right)
{
    public ExpressionType Kind { get; } = kind;

    public Type Left { get; } = left;

    public Type Right { get; } = right;

    public bool Fits(ExpressionType kind, Operand left, Operand right) => Kind == kind && Left == left.NotNullType && Right == right.NotNullType;

    public abstract Operand On(Operand left, Operand right);

    /// <summary>A comparison operator as a clause.</summary>
    public abstract PairStep Compare(Operand left, Operand right);
}

internal sealed class OperatorCall<TLeft, TRight, TResult>(ExpressionType kind, Func<TLeft, TRight, TResult> call)
    : OperatorCall(kind, typeof(TLeft), typeof(TRight))
{
    public override Operand On(Operand left, Operand right)
        => QueryKitMetadata.Of<TResult>().InMemory.Normalize(new CalledOperand<TLeft, TRight, TResult>(call, left, right, IsLifted(left, right)));

    public override PairStep Compare(Operand left, Operand right)
        => call is Func<TLeft, TRight, bool> test
            ? new CalledPairStep<TLeft, TRight>(Kind, test, left, right, IsLifted(left, right))
            : throw OperatorErrors.NotDefined(Kind, left.Type, right.Type);

    // C# calls the operator of a struct with two V? operands only when both have a value. A V? and a V fit together only when they
    // are the same V.
    private bool IsLifted(Operand left, Operand right)
        => left.IsNullable == right.IsNullable || Left == Right
            ? left.IsNullable || right.IsNullable
            : throw OperatorErrors.NotDefined(Kind, left.Type, right.Type);
}

/// <summary>Reads both operands of an operator call. An operator of a class also takes null.</summary>
internal readonly struct OperandPair<TLeft, TRight>(Operand left, Operand right, bool isLifted)
{
    /// <summary>Returns false when C# does not call the operator. <paramref name="areBothNull"/> then gives the result of an equality.</summary>
    public bool TryRead(object? leftRow, object? rightRow, out TLeft a, out TRight b, out bool areBothNull)
    {
        var hasLeft = TryRead(left, leftRow, out a);
        var hasRight = TryRead(right, rightRow, out b);
        areBothNull = !hasLeft && !hasRight;
        return !isLifted || hasLeft && hasRight;
    }

    private static bool TryRead<T>(Operand operand, object? row, out T value)
    {
        if (operand is Operand<T> typed)
        {
            return typed.TryRead(row, out value!);
        }

        var hasValue = ((Operand<object>)operand).TryRead(row, out var read);
        value = (T)read!;
        return hasValue;
    }
}

internal sealed class CalledOperand<TLeft, TRight, TResult>(Func<TLeft, TRight, TResult> call, Operand left, Operand right, bool isLifted)
    : Operand<TResult>(isLifted ? QueryKitMetadata.Of<TResult>().OrNull : typeof(TResult))
{
    private readonly OperandPair<TLeft, TRight> _operands = new(left, right, isLifted);

    public override bool TryRead(object? row, [MaybeNullWhen(false)] out TResult value)
    {
        value = _operands.TryRead(row, row, out var a, out var b, out _) ? call(a, b) : default;
        return value is not null;
    }
}

internal sealed class CalledPairStep<TLeft, TRight>(ExpressionType kind, Func<TLeft, TRight, bool> call, Operand left, Operand right, bool isLifted) : PairStep
{
    private readonly OperandPair<TLeft, TRight> _operands = new(left, right, isLifted);

    public override bool Is(object? leftRow, object? rightRow)
        => _operands.TryRead(leftRow, rightRow, out var a, out var b, out var areBothNull) ? call(a, b)
            : areBothNull ? kind == ExpressionType.Equal
            : kind == ExpressionType.NotEqual;
}
