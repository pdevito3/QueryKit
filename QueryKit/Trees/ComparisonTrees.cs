namespace QueryKit.Trees;

using System.Linq.Expressions;
using Binding;
using Configuration;
using Exceptions;
using Generated;
using Operators;

/// <summary>Builds the tree of each comparison operator.</summary>
internal static class ComparisonTrees
{
    /// <param name="op">The operator.</param>
    /// <param name="left">The left side.</param>
    /// <param name="type">The type of <paramref name="left"/>.</param>
    /// <param name="right">The value. For an in operator that ignores case, <see cref="ListTrees"/> changed the case of the items.</param>
    /// <param name="dbContextType">The class with the function of the phonetic operators.</param>
    /// <param name="mode">How an operator that ignores case changes the texts.</param>
    public static Expression Compare(
        ComparisonOperator op, Expression left, OperandType type, Expression right, Type? dbContextType, CaseInsensitiveMode mode)
    {
        if (op.TakesList)
        {
            return ListTrees.IsList(right) ? In(op, left, type, right, mode) : throw OperatorErrors.NeedsList(op);
        }

        if (op.IsCountOperator())
        {
            return Count(op, left, type, right);
        }

        if (op.Value is OperatorValue.SoundsLike or OperatorValue.DoesNotSoundLike)
        {
            return SoundsLike(op, left, right, dbContextType);
        }

        if (RefusesNull(op, right) && right is ConstantExpression { Value: null })
        {
            throw OperatorErrors.RefusesNull(op);
        }

        // A null of the type of the collection compares the collection and not its items
        if (type.IsCollection && right.Type != left.Type)
        {
            return CompareItems(op, left, type.Shape, right);
        }

        if (op.Value is OperatorValue.Has or OperatorValue.DoesNotHave)
        {
            throw OperatorErrors.NeedsCollection(op);
        }

        return op.IsStringComparisonOperator() ? CompareText(op, left, right, mode) : CompareValues(op, left, right, mode);
    }

    private static bool RefusesNull(ComparisonOperator op, Expression right)
        => op.IsStringComparisonOperator()
            || op.CaseInsensitive && right.Type == typeof(string)
            && op.Value is OperatorValue.Equal or OperatorValue.NotEqual or OperatorValue.Has or OperatorValue.DoesNotHave;

    private static Expression CompareValues(ComparisonOperator op, Expression left, Expression right, CaseInsensitiveMode mode)
    {
        var isEquality = op.Value is OperatorValue.Equal or OperatorValue.NotEqual;
        if (isEquality && op.CaseInsensitive && left.Type == typeof(string) && right.Type == typeof(string))
        {
            return WithNullCheck(op, left, BinaryTrees.Join(KindOf(op), TextTrees.WithCase(left, mode), TextTrees.WithCase(right, mode)));
        }

        // The selector of a derived property gives an object. Only a bool can compare after the conversion back.
        if (isEquality && left.NodeType == ExpressionType.Convert && left.Type == typeof(object))
        {
            left = Expression.Convert(left, typeof(bool));
        }

        return BinaryTrees.Compare(KindOf(op), left, right);
    }

    private static Expression CompareText(ComparisonOperator op, Expression left, Expression right, CaseInsensitiveMode mode)
    {
        if (left.Type != typeof(string) || right.Type != typeof(string))
        {
            throw new InvalidOperationException($"The {op.Operator()} operator cannot compare '{left.Type}' with '{right.Type}'.");
        }

        var match = op.CaseInsensitive
            ? TextTrees.Match(op, TextTrees.WithCase(left, mode), TextTrees.WithCase(right, mode))
            : TextTrees.Match(op, left, right);
        return WithNullCheck(op, left, op.IsNegative ? Expression.Not(match) : match);
    }

    // In SQL, a comparison with null is neither true nor false. A null matches every negative operator, as in C#.
    private static Expression WithNullCheck(ComparisonOperator op, Expression text, Expression test)
        => op.IsNegative
            ? Expression.OrElse(BinaryTrees.Join(ExpressionType.Equal, text, TextTrees.Null), test)
            : Expression.AndAlso(BinaryTrees.Join(ExpressionType.NotEqual, text, TextTrees.Null), test);

