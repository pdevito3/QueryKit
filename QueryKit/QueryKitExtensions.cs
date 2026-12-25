namespace QueryKit;

using Binding;
using Configuration;
using Generated;
using Memory;

public static class QueryKitExtensions
{
    public static IQueryable<TEntity> ApplyQueryKit<TEntity>(this IQueryable<TEntity> source, QueryKitData queryKitData)
        where TEntity : class
    {
        var appliedQueryable = source;
        if (!string.IsNullOrWhiteSpace(queryKitData.Filters))
        {
            appliedQueryable = appliedQueryable.ApplyQueryKitFilter(queryKitData.Filters, queryKitData.Configuration);
        }
        
        if (!string.IsNullOrWhiteSpace(queryKitData.SortOrder))
        {
            appliedQueryable = appliedQueryable.ApplyQueryKitSort(queryKitData.SortOrder, queryKitData.Configuration);
        }

        return appliedQueryable;
    }
    
    public static IQueryable<TEntity> ApplyQueryKitFilter<TEntity>(this IQueryable<TEntity> source, string filter, IQueryKitConfiguration? config = null) 
        where TEntity : class
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return source;
        }

        var expression = FilterParser.ParseFilter<TEntity>(filter, config);
        return source.Where(expression);
    }

    public static IOrderedQueryable<T> ApplyQueryKitSort<T>(this IQueryable<T> queryable, string sortExpression, IQueryKitConfiguration? config = null)
    {
        var sortLambdas = SortParser.ParseSort<T>(sortExpression, config);

        if (sortLambdas.Count == 0 || sortLambdas[0].Expression is null)
            return queryable.OrderBy(_ => 0);

        var firstSortInfo = sortLambdas[0];
        var orderedQueryable = firstSortInfo.IsAscending ? queryable.OrderBy(firstSortInfo.Expression!) : queryable.OrderByDescending(firstSortInfo.Expression!);

        for (var i = 1; i < sortLambdas.Count; i++)
        {
            var sortInfo = sortLambdas[i];
            if (sortInfo.Expression != null)
                orderedQueryable = sortInfo.IsAscending
                    ? orderedQueryable.ThenBy(sortInfo.Expression)
                    : orderedQueryable.ThenByDescending(sortInfo.Expression);
        }

        return orderedQueryable;
    }
    
    public static IEnumerable<TEntity> ApplyQueryKit<TEntity>(
        this IEnumerable<TEntity> source,
        QueryKitData queryKitData)
        where TEntity : class
    {
        var applied = source;
        if (!string.IsNullOrWhiteSpace(queryKitData.Filters))
        {
            applied = applied.ApplyQueryKitFilter(queryKitData.Filters, queryKitData.Configuration);
        }

        if (!string.IsNullOrWhiteSpace(queryKitData.SortOrder))
        {
            applied = applied.ApplyQueryKitSort(queryKitData.SortOrder, queryKitData.Configuration);
        }

        return applied;
    }

    public static IEnumerable<TEntity> ApplyQueryKitFilter<TEntity>(
        this IEnumerable<TEntity> source,
        string filter,
        IQueryKitConfiguration? config = null)
        where TEntity : class
    {
        if (string.IsNullOrWhiteSpace(filter))
            return source;

        var row = QueryKitMetadata.Of<TEntity>();
        var first = FilterBinder<StepRange, StepBuilder>.Bind(filter, row, config, new StepBuilder(row)).Close();
        return source.Where<TEntity>(new Func<object, bool>(first.Test));
    }

    public static IOrderedEnumerable<T> ApplyQueryKitSort<T>(
        this IEnumerable<T> source,
        string sortExpression,
        IQueryKitConfiguration? config = null)
    {
        if (string.IsNullOrWhiteSpace(sortExpression))
        {
            return source.OrderBy(_ => 0);
        }

        var row = QueryKitMetadata.Of<T>();
        var sorts = SortBinder.Bind(sortExpression, row, config);
        StackGuard.ReserveForKeys(sorts.Count);
        IOrderedEnumerable<T>? ordered = null;
        foreach (var sort in sorts)
        {
            var key = SortKey.Create(row, sort);
            ordered = ordered is null ? key.First(source, !sort.IsAscending) : key.Then(ordered, !sort.IsAscending);
        }

        return ordered ?? source.OrderBy(_ => 0);
    }
}
