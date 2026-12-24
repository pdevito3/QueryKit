namespace QueryKit.Harvest;

using System.Text.Json;
using Configuration;

/// <summary>
/// Asks the grammar of v1 about each text that v1 did not read, because v1 stops at its first error. Writes one line: id, answer.
/// </summary>
internal static class Recorder
{
    private static readonly StreamWriter Out = new(Cases.Setting("QK_OUT")) { AutoFlush = true };
    private static readonly Dictionary<IQueryKitConfiguration, IQueryKitConfiguration> GrammarConfigs = [];
    private static readonly Lock Writing = new();

    public static int Written { get; private set; }

    public static void Filter<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        id = Cases.IdOf<T>(id, "filter", input);
        var failed = Cases.V1.TryGetValue(id, out var v1) && v1.TryGetProperty("error type", out _);
        lock (Writing)
        {
            if (failed)
            {
                Out.WriteLine($"{JsonSerializer.Serialize(id)}\t{V1Grammar.Ask(input, GrammarConfigOf(config))}");
            }

            Written++;
        }
    }

    public static void Sort<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        Cases.IdOf<T>(id, "sort", input);
        Written++;
    }

    public static void Generated(string id, string input, IQueryKitConfiguration? config)
        => Out.WriteLine($"{JsonSerializer.Serialize(id)}\t{V1Grammar.Ask(input, GrammarConfigOf(config))}");

    private static IQueryKitConfiguration GrammarConfigOf(IQueryKitConfiguration? config)
    {
        if (config is null)
        {
            return V1Grammar.ConfigFor(null);
        }

        return GrammarConfigs.TryGetValue(config, out var known) ? known : GrammarConfigs[config] = V1Grammar.ConfigFor(config);
    }
}
