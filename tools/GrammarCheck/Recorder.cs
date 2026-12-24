namespace QueryKit.Harvest;

using System.Text.Json;
using Configuration;
using Exceptions;
using QueryKit.Syntax;

/// <summary>
/// Runs one filter or sort through the v2 reader, finds the recorded v1 result of the same case, and writes one line: group, result, id.
/// </summary>
internal static class Recorder
{
    private const string Disagrees = "DISAGREES: ";
    private static readonly StreamWriter Out = new(Cases.Setting("QK_OUT")) { AutoFlush = true };
    private static readonly Dictionary<string, GrammarAnswer> V1Answers = File.ReadLines(Cases.Setting("QK_V1_GRAMMAR"))
        .Select(x => x.Split('\t'))
        .ToDictionary(x => JsonSerializer.Deserialize<string>(x[0])!, x => Enum.Parse<GrammarAnswer>(x[1]));

    public static int Written { get; private set; }

    public static void Filter<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        var v2 = Error((ref nodes) => FilterReader.Read(input, config, ref nodes));
        id = Cases.IdOf<T>(id, "filter", input);
        Write(id, "filter", v1 => CompareFilter(v1, v2, id));
    }

    public static void Sort<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        var v2 = Error((ref nodes) => SortReader.Read(input, ref nodes));
        Write(Cases.IdOf<T>(id, "sort", input), "sort", v1 => CompareSort(v1, v2));
    }

    public static void Generated(string id, string input, IQueryKitConfiguration? config)
    {
        var v2 = Error((ref nodes) => FilterReader.Read(input, config, ref nodes)) switch
        {
            null => GrammarAnswer.Accepts,
            ParsingException => GrammarAnswer.Rejects,
            QueryKitNestingDepthExceededException => GrammarAnswer.TooDeep,
            QueryKitInputLengthExceededException => GrammarAnswer.TooLong,
            var e => throw new InvalidOperationException(id, e)
        };
        var v1 = V1Answers[id];
        WriteLine(id, "filter", v1 == v2 ? $"both say {v2}" : v1 == GrammarAnswer.Unknown ? "v1 stops before the end of the text" : $"{Disagrees}v2 says {v2}, v1 says {v1} for {JsonSerializer.Serialize(input)}");
    }

    private static string CompareFilter(JsonElement v1, Exception? v2, string id)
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
                // v1 stops at the first error, so V1Recorder asked it again with a configuration that has no other errors
                return V1Answers[id] switch
                {
                    GrammarAnswer.Accepts => $"both read, v1 then gives {v1Stops}",
                    GrammarAnswer.Unknown => $"v2 reads, v1 gives {v1Stops} before the end of the text",
                    var answer => $"{Disagrees}v2 reads, v1 gives {v1Stops}, and its grammar {answer}"
                };
            case ParsingException when v1Stops == "a grammar error":
                return "both refuse";
            case ParsingException when v1Stops != "no error":
                return V1Answers[id] switch
                {
                    GrammarAnswer.Rejects => $"both refuse, v1 gives {v1Stops} first (break: the grammar error wins)",
                    GrammarAnswer.Unknown => $"v2 refuses, v1 gives {v1Stops} before the end of the text",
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

    private static void Write(string id, string kind, Func<JsonElement, string> compare)
        => WriteLine(id, kind, Cases.V1.TryGetValue(id, out var v1) ? compare(v1) : $"{Disagrees}v1 has no such case");

    private static void WriteLine(string id, string kind, string result)
    {
        lock (Out)
        {
            Out.WriteLine($"{id[..id.IndexOf('/')]}\t{kind}\t{result}\t{JsonSerializer.Serialize(id)}");
            Written++;
        }
    }
}
