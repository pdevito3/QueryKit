namespace QueryKit.Harvest;

using System.Text.Json.Nodes;
using Configuration;
using Microsoft.EntityFrameworkCore;

/// <summary>Runs two filters that differ only in values, and counts how many queries EF Core compiles for the second one.</summary>
public class SharedQueryTests
{
    private static readonly string[] Operators = ["==", "!=", ">", "<", ">=", "<="];
    private static readonly string[] TextOperators = ["@=", "_=", "_-=", "!@=", "!_=", "!_-="];
    private static readonly string[] ListOperators = ["^^", "!^^"];
    private static readonly string[] ItemOperators = ["^$", "!^$"];
    private static readonly string[] CountOperators = ["#==", "#!=", "#>", "#<", "#>=", "#<="];

    private static readonly (string Property, string First, string Second, string[] Operators)[] Pairs =
    [
        ("Name", "\"a\"", "\"b\"", ["==", "!=", "==*", "!=*", "@=*", "!@=*", "_=*", "!_=*", "_-=*", "!_-=*", "~~", "!~", .. TextOperators, .. ListOperators, "^^*", "!^^*"]),
        ("Active", "true", "false", ["==", "!="]),
        ("Small", "1", "2", Operators), ("Shorter", "1", "2", Operators), ("Age", "1", "2", [.. Operators, .. ListOperators]), ("Rating", "1", "2", [.. Operators, .. ListOperators]),
        ("Big", "1", "2", Operators), ("Unsigned", "1", "2", Operators), ("Price", "1.5", "2.5", [.. Operators, .. ListOperators]), ("Cost", "1.5", "2.5", Operators),
        ("Weight", "1.5", "2.5", Operators), ("Rate", "1.5", "2.5", Operators), ("Ratio", "1.5", "2.5", Operators),
        ("Level", "\"Low\"", "\"High\"", ["==", "!=", .. ListOperators]), ("MaybeLevel", "\"Low\"", "\"High\"", ["==", "!="]),
        ("Id", "\"6d623e92-d2cf-4496-a2df-f49fa77328ee\"", "\"8b1f0a62-4a5e-4c52-9f39-2a8d8a1c9e11\"", ["==", "!=", "@=", "_=", "_-=", "==*", .. ListOperators]),
        ("ParentId", "\"6d623e92-d2cf-4496-a2df-f49fa77328ee\"", "\"8b1f0a62-4a5e-4c52-9f39-2a8d8a1c9e11\"", ["==", "!=", "@=", .. ListOperators]),
        ("CreatedAt", "\"2022-07-01T00:00:03Z\"", "\"2023-07-01T00:00:03Z\"", [.. Operators, .. ListOperators]), ("SpecificDate", "\"2022-07-01T00:00:03Z\"", "\"2023-07-01T00:00:03Z\"", Operators),
        ("Birthday", "2022-07-01", "2023-07-01", Operators), ("Time", "12:30:00", "13:30:00", Operators), ("Length", "\"01:30:00\"", "\"02:30:00\"", Operators),
        ("Code", "\"7\"", "\"8\"", ["==", "!="]), ("Email", "\"a\"", "\"b\"", ["==", "!="]),
        ("Author.Name", "\"a\"", "\"b\"", ["==", "@=*"]), ("Author.Home.City", "\"a\"", "\"b\"", ["=="]),
        ("Tags", "\"a\"", "\"b\"", ItemOperators), ("Tags", "1", "2", CountOperators), ("Numbers", "1", "2", ItemOperators),
        ("Parts.Name", "\"a\"", "\"b\"", ["==", "%==", "@=*"]), ("Parts.Stock", "1", "2", Operators), ("Parts", "1", "2", CountOperators), ("Parts.Tags", "\"a\"", "\"b\"", ["=="]),
        ("(Age + 1)", "10", "20", Operators), ("(Name, Title)", "\"a\"", "\"b\"", ["==", "@=*"]), ("fullname", "\"a\"", "\"b\"", ["==", "@=*"]), ("stockOver", "1", "2", ["=="])
    ];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_values(bool parameters)
    {
        var config = new QueryKitConfiguration(x =>
        {
            x.ParameterizeFilterValues = parameters;
            x.DbContextType = typeof(WithSoundsLike);
            x.Property<Thing>(t => t.Code).HasConversion<string>();
            x.Property<Thing>(t => t.Email!).HasConversion<string>();
            x.DerivedProperty<Thing>(t => t.FirstName + " " + t.LastName).HasQueryName("fullname");
            x.CustomOperation<Thing>((t, op, value) => t.Parts.Sum(p => p.Stock) > (int)value).HasQueryName("stockOver");
        });
        var options = Database.NewOptions();
        foreach (var (property, first, second, operators) in Pairs)
        foreach (var op in operators)
        {
            var isList = op.Contains("^^");
            Compile($"{property} {op} {(isList ? $"[{first}, {second}]" : first)}");
            var filter = $"{property} {op} {(isList ? $"[{second}, {first}]" : second)}";
            var before = Database.Compilations;
            var sql = Compile(filter);
            Recorder.Write<Thing>($"shared/{(parameters ? "parameters" : "constants")}", "filter", filter,
                new JsonObject { ["compiled again"] = $"{Database.Compilations - before}", ["sql"] = sql });
        }

        string Compile(string filter)
        {
            using var db = Database.Open(options);
            return QueryKit.QueryKitExtensions.ApplyQueryKitFilter(db.Set<Thing>(), filter, config).Select(x => EF.Property<int>(x, Database.Row)).ToQueryString();
        }
    }
}
