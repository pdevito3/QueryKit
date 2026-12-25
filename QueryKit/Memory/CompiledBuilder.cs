namespace QueryKit.Memory;

using System.Linq.Expressions;
using Binding;
using Generated;
using Operators;
using Trees;

/// <summary>One part of a filter: a tree, or steps when <paramref name="Tree"/> is null.</summary>
internal readonly record struct CompiledRange(StepRange Steps, Expression? Tree = null);

/// <summary>
/// Builds a filter that <c>Compile()</c> turns into machine code. A clause is a tree only when the compiled code is faster than its step.
/// Every other clause stays a step, and the tree calls it.
/// </summary>
internal readonly struct CompiledBuilder(ParameterExpression row, TypeShape shape) : IFilterBuilder<CompiledRange>
{
    private readonly TreeBuilder _trees = new(row, useParameters: false);
    private readonly StepBuilder _steps = new(shape);

    public CompiledRange Compare(in BoundComparison comparison)
    {
        // The steps decide whether the comparison is valid, so the errors are the same for a list of any size
        var steps = _steps.Compare(comparison);
        return new CompiledRange(steps, IsFasterAsTree(comparison) ? _trees.Compare(comparison) : null);
    }

    public CompiledRange CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType)
        => new(_steps.CompareArithmetic(op, terms, dbContextType), _trees.CompareArithmetic(op, terms, dbContextType));

    public CompiledRange CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value)
        => new(_steps.CustomOperation(operation, op, value));

    public CompiledRange Ignored() => new(_steps.Ignored());

    public CompiledRange True() => new(_steps.True());

    public CompiledRange Join(bool and, CompiledRange left, CompiledRange right)
        => left.Tree is null && right.Tree is null
            ? new(_steps.Join(and, left.Steps, right.Steps))
            : new(default, _trees.Join(and, AsTree(left), AsTree(right)));

    private Expression AsTree(in CompiledRange range)
        => range.Tree ?? Expression.Invoke(Expression.Constant(new Func<object, bool>(range.Steps.Close().Test)), row);

    private static bool IsFasterAsTree(in BoundComparison comparison)
        => comparison is { Operator: { TakesList: false, CaseInsensitive: false }, LeftAsText: false, RightAsText: false, Value.Kind: BoundValueKind.Value }
            && comparison.Left is { Body: null, ReadsItems: false } left && (!left.Type.IsCollection || comparison.Operator.IsCountOperator())
            && (!comparison.HasRight || comparison.Right is { Body: null, Type.IsCollection: false });
}
