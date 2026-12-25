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
        var results = new Stack<LeftSide>();
        foreach (var term in terms)
        {
            if (term.Path is { } path)
            {
                results.Push(new LeftSide(row, path, asText: false));
            }
            else if (term.Number is { } number)
            {
                results.Push(new LeftSide(QueryKitMetadata.Of(number.GetType()).InMemory.Constant(number)));
            }
            else
            {
                var operand = results.Pop().Read();
                results.Push(new LeftSide(Arithmetic.Calculate(term.Operator, results.Pop().Read(), operand)));
            }
        }

        var right = results.Pop().Read();
        var left = results.Pop();
        return new StepRange(new ComparisonSteps(op, in left, default, dbContextType).Create(default, right));
    }

    public StepRange CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value)
        => new(new CustomStep(UserLambda.Of(operation.CustomOperation!), op, value));

    public StepRange Ignored() => True();

    public StepRange True() => new(new TrueStep());

    public StepRange Join(bool and, StepRange left, StepRange right) => StepRange.Join(and, left, right);
}
