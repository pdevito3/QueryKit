namespace QueryKit.Trees;

using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using Binding;
using Configuration;
using Generated;
using Operators;

/// <summary>Builds the expression tree of a filter for a database.</summary>
internal readonly struct TreeBuilder(ParameterExpression row, bool useParameters) : IFilterBuilder<Expression>
{
    public Expression Compare(in BoundComparison comparison)
    {
        var op = comparison.Operator;
        var left = Read(comparison.Left, comparison.LeftAsText);
        var type = comparison.Left.Type.WithText(comparison.LeftAsText);
        Expression right;
        if (!comparison.HasRight)
        {
            right = Value(op, comparison.Value, left.Type, comparison.CaseMode);
        }
        else if (op is { TakesList: true, CaseInsensitive: true } && type.Shape.Type == typeof(string))
        {
            throw OperatorErrors.CannotChangeCaseOfItems(op);
        }
        else
        {
            (left, right) = BinaryTrees.WithArithmeticType(left, Read(comparison.Right, comparison.RightAsText));
        }

        return ComparisonTrees.Compare(op, left, type, right, comparison.DbContextType, comparison.CaseMode);
    }

    public Expression CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType)
    {
        var results = new Stack<Expression>();
        var negative = NumberTypes.ForNegative(terms);
        foreach (var term in terms)
        {
            if (term.Path is { } path)
            {
                results.Push(PathTrees.Read(path, row));
            }
            else if (term.Number is { } number)
            {
                var value = number is int and < 0 && negative is not null ? Convert.ChangeType(number, negative, CultureInfo.InvariantCulture) : number;
                results.Push(QueryKitMetadata.Of(value.GetType()).ToExpression(value, useParameters));
            }
            else
            {
                var operand = results.Pop();
                results.Push(BinaryTrees.Calculate(term.Operator, results.Pop(), operand));
            }
        }

        var second = results.Pop();
        var (left, right) = BinaryTrees.WithArithmeticType(results.Pop(), second);
        return ComparisonTrees.Compare(op, left, OperandType.Of(left.Type), right, dbContextType, CaseInsensitiveMode.Lower);
    }

    public Expression CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value)
        => Expression.Invoke(
            operation.CustomOperation!,
            Expression.Convert(row, typeof(object)),
            Expression.Constant(op, typeof(ComparisonOperator)),
            Expression.Constant(value, typeof(object)));

    public Expression Ignored() => Expression.Equal(Expression.Constant(true), Expression.Constant(true));

    public Expression True() => Expression.Constant(true);

    public Expression Join(bool and, Expression left, Expression right) => and ? Expression.AndAlso(left, right) : Expression.OrElse(left, right);

    private Expression Read(in BoundPath path, bool asText)
    {
        var value = PathTrees.Read(path, row);
        return !asText ? value : path.Type.IsCollection ? TextTrees.OfGuids(value, path.Type.Shape.Type) : TextTrees.OfGuid(value);
    }

    private Expression Value(ComparisonOperator op, in BoundValue value, Type left, CaseInsensitiveMode mode)
    {
        var shape = value.Shape;
        switch (value.Kind)
        {
            case BoundValueKind.NullCollection:
                return Expression.Constant(null, left);
            case BoundValueKind.List:
                return op.TakesList ? ListTrees.Create(op, shape, (IList)value.Value!, mode, useParameters) : shape.ToArrayExpression((IList)value.Value!);
            case BoundValueKind.Constructed:
                var constructed = shape.NotNull.Construct(QueryKitMetadata.Of<string>().ToExpression(value.Text, useParameters));
                return constructed.Type == shape.Type ? constructed : Expression.Convert(constructed, shape.Type);
            default:
                return shape.ToExpression(value.Value, useParameters && value.Value is not null);
        }
    }
}
