using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

// Compare <v1.jsonl> <working.jsonl> <corpus folder> <expected-counts.json> <allowed-differences.json> <report.txt>
var v1 = Cases(args[0]);
var working = Cases(args[1]);
var expected = JsonNode.Parse(File.ReadAllText(args[3]))!.AsObject();
var allowed = JsonSerializer.Deserialize(File.ReadAllText(args[4]), Json.Default.AllowedDifferenceArray)!;

var differences = v1.Keys.Union(working.Keys).SelectMany(id => Differences(id, v1.GetValueOrDefault(id), working.GetValueOrDefault(id))).ToList();
var covered = new int[allowed.Length];
var unlisted = new List<Difference>();
foreach (var difference in differences)
{
    var entry = Array.FindIndex(allowed, x => Regex.IsMatch(difference.Id, x.Id) && Regex.IsMatch(difference.Field, x.Field)
        && Regex.IsMatch(difference.V1 ?? "", x.V1 ?? "") && Regex.IsMatch(difference.Working ?? "", x.Working ?? ""));
    if (entry < 0)
        unlisted.Add(difference);
    else
        covered[entry]++;
}

var problems = new List<string>();

// A corpus that lost cases must not pass
var actual = CountsOf(v1.Keys, args[2]);
foreach (var name in expected.Select(x => x.Key).Union(actual.Keys))
{
    var (want, got) = ((int?)expected[name] ?? 0, actual.GetValueOrDefault(name));
    Console.WriteLine($"{name,-24} {got,6} of {want,6} expected");
    if (want != got)
        problems.Add($"{name}: {got} on v1, but expected-counts.json has {want}");
}

for (var i = 0; i < allowed.Length; i++)
{
    if (string.IsNullOrWhiteSpace(allowed[i].Reason))
        problems.Add($"allowed difference {i} has no reason");
    if (covered[i] != allowed[i].Count)
        problems.Add($"allowed difference {i} ({allowed[i].Id} | {allowed[i].Field}) covers {covered[i]} differences, but its count is {allowed[i].Count}{(covered[i] == 0 ? ". It is unused, so delete it" : "")}");
}

File.WriteAllLines(args[5], unlisted.Select(x => x.ToString()));
if (unlisted.Count > 0)
    problems.Add($"{unlisted.Count} unlisted differences in {unlisted.Select(x => x.Id).Distinct().Count()} cases. All of them are in {args[5]}");

Console.WriteLine($"{"all cases",-24} v1 {v1.Count}, working {working.Count}");
Console.WriteLine($"{"differences",-24} {differences.Count}, of which {covered.Sum()} allowed");
foreach (var group in unlisted.GroupBy(x => x.Field).OrderByDescending(x => x.Count()))
{
    Console.WriteLine($"\n{group.Count()} x {group.Key}");
    foreach (var difference in group.Take(3))
        Console.WriteLine(difference);
}

foreach (var problem in problems)
    Console.WriteLine($"FAIL {problem}");
Console.WriteLine(problems.Count == 0 ? "OK" : "NOT OK");
return problems.Count == 0 ? 0 : 1;

static Dictionary<string, JsonObject> Cases(string path)
    => File.ReadLines(path).Select(x => JsonNode.Parse(x)!).ToDictionary(x => (string)x["id"]!, x => x["seen"]!.AsObject());

static IEnumerable<Difference> Differences(string id, JsonObject? v1, JsonObject? working)
{
    if (v1 is null || working is null)
        return [new Difference(id, "case", v1 is null ? "missing" : "present", working is null ? "missing" : "present")];
    return v1.Select(x => x.Key).Union(working.Select(x => x.Key))
        .Select(field => new Difference(id, field, (string?)v1[field], (string?)working[field]))
        .Where(x => x.V1 != x.Working);
}

static Dictionary<string, int> CountsOf(IEnumerable<string> ids, string corpus)
{
    var counts = ids.GroupBy(x => x[..x.IndexOf('/')]).ToDictionary(x => x.Key, x => x.Count());

    // Each line of the harvested tests that calls QueryKit, against the lines that a harvested case came from
    var reached = ids.Where(x => x.StartsWith("harvest/")).Select(x => x[..x.IndexOf(' ')]).ToHashSet();
    var calls = Directory.EnumerateFiles(corpus, "*Tests.cs", SearchOption.AllDirectories)
        .SelectMany(file => File.ReadLines(file).Select((text, i) => (Text: text, Site: $"harvest/{(file.Contains("Integration") ? "integration" : "unit")}/{Path.GetFileName(file)}:{i + 1}")))
        .Where(x => Regex.IsMatch(x.Text, @"\b(ParseFilter|ParseSort|ApplyQueryKit|ApplyQueryKitFilter|ApplyQueryKitSort)\b(<\w+>)?\("))
        .Select(x => x.Site).ToHashSet();
    counts["call sites in the tests"] = calls.Count;
    counts["call sites reached"] = reached.Count;
    foreach (var site in calls.Except(reached).Order())
        Console.WriteLine($"not reached: {site}");
    return counts;
}

internal sealed record Difference(string Id, string Field, string? V1, string? Working)
{
    public override string ToString() => $"{Id}\n  {Field}\n    v1      {V1 ?? "(none)"}\n    working {Working ?? "(none)"}";
}

/// <summary>Id, Field, V1, and Working are regular expressions. Count is the exact number of differences that the entry covers.</summary>
internal sealed record AllowedDifference(string Id, string Field, string? V1, string? Working, int Count, string Reason);

[System.Text.Json.Serialization.JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true)]
[System.Text.Json.Serialization.JsonSerializable(typeof(AllowedDifference[]))]
internal sealed partial class Json : System.Text.Json.Serialization.JsonSerializerContext;
