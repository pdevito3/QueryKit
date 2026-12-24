namespace QueryKit.Harvest;

using System.Text.Json;
using Configuration;
using Exceptions;
using QueryKit.Syntax;
using QueryKit.UnitTests.Syntax;

/// <summary>
/// Runs one filter or sort through the v2 reader, finds the recorded v1 result of the same case, and writes one line: group, result, id.
/// </summary>
internal static class Recorder
{
    private const string Disagrees = "DISAGREES: ";
    private static readonly StreamWriter Out = new(Setting("QK_OUT")) { AutoFlush = true };
    private static readonly Dictionary<string, int> Ids = [];
    private static readonly Dictionary<IQueryKitConfiguration, IQueryKitConfiguration> GrammarConfigs = [];
    private static readonly Dictionary<string, JsonElement> V1 = File.ReadLines(Setting("QK_V1"))
        .Select(x => JsonDocument.Parse(x).RootElement)
        .ToDictionary(x => x.GetProperty("id").GetString()!, x => x.GetProperty("seen"));

    public static int Written { get; private set; }

    public static void Filter<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        var v2 = Error((ref nodes) => FilterReader.Read(input, config, ref nodes));
        Write<T>(id, "filter", input, v1 => CompareFilter(v1, v2, input, config));
    }

    public static void Sort<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        var v2 = Error((ref nodes) => SortReader.Read(input, ref nodes));
        Write<T>(id, "sort", input, v1 => CompareSort(v1, v2));
    }

    private static string CompareFilter(JsonElement v1, Exception? v2, string input, IQueryKitConfiguration? config)
    {
        var type = v1.TryGetProperty("error type", out var name) ? name.GetString() : null;
        var v1Stops = type switch
        {
            null => "no error",
            _ when type == typeof(ParsingException).FullName => v1.GetProperty("error data").GetString()!.EndsWith("line= column=") ? "a value error" : "a grammar error",
            _ => type[(type.LastIndexOf('.') + 1)..]
        };

        switch (v2)
        {
            case null when v1Stops == "no error":
                return "both read";
            case null when v1Stops is "a grammar error" or nameof(QueryKitNestingDepthExceededException) or nameof(QueryKitInputLengthExceededException):
                return $"{Disagrees}v2 reads, v1 gives {v1Stops}";
            case null:
                // v1 stops at the first error, so ask it again with a configuration that has no other errors
                return V1Grammar.Ask(input, GrammarConfigOf(config)) switch
                {
                    V1Grammar.Answer.Accepts => $"both read, v1 then gives {v1Stops}",
                    V1Grammar.Answer.Unknown => $"v2 reads, v1 gives {v1Stops} before the end of the text",
                    var answer => $"{Disagrees}v2 reads, v1 gives {v1Stops}, and its grammar {answer}"
                };
            case ParsingException when v1Stops == "a grammar error":
                return "both refuse";
            case ParsingException when v1Stops != "no error":
                return V1Grammar.Ask(input, GrammarConfigOf(config)) switch
                {
                    V1Grammar.Answer.Rejects => $"both refuse, v1 gives {v1Stops} first (break: the grammar error wins)",
                    V1Grammar.Answer.Unknown => $"v2 refuses, v1 gives {v1Stops} before the end of the text",
                    var answer => $"{Disagrees}v2 refuses, v1 gives {v1Stops}, and its grammar {answer}"
                };
            case QueryKitException when v2.GetType().FullName == type && v2.Message == v1.GetProperty("error message").GetString():
                return $"both give {v1Stops}";
            default:
                return $"{Disagrees}v2 gives {v2.GetType().Name}, v1 gives {v1Stops}";
        }
    }

    private static string CompareSort(JsonElement v1, Exception? v2)
    {
        var message = v1.TryGetProperty("error message", out var text) ? text.GetString()! : "";
        var v1Refuses = message.StartsWith("Invalid direction");
        if (v2 is null)
        {
            return v1Refuses ? $"{Disagrees}v2 reads, v1 gives {message}" : message == "" ? "both read" : "both read, v1 then gives an error about a property";
        }

        return v2.Message == message ? "both refuse"
            : message != "" && !v1Refuses ? "both refuse, v1 gives an error about a property first (break: the grammar error wins)"
            : $"{Disagrees}v2 gives {v2.Message}, v1 gives {message}";
    }

    private static IQueryKitConfiguration GrammarConfigOf(IQueryKitConfiguration? config)
    {
        if (config is null)
        {
            return V1Grammar.ConfigFor(null);
        }

        lock (GrammarConfigs)
        {
            return GrammarConfigs.TryGetValue(config, out var known) ? known : GrammarConfigs[config] = V1Grammar.ConfigFor(config);
        }
    }

    private delegate int Reading(ref SyntaxBuffer nodes);

    private static Exception? Error(Reading read)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            read(ref nodes);
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
        finally
        {
            nodes.Dispose();
        }
    }

    // The ids are the same as in Differential/Recorder.cs
    private static void Write<T>(string id, string kind, string input, Func<JsonElement, string> compare)
    {
        var group = id[..id.IndexOf('/')];
        id = $"{id} <{typeof(T).Name}> {kind}: {(input.Length > 300 ? $"{input[..300]}... ({input.Length})" : input)}";
        lock (Ids)
        {
            var count = Ids[id] = Ids.GetValueOrDefault(id) + 1;
            id = count == 1 ? id : $"{id} #{count}";
            var result = V1.TryGetValue(id, out var v1) ? compare(v1) : $"{Disagrees}v1 has no such case";
            Out.WriteLine($"{group}\t{kind}\t{result}\t{JsonSerializer.Serialize(id)}");
            Written++;
        }
    }

    private static string Setting(string name)
        => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"Set {name}. tools/grammar.sh does this.");
}
