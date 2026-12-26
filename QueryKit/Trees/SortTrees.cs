namespace QueryKit.Trees;

using System.Linq.Expressions;
using Binding;
using Generated;

/// <summary>Builds the key selector of a sort for a database.</summary>
internal static class SortTrees
{
    public static Expression<Func<T, object>> Create<T>(in BoundSort sort)
    {
        var row = Expression.Parameter(typeof(T), "x");
        var key = sort.Derived is { } derived
            ? PathTrees.Read(new BoundPath(derived.DerivedExpression!, derived.DerivedParameter!), row)
            : Read(row, sort.Members!);
        return Expression.Lambda<Func<T, object>>(Expression.Convert(key, typeof(object)), row);
    }

    // Each owner that can be null gives a null key: x.Author == null ? null : x.Author.Name
    private static Expression Read(Expression row, MemberShape[] members)
    {
        var values = new Expression[members.Length];
        for (var i = 0; i < members.Length; i++)
        {
            values[i] = members[i].On(i == 0 ? row : values[i - 1]);
        }

        var last = members[^1].Shape;
        var key = values[^1];
        for (var i = members.Length - 2; i >= 0; i--)
        {
            var owner = members[i].Shape;
            if (owner.Type.IsValueType && owner.NotNull == owner)
            {
                continue;
            }

            key = Expression.Condition(
                BinaryTrees.Join(ExpressionType.Equal, values[i], Expression.Constant(null, owner.Type)),
                Expression.Constant(null, last.OrNull),
                key.Type == last.OrNull ? key : Expression.Convert(key, last.OrNull));
        }

        return key;
    }
}
