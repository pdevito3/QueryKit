namespace Library;

using QueryKit;

public static class Searches
{
    public static int Search<T>(this IEnumerable<T> rows, string filter) where T : class => rows.ApplyQueryKitFilter(filter).Count();
}

internal static class InternalSearches
{
    internal static int Find<T>(IEnumerable<T> rows, string filter) where T : class => rows.ApplyQueryKitFilter(filter).Count();
}

internal class InternalList<T> : List<T> where T : class
{
    public int Search(string filter) => this.ApplyQueryKitFilter(filter).Count();
}
