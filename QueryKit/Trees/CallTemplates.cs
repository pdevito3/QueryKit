namespace QueryKit.Trees;

using System.Linq.Expressions;

// The LINQ calls of a filter on a collection. Each call comes from a lambda that the C# compiler made.

internal static class ItemCalls<T>
{
    private static readonly MethodCallExpression AnyCall = Body<IEnumerable<T>, bool>(items => items.Any(item => true));
    private static readonly MethodCallExpression AllCall = Body<IEnumerable<T>, bool>(items => items.All(item => true));
    private static readonly MethodCallExpression CountCall = Body<IEnumerable<T>, int>(items => items.Count());
    private static readonly MethodCallExpression ContainsCall = Body<ICollection<T>, bool>(list => list.Contains(default!));

    public static MethodCallExpression Any(Expression items, Expression test, ParameterExpression item)
        => AnyCall.Update(null, [items, Expression.Lambda<Func<T, bool>>(test, item)]);

    public static MethodCallExpression All(Expression items, Expression test, ParameterExpression item)
        => AllCall.Update(null, [items, Expression.Lambda<Func<T, bool>>(test, item)]);

    public static MethodCallExpression Count(Expression items) => CountCall.Update(null, [items]);

    public static MethodCallExpression Contains(Expression list, Expression item) => ContainsCall.Update(list, [item]);

    private static MethodCallExpression Body<TItems, TResult>(Expression<Func<TItems, TResult>> template)
        => (MethodCallExpression)template.Body;
}

internal static class MemberCalls<T, V>
{
    private static readonly MethodCallExpression SelectCall = Body<V>(items => items.Select(item => default(V)!));
    private static readonly MethodCallExpression SelectManyCall = Body<V>(items => items.SelectMany(item => Array.Empty<V>()));

    public static MethodCallExpression Select(Expression items, Expression body, ParameterExpression item)
        => SelectCall.Update(null, [items, Expression.Lambda<Func<T, V>>(body, item)]);

    public static MethodCallExpression SelectMany(Expression items, Expression body, ParameterExpression item)
        => SelectMany<IEnumerable<V>>(items, body, item);

    // v1 gives the lambda the type of the collection after the first collection of a path. The type is in the tree that EF Core compares.
    public static MethodCallExpression SelectMany<TCollection>(Expression items, Expression body, ParameterExpression item)
        => SelectManyCall.Update(null, [items, Expression.Lambda<Func<T, TCollection>>(body, item)]);

    private static MethodCallExpression Body<TResult>(Expression<Func<IEnumerable<T>, IEnumerable<TResult>>> template)
        => (MethodCallExpression)template.Body;
}
