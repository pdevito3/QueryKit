namespace QueryKit.Memory;

using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Binding;
using Configuration;
using Generated;

/// <summary>Makes the test for the rows of a filter in memory.</summary>
internal static class RowFilter
{
    /// <summary>From about this number of rows, compiled code repays the time that <c>Compile()</c> takes.</summary>
    public const int MinimumRowsToCompile = 20_000;

    /// <summary><c>Compile()</c> walks the tree with recursion. A filter of this many characters fits in the stack that .NET guarantees.</summary>
    public const int MaximumLengthToCompile = 1_024;

    /// <summary>
    /// True for a collection with many rows. Only these types are certain to count without work and without an exception. A lazy collection
    /// can load its rows when it counts.
    /// </summary>
    public static bool IsLarge<T>(IEnumerable<T> rows)
        => rows switch
        {
            List<T> list => list.Count,
            T[] array => array.Length,
            HashSet<T> set => set.Count,
            _ => 0
        } >= MinimumRowsToCompile;

    public static Func<T, bool> Create<T>(string filter, IQueryKitConfiguration? config, bool compile) where T : class
    {
        var shape = QueryKitMetadata.Of<T>();
        if (compile && RuntimeFeature.IsDynamicCodeCompiled && filter.Length <= MaximumLengthToCompile && RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            var row = Expression.Parameter(typeof(T), "x");
            var test = FilterBinder<CompiledRange, CompiledBuilder>.Bind(filter, shape, config, new CompiledBuilder(row, shape));
            return test.Tree is null ? test.Steps.Close().Test : Expression.Lambda<Func<T, bool>>(test.Tree, row).Compile();
        }

        return FilterBinder<StepRange, StepBuilder>.Bind(filter, shape, config, new StepBuilder(shape)).Close().Test;
    }
}
