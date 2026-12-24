namespace QueryKit.Harvest;

using System.Text.Json;

/// <summary>What a grammar says about one text. Unknown is for v1, which can stop on another error before it read the whole text.</summary>
internal enum GrammarAnswer { Accepts, Rejects, TooDeep, TooLong, Unknown }

/// <summary>The recorded v1 results, and the same ids as in Differential/Recorder.cs.</summary>
internal static class Cases
{
    private static readonly Dictionary<string, int> Ids = [];

    public static readonly Dictionary<string, JsonElement> V1 = File.ReadLines(Setting("QK_V1"))
        .Select(x => JsonDocument.Parse(x).RootElement)
        .ToDictionary(x => x.GetProperty("id").GetString()!, x => x.GetProperty("seen"));

    public static string IdOf<T>(string id, string kind, string input)
    {
        id = $"{id} <{typeof(T).Name}> {kind}: {(input.Length > 300 ? $"{input[..300]}... ({input.Length})" : input)}";
        lock (Ids)
        {
            var count = Ids[id] = Ids.GetValueOrDefault(id) + 1;
            return count == 1 ? id : $"{id} #{count}";
        }
    }

    public static string Setting(string name)
        => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name}. tools/grammar.sh does this.");
}
