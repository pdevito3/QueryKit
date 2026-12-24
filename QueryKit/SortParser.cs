namespace QueryKit;

using System.Linq.Expressions;
using Binding;
using Configuration;
using Generated;
using Trees;

public static class SortParser
{
    public class SortExpressionInfo<T>
    {
        public Expression<Func<T, object>>? Expression { get; set; }
        public bool IsAscending { get; set; }
    }

    public static List<SortExpressionInfo<T>> ParseSort<T>(string input, IQueryKitConfiguration? config = null)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return [];
        }

        var sorts = new List<SortExpressionInfo<T>>();
        foreach (var sort in SortBinder.Bind(input, QueryKitMetadata.Of<T>(), config))
        {
            sorts.Add(new SortExpressionInfo<T> { Expression = SortTrees.Create<T>(sort), IsAscending = sort.IsAscending });
        }

        return sorts;
    }
}
