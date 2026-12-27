namespace QueryKit.Trees;

using System.Linq.Expressions;

// The LINQ calls of a filter on a collection. Each call comes from a lambda that the C# compiler made. A collection that is a struct
// needs a conversion to the type of the parameter, because a tree does not box a value by itself.

internal static class ItemCalls<T>
{
    private static readonly MethodCallExpression AnyCall = Body<IEnumerable<T>, bool>(items => items.Any(item => true));
    private static readonly MethodCallExpression AllCall = Body<IEnumerable<T>, bool>(items => items.All(item => true));
    private static readonly MethodCallExpression CountCall = Body<IEnumerable<T>, int>(items => items.Count());
    private static readonly MethodCallExpression ContainsCall = Body<ICollection<T>, bool>(list => list.Contains(default!));

    public static MethodCallExpression Any(Expression items, Expression test, ParameterExpression item)
        => AnyCall.Update(null, [CollectionTrees.As<IEnumerable<T>>(items), Expression.Lambda<Func<T, bool>>(test, item)]);

    public static MethodCallExpression All(Expression items, Expression test, ParameterExpression item)
        => AllCall.Update(null, [CollectionTrees.As<IEnumerable<T>>(items), Expression.Lambda<Func<T, bool>>(test, item)]);

    public static MethodCallExpression Count(Expression items) => CountCall.Update(null, [CollectionTrees.As<IEnumerable<T>>(items)]);

    public static MethodCallExpression Contains(Expression list, Expression item) => ContainsCall.Update(CollectionTrees.As<ICollection<T>>(list), [item]);

    private static MethodCallExpression Body<TItems, TResult>(Expression<Func<TItems, TResult>> template)
        => (MethodCallExpression)template.Body;
}

internal static class MemberCalls<T, V>
{
    private static readonly MethodCallExpression SelectCall = Body<V>(items => items.Select(item => default(V)!));
    private static readonly MethodCallExpression SelectManyCall = Body<V>(items => items.SelectMany(item => Array.Empty<V>()));

    public static MethodCallExpression Select(Expression items, Expression body, ParameterExpression item)
        => SelectCall.Update(null, [CollectionTrees.As<IEnumerable<T>>(items), Expression.Lambda<Func<T, V>>(body, item)]);

    public static MethodCallExpression SelectMany(Expression items, Expression body, ParameterExpression item)
        => SelectManyCall.Update(null, [CollectionTrees.As<IEnumerable<T>>(items), Expression.Lambda<Func<T, IEnumerable<V>>>(CollectionTrees.As<IEnumerable<V>>(body), item)]);

    private static MethodCallExpression Body<TResult>(Expression<Func<IEnumerable<T>, IEnumerable<TResult>>> template)
        => (MethodCallExpression)template.Body;
}

internal static class CollectionTrees
{
    public static Expression As<TItems>(Expression items) => items.Type.IsValueType ? Expression.Convert(items, typeof(TItems)) : items;
}
