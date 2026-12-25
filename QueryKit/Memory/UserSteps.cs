namespace QueryKit.Memory;

using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Binding;
using Generated;
using Operators;

/// <summary>
/// The lambdas of derived properties and custom operations. Only <c>Compile()</c> can run a user's lambda, and it is slow, so each
/// lambda compiles once. The table holds a delegate for as long as the configuration holds the lambda.
/// </summary>
internal static class UserLambda
{
    private static readonly ConditionalWeakTable<Expression, Lazy<Delegate>> Compiled = new();

    /// <summary>Gives a <c>Func&lt;object, V&gt;</c> for a value type, and a <c>Func&lt;object, object&gt;</c> for every other type.</summary>
    public static Delegate Of(Expression body, ParameterExpression row)
        => Compiled.GetValue(body, _ => new Lazy<Delegate>(() => OperandType.Of(body.Type) is { IsCollection: false, Shape: var shape }
            ? shape.InMemory.Compile(body, row)
            : CompileObject(body, row))).Value;

    public static Func<object?, ComparisonOperator, object?, bool> Of(Expression<Func<object, ComparisonOperator, object, bool>> operation)
        => (Func<object?, ComparisonOperator, object?, bool>)Compiled.GetValue(operation, _ => new Lazy<Delegate>(() => operation.Compile())).Value;

    public static Func<object?, object?> CompileObject(Expression body, ParameterExpression row)
        => Compile<object?>(body.Type.IsValueType ? Expression.Convert(body, typeof(object)) : body, row);

    // A block that gives the row its type needs no visitor, so it does not matter how deep the lambda is
    public static Func<object?, TResult> Compile<TResult>(Expression body, ParameterExpression row)
    {
        var untyped = Expression.Parameter(typeof(object), row.Name);
        return Expression.Lambda<Func<object?, TResult>>(
            Expression.Block([row], Expression.Assign(row, Expression.Convert(untyped, row.Type)), body), untyped).Compile();
    }
}

/// <summary>Gives the value of a derived property to the clause on it.</summary>
internal sealed class LambdaStep<V>(Func<object?, V> read, InnerStep<V> next) : Step
{
    public override bool Test(object? row) => Go(next.Is(read(row)), row);
}

internal sealed class LambdaStep(Func<object?, object?> read, Step next) : Step
{
    public override bool Test(object? row) => Go(next.Test(read(row)), row);
}

internal sealed class CustomStep(Func<object?, ComparisonOperator, object?, bool> operation, ComparisonOperator op, object? value) : Step
{
    public override bool Test(object? row) => Go(operation(row, op, value), row);
}

/// <summary>A clause that the configuration ignores.</summary>
internal sealed class TrueStep : Step
{
    public override bool Test(object? row) => Go(true, row);
}

/// <summary>A selector that gives an object holds a bool, because v1 can compare no other type after the conversion back.</summary>
internal sealed class UnboxedBoolOperand(Operand<object> inner) : Operand<bool>(typeof(bool))
{
    public override bool TryRead(object? row, out bool value)
    {
        inner.TryRead(row, out var read);
        value = (bool)read!;
        return true;
    }
}
