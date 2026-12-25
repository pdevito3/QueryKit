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
    private readonly ClauseTrees _trees = new(row);
    private readonly StepBuilder _steps = new(shape);

    public CompiledRange Compare(in BoundComparison comparison)
    {
        // The steps decide whether the comparison is valid, so the errors are the same for a list of any size
        var steps = _steps.Compare(comparison);
        return IsFasterAsTree(comparison) ? new(steps, _trees.Compare(comparison)) : new(steps);
    }

    public CompiledRange CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType)
    {
        var steps = _steps.CompareArithmetic(op, terms, dbContextType);
        return terms.Exists(term => term.Path is { } path && HasOperators(path)) ? new(steps) : new(steps, _trees.CompareArithmetic(op, terms));
    }

    public CompiledRange CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value)
        => new(_steps.CustomOperation(operation, op, value));

    public CompiledRange Ignored() => new(_steps.Ignored());

    public CompiledRange True() => new(_steps.True());

    public CompiledRange Join(bool and, CompiledRange left, CompiledRange right)
        => left.Tree is null && right.Tree is null
            ? new(_steps.Join(and, left.Steps, right.Steps))
            : new(default, and ? Expression.AndAlso(AsTree(left), AsTree(right)) : Expression.OrElse(AsTree(left), AsTree(right)));

    private Expression AsTree(in CompiledRange range) => range.Tree ?? Call(range.Steps);

    private InvocationExpression Call(StepRange steps) => Expression.Invoke(Expression.Constant(new Func<object, bool>(steps.Close().Test)), row);

    private static bool IsFasterAsTree(in BoundComparison comparison)
        => comparison is { Operator: { TakesList: false, CaseInsensitive: false }, LeftAsText: false, RightAsText: false, Value.Kind: BoundValueKind.Value }
            && comparison.Operator.Value is not (OperatorValue.SoundsLike or OperatorValue.DoesNotSoundLike)
            && comparison.Left is { Body: null, ReadsItems: false } left && !HasOperators(left)
            && (!left.Type.IsCollection || comparison.Operator.IsCountOperator() && !left.Last.Shape.Type.IsValueType)
            && (!comparison.HasRight || comparison.Right is { Body: null, Type.IsCollection: false } right && !HasOperators(right));

    // An operator of the app can take a class and a struct, and C# does not call such an operator with a null struct
    private static bool HasOperators(in BoundPath path) => path.Type.Shape.NotNull.Operators.Length > 0;
}
