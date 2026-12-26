namespace QueryKit.Memory;

using System.Linq.Expressions;
using System.Numerics;
using Binding;
using Generated;
using Operators;
using Trees;

/// <summary>
/// Builds the tree of one clause for compiled code. A null on a path is a null value, as in the steps, and the tree reads each member one time.
/// A tree for a database does not do that, because EF Core has to translate it.
/// </summary>
internal readonly struct ClauseTrees(ParameterExpression row)
{
    public Expression Compare(in BoundComparison comparison)
    {
        var op = comparison.Operator;
        var left = op.IsCountOperator() ? Count(comparison.Left) : Read(comparison.Left);
        var right = comparison.HasRight ? Read(comparison.Right) : comparison.Value.Shape.ToExpression(comparison.Value.Value, asParameter: false);
        return op.IsStringComparisonOperator() ? CompareText(op, left, right) : Compare(op, new(left), new(right));
    }

    public Expression CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms)
    {
        var results = new Stack<Number>();
        foreach (var term in terms)
        {
            if (term.Path is { } path)
            {
                results.Push(new(Read(path)));
            }
            else if (term.Number is { } number)
            {
                results.Push(new(QueryKitMetadata.Of(number.GetType()).ToExpression(number, asParameter: false)));
            }
            else
            {
                var operand = results.Pop();
                results.Push(Calculate(term.Operator, results.Pop(), operand));
            }
        }

        var second = results.Pop();
        return Compare(op, results.Pop(), second);
    }

    private static Number Calculate(ExpressionType kind, in Number a, in Number b)
    {
        var (type, result) = a.Kind.With(b.Kind);
        var (left, right) = WithOneType(a, b, type);
        return result is null ? new(BinaryTrees.Join(kind, left, right))
            : new(type == typeof(decimal) ? UnsignedArithmetic.Join(kind, left, right) : BinaryTrees.Join(kind, left, right), result.Value);
    }

    private static Expression Compare(ComparisonOperator op, in Number a, in Number b)
    {
        var type = a.ValueType == b.ValueType ? a.ValueType
            : a.ValueType == typeof(BigInteger) || b.ValueType == typeof(BigInteger) ? typeof(BigInteger)
            : NumberTypes.ForComparisonInMemory(a.Kind.Type, b.Kind.Type);
        var (left, right) = WithOneType(a, b, type);
        return BinaryTrees.Join(op.Kind, left, right);
    }

    private static (Expression Left, Expression Right) WithOneType(in Number a, in Number b, Type? type)
    {
        var (left, right) = BinaryTrees.WithOneType(a.ReadyFor(type), b.ReadyFor(type), (_, _) => type);
        return (AllowsNull(right.Type) ? OrNull(left) : left, AllowsNull(left.Type) ? OrNull(right) : right);
    }

    private static Expression CompareText(ComparisonOperator op, Expression left, Expression right)
    {
        var (text, value) = (Expression.Variable(typeof(string)), Expression.Variable(typeof(string)));
        var isConstant = right is ConstantExpression;
        var match = TextTrees.Match(op, text, isConstant ? right : value);
        var hasText = IsText(Expression.Assign(text, left));
        return Expression.Block(
            isConstant ? [text] : [text, value],
            Expression.Condition(
                isConstant ? hasText : Expression.AndAlso(hasText, IsText(Expression.Assign(value, right))),
                op.IsNegative ? Expression.Not(match) : match,
                Expression.Constant(op.IsNegative)));

        static BinaryExpression IsText(Expression read) => Expression.ReferenceNotEqual(read, TextTrees.Null);
    }

    private Expression Count(BoundPath path)
    {
        var items = Expression.Variable(path.Last.Shape.Type);
        return Expression.Block(
            [items],
            Expression.Assign(items, Read(path)),
            Expression.Condition(HasValue(items), OrNull(path.Type.Shape.Count(items)), Expression.Constant(ItemPath.CountOfNull(path.Type.Shape.Type), typeof(int?))));
    }

    private Expression Read(BoundPath path)
    {
        if (path.Body is not null)
        {
            return PathTrees.Read(path, row);
        }

        // A list of reads is flat, so a long path needs no more stack
        var reads = new List<Expression>();
        var variables = new List<ParameterExpression>();
        Expression value = row;
        ParameterExpression? owner = null;
        foreach (var member in path.Parents)
        {
            // A getter can change its struct, so it gets a copy and not the field of the row
            value = member.On(value);
            var next = Expression.Variable(value.Type);
            reads.Add(Expression.Assign(next, OfOwner(value, owner)));
            variables.Add(next);
            value = next;
            owner = AllowsNull(value.Type) ? next : owner;
        }

        // HasValue of a null is false, and not null
        var isHasValue = path.Last.Name == "HasValue" && value == owner && value.Type.IsValueType;
        value = path.Last.On(value);
        if (reads.Count == 0)
        {
            return value;
        }

        reads.Add(isHasValue || owner is null ? value : OfOwner(OrNull(value), owner));
        return Expression.Block(variables, reads);
    }

    private static Expression OfOwner(Expression value, ParameterExpression? owner)
        => owner is null ? value : Expression.Condition(HasValue(owner), value, Expression.Default(value.Type));

    private static TypeBinaryExpression HasValue(ParameterExpression value) => Expression.TypeIs(value, value.Type);

    private static bool AllowsNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

    private static Expression OrNull(Expression value) => AllowsNull(value.Type) ? value : Expression.Convert(value, QueryKitMetadata.Of(value.Type).OrNull);

    /// <summary>One side of an operator, with the same kind as <see cref="Operand.Number"/>.</summary>
    private readonly record struct Number(Expression Value, NumberKind Kind)
    {
        public Number(Expression value) : this(value, NumberKind.Of(NotNullable(value)))
        {
        }

        public Type ValueType => NotNullable(Value);

        public Expression ReadyFor(Type? type)
            => Kind.HasULong && type == typeof(decimal) && (ValueType == typeof(double) || ValueType == typeof(float))
                ? UnsignedArithmetic.ToDecimal(Value, AllowsNull(Value.Type) ? typeof(decimal?) : typeof(decimal))
                : Value;

        private static Type NotNullable(Expression value) => Nullable.GetUnderlyingType(value.Type) ?? value.Type;
    }
}
