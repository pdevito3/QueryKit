namespace QueryKit.Memory;

using System.Linq.Expressions;
using Binding;
using Generated;
using Operators;

/// <summary>Builds the steps of a filter for rows in memory.</summary>
internal readonly struct StepBuilder(TypeShape row) : IFilterBuilder<StepRange>
{
    public StepRange Compare(in BoundComparison comparison)
    {
        var op = comparison.Operator;
        var left = new LeftSide(row, comparison.Left, comparison.LeftAsText);
        if (comparison.HasRight && op is { TakesList: true, CaseInsensitive: true } && left.Type.Shape.Type == typeof(string))
        {
            throw OperatorErrors.CannotChangeCaseOfItems(op);
        }

        var right = comparison.HasRight ? Paths.Read(row, comparison.Right, comparison.RightAsText) : null;
        var steps = new ComparisonSteps(op, in left, comparison.CaseMode, comparison.DbContextType);
        return new StepRange(steps.Create(comparison.Value, right));
    }

    public StepRange CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType)
    {
        // A sum of products needs three
        var results = new Stack<Side>(3);
        foreach (var term in terms)
        {
            if (term.Path is { } path)
            {
                results.Push(new Side(new LeftSide(row, path, asText: false)));
            }
            else if (term.Number is { } number)
            {
                results.Push(new Side(new LeftSide(QueryKitMetadata.Of(number.GetType()).InMemory.Constant(number))));
            }
            else
            {
                var operand = results.Pop();
                results.Push(results.Pop().Calculate(term.Operator, operand));
            }
        }

        var second = results.Pop();
        var first = results.Pop();
        StackGuard.Reserve(Math.Max(first.Levels, second.Levels));
        var (left, right) = (first.Value, second.Value.Read());
        return new StepRange(new ComparisonSteps(op, in left, default, dbContextType).Create(default, right));
    }

    public StepRange CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value)
        => new(new CustomStep(UserLambda.Of(operation.CustomOperation!), op, value));

    public StepRange Ignored() => True();

    public StepRange True() => new(new TrueStep());

    public StepRange Join(bool and, StepRange left, StepRange right) => StepRange.Join(and, left, right);

    /// <summary>One side of a comparison with arithmetic.</summary>
    /// <param name="Value">What the side reads.</param>
    /// <param name="Levels">The operators inside each other.</param>
    /// <param name="Unguarded">The levels since the last check of the stack.</param>
    private readonly record struct Side(LeftSide Value, int Levels = 0, int Unguarded = 0)
    {
        public Side Calculate(ExpressionType kind, in Side right)
        {
            var result = Arithmetic.Calculate(kind, Value.Read(), right.Value.Read());
            var levels = Math.Max(Levels, right.Levels) + 1;
            var unguarded = Math.Max(Unguarded, right.Unguarded) + 1;
            return unguarded < StackGuard.Interval
                ? new Side(new LeftSide(result), levels, unguarded)
                : new Side(new LeftSide(result.Guarded()), levels);
        }
    }
}
