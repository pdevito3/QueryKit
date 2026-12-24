namespace QueryKit.Trees;

using System.Linq.Expressions;
using Binding;

/// <summary>Reads the value of a path from a row.</summary>
internal static class PathTrees
{
    public static Expression Read(in BoundPath path, ParameterExpression row)
    {
        if (path.Body is { } body)
        {
            return new RowReplacer(path.Row!, row).Visit(body);
        }

        Expression value = row;
        var isFirstCollection = true;
        var readsItems = false;
        foreach (var parent in path.Parents)
        {
            value = Next(parent);
            readsItems |= parent.Shape.Item is not null;
        }

        value = Next(path.Last);
        return path.ReadsItemsAsText ? TextTrees.OfGuids(value, path.Last.Shape.Type) : value;

        Expression Next(Generated.MemberShape member)
        {
            if (!readsItems)
            {
                return member.On(value);
            }

            var items = isFirstCollection ? member.OnItems(value) : member.OnSelectedItems(value);
            isFirstCollection = false;
            return items;
        }
    }

    /// <summary>
    /// Puts the row of the filter in the place of the row of a derived property. Other parameters of the same type, such as the
    /// parameter of an inner lambda, stay.
    /// </summary>
    private sealed class RowReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;

        // A chain such as a && b && c is a tree that leans to the left, with one level for each operator. A generated chain can
        // be long enough to overflow the stack, so the left side is a loop.
        protected override Expression VisitBinary(BinaryExpression node)
        {
            var chain = new Stack<BinaryExpression>();
            Expression first = node;
            while (first is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } join)
            {
                chain.Push(join);
                first = join.Left;
            }

            if (chain.Count == 0)
            {
                return base.VisitBinary(node);
            }

            var left = Visit(first);
            while (chain.TryPop(out var join))
            {
                left = join.Update(left, join.Conversion, Visit(join.Right));
            }

            return left;
        }
    }
}
