namespace Library;

using QueryKit;

public static class Searches
{
    public static int Search<T>(this IEnumerable<T> rows, string filter) where T : class => rows.ApplyQueryKitFilter(filter).Count();
}