    private static Expression CompareItems(ComparisonOperator op, Expression items, TypeShape shape, Expression value)
    {
        var item = Expression.Parameter(shape.Type, "z");
        Expression left = item;
        if (op.CaseInsensitive && item.Type == typeof(string) && value.Type == typeof(string))
        {
            left = TextTrees.WithCase(left, CaseInsensitiveMode.Lower);
            value = TextTrees.WithCase(value, CaseInsensitiveMode.Lower);
        }

        var test = op.IsStringComparisonOperator() ? TextTrees.Match(op, left, value)
            : op.Value == OperatorValue.NotEqual ? Expression.Not(BinaryTrees.Join(ExpressionType.Equal, left, value))
            : BinaryTrees.Join(KindOf(op), left, value);
        var matches = AnyOrAll(op, items, shape, test, item);

        // EF Core with Npgsql cannot translate Any(z => z != value) on a primitive collection, so != negates inside
        return op.IsNegative && op.Value != OperatorValue.NotEqual ? Expression.Not(matches) : matches;
    }

    private static Expression In(ComparisonOperator op, Expression left, OperandType type, Expression list, CaseInsensitiveMode mode)
    {
        if (!type.IsCollection)
        {
            return IsInList(op, left, type.Shape, list, mode);
        }

        var item = Expression.Parameter(type.Shape.Type, "z");
        var isIn = ComparisonOperator.Get(OperatorValue.In, op.CaseInsensitive);
        var matches = AnyOrAll(op, left, type.Shape, IsInList(isIn, item, type.Shape, list, mode), item);
        return op.IsNegative ? Expression.Not(matches) : matches;
    }

    private static Expression IsInList(ComparisonOperator op, Expression value, TypeShape shape, Expression list, CaseInsensitiveMode mode)
    {
        var ignoresCase = op.CaseInsensitive && value.Type == typeof(string);
        var contains = shape.Contains(list, ignoresCase ? TextTrees.WithCase(value, mode) : value);
        Expression test = op.IsNegative ? Expression.Not(contains) : contains;
        return ignoresCase ? WithNullCheck(op, value, test) : test;
    }

    private static MethodCallExpression AnyOrAll(ComparisonOperator op, Expression items, TypeShape shape, Expression test, ParameterExpression item)
        => op.UsesAll ? shape.All(items, test, item) : shape.Any(items, test, item);

    private static Expression Count(ComparisonOperator op, Expression left, OperandType type, Expression right)
    {
        if (!type.IsCollection)
        {
            throw OperatorErrors.CountNeedsCollection();
        }

        return right.Type == typeof(int)
            ? Expression.MakeBinary(KindOf(op), type.Shape.Count(left), right)
            : throw OperatorErrors.CountNeedsNumber();
    }

    private static Expression SoundsLike(ComparisonOperator op, Expression left, Expression right, Type? dbContextType)
    {
        if (dbContextType is null)
        {
            throw OperatorErrors.NeedsDbContext(op);
        }

        var function = QueryKitMetadata.SoundsLike(dbContextType) ?? throw new SoundsLikeNotImplementedException(dbContextType.FullName!);
        return BinaryTrees.Join(op.IsNegative ? ExpressionType.NotEqual : ExpressionType.Equal, function.On(left), function.On(right));
    }

    private static ExpressionType KindOf(ComparisonOperator op) => op.Value switch
    {
        OperatorValue.NotEqual or OperatorValue.CountNotEqual => ExpressionType.NotEqual,
        OperatorValue.GreaterThan or OperatorValue.CountGreaterThan => ExpressionType.GreaterThan,
        OperatorValue.LessThan or OperatorValue.CountLessThan => ExpressionType.LessThan,
        OperatorValue.GreaterThanOrEqual or OperatorValue.CountGreaterThanOrEqual => ExpressionType.GreaterThanOrEqual,
        OperatorValue.LessThanOrEqual or OperatorValue.CountLessThanOrEqual => ExpressionType.LessThanOrEqual,
        _ => ExpressionType.Equal
    };
}
