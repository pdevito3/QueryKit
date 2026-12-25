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
/// Every other clause stays a step, and the tree calls it. The tree also calls the step for a row with a null on a path.
/// </summary>
internal readonly struct CompiledBuilder(ParameterExpression row, TypeShape shape) : IFilterBuilder<CompiledRange>
{
    private readonly TreeBuilder _trees = new(row, useParameters: false);
    private readonly StepBuilder _steps = new(shape);

    public CompiledRange Compare(in BoundComparison comparison)
    {
        // The steps decide whether the comparison is valid, so the errors are the same for a list of any size
        var steps = _steps.Compare(comparison);
        if (!IsFasterAsTree(comparison))
        {
            return new CompiledRange(steps);
        }

        var checks = new NullChecks(row);
        checks.Add(comparison.Left, withLast: comparison.Operator.IsCountOperator());
        if (comparison.HasRight)
        {
            checks.Add(comparison.Right, withLast: comparison.Operator.IsStringComparisonOperator());
        }

        return new CompiledRange(steps, WithChecks(checks, _trees.Compare(comparison), steps));
    }

    public CompiledRange CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType)
    {
        var steps = _steps.CompareArithmetic(op, terms, dbContextType);
        var checks = new NullChecks(row);
        foreach (var term in terms)
        {
            if (term.Path is { } path)
            {
                checks.Add(path, withLast: false);
            }
        }

        return new CompiledRange(steps, WithChecks(checks, _trees.CompareArithmetic(op, terms, dbContextType), steps));
    }

    public CompiledRange CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value)
        => new(_steps.CustomOperation(operation, op, value));

    public CompiledRange Ignored() => new(_steps.Ignored());

    public CompiledRange True() => new(_steps.True());

    public CompiledRange Join(bool and, CompiledRange left, CompiledRange right)
        => left.Tree is null && right.Tree is null
            ? new(_steps.Join(and, left.Steps, right.Steps))
            : new(default, _trees.Join(and, AsTree(left), AsTree(right)));

    private Expression WithChecks(in NullChecks checks, Expression tree, StepRange steps) => checks.IsEmpty ? tree : checks.On(tree, otherwise: Call(steps));

    private Expression AsTree(in CompiledRange range) => range.Tree ?? Call(range.Steps);

    private InvocationExpression Call(StepRange steps) => Expression.Invoke(Expression.Constant(new Func<object, bool>(steps.Close().Test)), row);

    private static bool IsFasterAsTree(in BoundComparison comparison)
        => comparison is { Operator: { TakesList: false, CaseInsensitive: false }, LeftAsText: false, RightAsText: false, Value.Kind: BoundValueKind.Value }
            && comparison.Left is { Body: null, ReadsItems: false } left && (!left.Type.IsCollection || comparison.Operator.IsCountOperator())
            && (!comparison.HasRight || comparison.Right is { Body: null, Type.IsCollection: false });
}

/// <summary>Looks for a null on the paths of a clause. A tree reads a path as EF Core needs it, so it throws for such a null.</summary>
internal readonly struct NullChecks(ParameterExpression row)
{
    private readonly ParameterExpression _hasNull = Expression.Variable(typeof(bool));
    private readonly List<ParameterExpression> _variables = [];
    private readonly List<Expression> _reads = [];

    public bool IsEmpty => _reads.Count == 0;

    /// <param name="path">The path that the tree reads.</param>
    /// <param name="withLast">True when the tree also throws for a null at the end of the path.</param>
    public void Add(in BoundPath path, bool withLast)
    {
        if (path.Body is not null)
        {
            return;
        }

        Expression value = row;
        ParameterExpression? owner = null;
        foreach (var member in (ReadOnlySpan<MemberShape>)(withLast ? [.. path.Parents, path.Last] : path.Parents))
        {
            value = member.On(value);
            if (value.Type.IsValueType && member.Shape.NotNull == member.Shape)
            {
                continue;
            }

            // A list of reads is flat, so a long path needs no more stack
            var next = Expression.Variable(value.Type);
            _reads.Add(Expression.Assign(next, owner is null ? value : Expression.Condition(HasValue(owner), value, Expression.Default(value.Type))));
            _variables.Add(next);
            value = owner = next;
        }

        if (owner is not null)
        {
            _reads.Add(Expression.Assign(_hasNull, Expression.OrElse(_hasNull, Expression.Not(HasValue(owner)))));
        }
    }

    public Expression On(Expression tree, Expression otherwise)
        => Expression.Block([_hasNull, .. _variables], [.. _reads, Expression.Condition(_hasNull, otherwise, tree)]);

    private static TypeBinaryExpression HasValue(ParameterExpression owner) => Expression.TypeIs(owner, owner.Type);
}
