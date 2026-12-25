namespace QueryKit.Trees;

using System.Collections;
using System.Linq.Expressions;
using Binding;
using Configuration;
using Generated;
using Operators;

/// <summary>Builds the list on the right side of the in operators.</summary>
internal static class ListTrees
{
    public static bool IsList(Expression right) => right.Type != typeof(string) && right.Type.IsAssignableTo(typeof(IEnumerable));

    /// <param name="op">The operator. When it ignores case, the items change to one case.</param>
    /// <param name="shape">The type of an item.</param>
    /// <param name="items">A <c>List&lt;T&gt;</c> of that type, which this method can change.</param>
    /// <param name="mode">The case that the items change to.</param>
    /// <param name="asParameter">Sends the list as one SQL parameter.</param>
    public static Expression Create(ComparisonOperator op, TypeShape shape, IList items, CaseInsensitiveMode mode, bool asParameter)
    {
        if (op.CaseInsensitive && items is List<string?> texts)
        {
            for (var i = 0; i < texts.Count; i++)
            {
                texts[i] = mode == CaseInsensitiveMode.Upper ? texts[i]?.ToUpper() : texts[i]?.ToLower();
            }
        }

        return shape.ToListExpression(items, asParameter);
    }

    /// <summary>True when a list from <see cref="Create"/> is one SQL parameter.</summary>
    public static bool IsParameter(Expression list) => Parameter(list) is not null;

    private static IFilterValue? Parameter(Expression list) => (list as MemberExpression)?.Expression is ConstantExpression { Value: IFilterValue parameter } ? parameter : null;

    /// <summary>True when a list from <see cref="Create"/> has a null.</summary>
    public static bool HasNull(Expression list)
    {
        var items = Parameter(list) is { } parameter ? parameter.Value : (list as ConstantExpression)?.Value;
        return items is IEnumerable values && values.Cast<object?>().Contains(null);
    }

    /// <summary>Reads the list that a caller of <see cref="ComparisonOperator.GetExpression{T}"/> gives as an array or as a constant.</summary>
    public static Expression FromCaller(ComparisonOperator op, OperandType left, Expression right, CaseInsensitiveMode mode)
    {
        var items = left.Shape.NewList();
        if (right is NewArrayExpression array)
        {
            foreach (var item in array.Expressions)
            {
                items.Add(((ConstantExpression)item).Value);
            }
        }
        else if (op.CaseInsensitive && items is List<string> texts && right is ConstantExpression { Value: IEnumerable<string> values })
        {
            texts.AddRange(values);
        }
        else
        {
            return right;
        }

        return Create(op, left.Shape, items, mode, asParameter: false);
    }
}
