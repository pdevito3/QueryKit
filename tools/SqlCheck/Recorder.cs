namespace QueryKit.Harvest;

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Configuration;
using Microsoft.EntityFrameworkCore;
using Real = QueryKit.QueryKitExtensions;

/// <summary>Runs one filter or sort on PostgreSQL and writes the SQL, its parameters, and the rows, one JSON line for each case.</summary>
internal static class Recorder
{
    // EF Core takes a stack frame for each clause of a chain
    private const int TooLongForEfCore = 5_000;
    private static readonly StreamWriter Out = new(Environment.GetEnvironmentVariable("QK_OUT") ?? "sql.jsonl") { AutoFlush = true };
    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly Dictionary<string, int> Ids = [];

    public static int Written { get; private set; }

    public static void Filter<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
        => Run<T>(id, "filter", input, query => Real.ApplyQueryKitFilter(query, input, V1Configuration.Or(config)));

    public static void Sort<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
        => Run<T>(id, "sort", input, query => Real.ApplyQueryKitSort(query, input, V1Configuration.Or(config)));

    private static void Run<T>(string id, string kind, string input, Func<IQueryable<T>, IQueryable<T>> apply) where T : class
    {
        Written++;
        if (!Database.Has<T>() || input.Length > TooLongForEfCore)
        {
            return;
        }

        var seen = new JsonObject();
        using var db = Database.Open();
        IQueryable<T> query;
        try
        {
            query = apply(db.Set<T>());
        }
        catch (Exception)
        {
            // Differential compares the errors
            seen["sql"] = "refused";
            Write<T>(id, kind, input, seen);
            return;
        }

        try
        {
            var found = query.Select(x => EF.Property<int>(x, Database.Row)).ToList();
            seen["rows"] = string.Join(",", kind == "sort" ? found : found.Order().ToList());
        }
        catch (Exception e)
        {
            seen["rows"] = $"{e.GetType()}: {e.Message}";
        }

        seen["sql"] = Database.LastCommand;
        Write<T>(id, kind, input, seen);
    }

    public static void Write<T>(string id, string kind, string input, JsonObject seen)
    {
        id = $"{id} <{typeof(T).Name}> {kind}: {(input.Length > 300 ? $"{input[..300]}... ({input.Length})" : input)}";
        var count = Ids[id] = Ids.GetValueOrDefault(id) + 1;
        Out.WriteLine(new JsonObject { ["id"] = count == 1 ? id : $"{id} #{count}", ["seen"] = seen }.ToJsonString(Readable));
    }
}
