namespace QueryKit;

using System.Linq.Expressions;
using Binding;
using Configuration;
using Generated;
using Trees;

public static class FilterParser
{
    /// <summary>
    /// Generates an expression that filters data of the specified type.
    /// </summary>
    /// <param name="input">A string that defines the filter.</param>
    /// <param name="config">An optional configuration with logical aliases, comparison aliases, and property mappings.</param>
    /// <typeparam name="T">The type of data to be filtered.</typeparam>
    /// <returns>A lambda expression that applies the filter.</returns>
    public static Expression<Func<T, bool>> ParseFilter<T>(string input, IQueryKitConfiguration? config = null)
    {
        var row = Expression.Parameter(typeof(T), "x");
        var builder = new TreeBuilder(row, (config as IQueryKitFilterBehavior)?.ParameterizeFilterValues ?? true);
        return Expression.Lambda<Func<T, bool>>(
            FilterBinder<Expression, TreeBuilder>.Bind(input, QueryKitMetadata.Of<T>(), config, builder), row);
    }
}
