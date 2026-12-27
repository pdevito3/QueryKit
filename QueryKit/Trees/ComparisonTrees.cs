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

        if (right is ConstantExpression { Value: null } && op.NeedsText(right.Type == typeof(string)))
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

    private static Expression CompareValues(ComparisonOperator op, Expression left, Expression right, CaseInsensitiveMode mode)
    {
        if (op.IsEquality && op.CaseInsensitive && left.Type == typeof(string) && right.Type == typeof(string))
        {
            return WithNullCheck(op.IsNegative, left, BinaryTrees.Join(op.Kind, TextTrees.WithCase(left, mode), TextTrees.WithCase(right, mode)));
        }

        // The selector of a derived property gives an object. Only a bool can compare after the conversion back.
        if (op.IsEquality && left.NodeType == ExpressionType.Convert && left.Type == typeof(object))
        {
            left = Expression.Convert(left, typeof(bool));
        }

        return BinaryTrees.Compare(op.Kind, left, right);
    }

    private static Expression CompareText(ComparisonOperator op, Expression left, Expression right, CaseInsensitiveMode mode)
    {
        if (left.Type != typeof(string) || right.Type != typeof(string))
        {
            throw OperatorErrors.NeedsTexts(op, left.Type, right.Type);
        }

        var match = op.CaseInsensitive
            ? TextTrees.Match(op, TextTrees.WithCase(left, mode), TextTrees.WithCase(right, mode))
            : TextTrees.Match(op, left, right);
        return WithNullCheck(op.IsNegative, left, op.IsNegative ? Expression.Not(match) : match);
    }

    // In SQL, a comparison with null is neither true nor false. A null matches every negative operator, as in C#.
    private static Expression WithNullCheck(bool nullMatches, Expression value, Expression test)
    {
        var none = Expression.Constant(null, value.Type);
        return nullMatches
            ? Expression.OrElse(BinaryTrees.Join(ExpressionType.Equal, value, none), test)
            : Expression.AndAlso(BinaryTrees.Join(ExpressionType.NotEqual, value, none), test);
    }

    private static bool AllowsNull(Type type) => !type.IsValueType || Nullable.GetUnderlyingType(type) is not null;

    private static Expression CompareItems(ComparisonOperator op, Expression items, TypeShape shape, Expression value)
    {
        var item = Expression.Parameter(shape.Type, "z");
        Expression left = item;
        if (op.CaseInsensitive && item.Type == typeof(string) && value.Type == typeof(string))
        {
            left = TextTrees.WithCase(left, CaseInsensitiveMode.Lower);
            value = TextTrees.WithCase(value, CaseInsensitiveMode.Lower);
        }

        var needsText = op.NeedsText(left != item);
        var isNotEqual = op.Value == OperatorValue.NotEqual;
        if (shape.NotNull.Operators.Length == 0 || BinaryTrees.UserOperator(isNotEqual ? ExpressionType.Equal : op.Kind, left.Type, value.Type) is null)
        {
            (left, value) = BinaryTrees.WithSameNull(left, value);
        }

        var test = op.IsStringComparisonOperator() ? TextTrees.Match(op, left, value)
            : BinaryTrees.Join(isNotEqual ? ExpressionType.Equal : op.Kind, left, value);
        if (needsText)
        {
            test = Expression.AndAlso(BinaryTrees.Join(ExpressionType.NotEqual, item, TextTrees.Null), test);
        }

        var matches = AnyOrAll(op, items, shape, isNotEqual ? Expression.Not(test) : test, item);

        // EF Core with Npgsql cannot translate Any(z => z != value) on a primitive collection, so != negates inside
        return op.IsNegative && !isNotEqual ? Expression.Not(matches) : matches;
    }

    private static Expression In(ComparisonOperator op, Expression left, OperandType type, Expression list, CaseInsensitiveMode mode)
    {
        if (!type.IsCollection)
        {
            return IsComputedBool(left, left.Type)
                ? Negate(op, IsAnyBoolIn(left, type.Shape, list))
                : IsInList(op, left, type.Shape, list, mode);
        }

        var item = Expression.Parameter(type.Shape.Type, "z");
        var isIn = ComparisonOperator.Get(OperatorValue.In, op.CaseInsensitive);
        var isInList = IsComputedBool(left, item.Type) ? IsAnyBoolIn(item, type.Shape, list) : IsInList(isIn, item, type.Shape, list, mode);
        var matches = AnyOrAll(op, left, type.Shape, isInList, item);
        var test = Negate(op, matches);
        return left is MemberExpression && list is not ConstantExpression && isInList is MethodCallExpression
            ? WithNullCollections(op, left, type.Shape, list, test)
            : test;
    }

    private static Expression Negate(ComparisonOperator op, Expression test) => op.IsNegative ? Expression.Not(test) : test;

    // EF Core writes no parentheses around a test before IN or = ANY, so SQL reads "a = b IN (TRUE)" as "a = (b IN (TRUE))".
    private static bool IsComputedBool(Expression source, Type type) => (Nullable.GetUnderlyingType(type) ?? type) == typeof(bool) && !IsMember(source);

    // A member, or a collection of a member, such as x.Kids.Select(y => y.Active)
    private static bool IsMember(Expression source) => source switch
    {
        MemberExpression => true,
        MethodCallExpression { Arguments: [.., LambdaExpression select] } => IsMember(select.Body),
        MethodCallExpression { Arguments: [.., UnaryExpression { Operand: LambdaExpression select }] } => IsMember(select.Body),
        _ => false,
    };

    // value == true AndAlso the list has true, or the same with false and with null
    private static Expression IsAnyBoolIn(Expression value, TypeShape shape, Expression list)
    {
        var known = ListTrees.Items(list)?.Cast<object?>().ToList();
        Expression? test = null;
        foreach (var option in AllowsNull(value.Type) ? new object?[] { true, false, null } : [true, false])
        {
            if (known?.Contains(option) == false)
            {
                continue;
            }

            var constant = Expression.Constant(option, value.Type);
            Expression matches = Expression.Equal(value, constant);
            matches = known is null ? Expression.AndAlso(matches, shape.Contains(list, constant)) : matches;
            test = test is null ? matches : Expression.OrElse(test, matches);
        }

        return test ?? Expression.Constant(false);
    }

    // Npgsql compares two primitive collections with && or <@, and the answer for a null collection is null.
    // A null collection has no items here. EF Core removes the check for a column that cannot be null.
    private static Expression WithNullCollections(ComparisonOperator op, Expression items, TypeShape shape, Expression list, Expression test)
    {
        var noItemMatches = op.IsNegative != op.UsesAll;
        if ((op.IsNegative || op.UsesAll) && !list.Type.IsValueType && !ListTrees.IsParameter(list))
        {
            var noList = IsNull(list);
            if (op.UsesAll)
            {
                var hasThatCount = Expression.MakeBinary(noItemMatches ? ExpressionType.Equal : ExpressionType.GreaterThan, shape.Count(items), Expression.Constant(0));
                noList = Expression.AndAlso(noList, hasThatCount);
            }

            test = Expression.OrElse(noList, test);
        }

        return noItemMatches && !items.Type.IsValueType ? Expression.OrElse(IsNull(items), test) : test;

        static BinaryExpression IsNull(Expression collection) => Expression.ReferenceEqual(collection, Expression.Constant(null, collection.Type));
    }

    private static Expression IsInList(ComparisonOperator op, Expression value, TypeShape shape, Expression list, CaseInsensitiveMode mode)
    {
        var ignoresCase = op.CaseInsensitive && value.Type == typeof(string);
        var contains = shape.Contains(list, ignoresCase ? TextTrees.WithCase(value, mode) : value);
        Expression test = op.IsNegative ? Expression.Not(contains) : contains;

        // On a primitive collection, Npgsql compares the lists with && or <@, and these never match a null
        var hasNull = AllowsNull(value.Type) && ListTrees.HasNull(list);
        return ignoresCase || hasNull ? WithNullCheck(nullMatches: op.IsNegative != hasNull, value, test) : test;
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
            ? Expression.MakeBinary(op.Kind, type.Shape.Count(left), right)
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
}
