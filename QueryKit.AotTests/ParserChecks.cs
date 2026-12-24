namespace QueryKit.AotTests;

using System.Linq.Expressions;
using Configuration;
using Exceptions;

/// <summary>Prints the tree of a filter or a sort, and the rows that it finds. An exception from QueryKit is also a result.</summary>
internal static class ParserChecks
{
    private static readonly string[] Comparisons = ["==", "!=", ">", "<", ">=", "<="];
    private static readonly string[] Texts = ["@=", "!@=", "_=", "!_=", "_-=", "!_-=", "==*", "!=*", "@=*", "!@=*", "_=*", "_-=*"];
    private static readonly string[] Arithmetic = ["+", "-", "*", "/", "%"];
    private static readonly string[] Numbers =
        ["SByte", "Byte", "Short", "UShort", "Int", "UInt", "Long", "ULong", "Int128", "UInt128", "Half", "Float", "Double", "Decimal", "Big"];

    private static readonly (string Name, string Value)[] Others =
    [
        ("Bool", "false"), ("Char", "\"c\""), ("Size", "\"Large\""), ("Size", "1"), ("Text", "\"t\""), ("DateTime", "\"2020-05-05T00:00:00Z\""),
        ("DateTimeOffset", "2020-05-05"), ("DateOnly", "2020-05-05"), ("TimeOnly", "05:00:00"), ("TimeSpan", "\"05:00:00\""),
        ("Guid", "\"00000005-0000-0000-0000-000000000000\""), ("Own", "\"1\"")
    ];

    private static readonly QueryKitConfiguration Config = new(settings =>
    {
        settings.Property<Row>(x => x.First.Age).HasQueryName("age");
        settings.Property<Row>(x => x.Pair.Low).PreventFilter().PreventSort();
        settings.Property<Row>(x => x.Email).HasConversion<string>();
        settings.DerivedProperty<Row>(x => x.First.Name + "/" + x.First.Age).HasQueryName("label");
        settings.DerivedProperty<Row>(x => x.First.Age > 4).HasQueryName("old");
        settings.CustomOperation<Row>((x, op, value) => x.Kids.Sum(kid => kid.Age) > (int)value).HasQueryName("ageOver");
    });

    /// <summary>Returns the number of filters and sorts that gave an exception that is not from QueryKit.</summary>
    public static int Run(Everything<Money>[] everything, Row[] rows)
    {
        var failures = 0;
        foreach (var parameterize in (bool[])[false, true])
        {
            var config = new QueryKitConfiguration(settings => settings.ParameterizeFilterValues = parameterize);
            foreach (var filter in ValueFilters())
            {
                failures += Filter(everything, filter, config);
            }
        }

        string[] filters =
        [
            "First.Name == \"a\" && (First.Age > 4 || Tags ^$ \"y\")", "Kids.Age > 11", "Kids.Age %> 11", "Kids.Name ^^ [\"b\", \"c\"]", "Tags @=* \"X\"", "Kids #> 1",
            "Tags == \"x\"", "Tags == [\"x\", \"y\"]", "Tags ^$* \"X\"", "Tags !^$ \"x\"", "Tags ^^ [\"x\"]", "Tags #== 2", "Scores == 1", "Scores %>= 1", "Scores ^^ [2, 3]", "Scores == [1]",
            "Kids.Things.Decimal == 5", "Kids.Things.MaybeInt == null", "Pair.Low == 1", "Pair.Item1 == 1", "(First.Name, First.Age) == \"a\"", "First.Age == First.Age",
            "(First.Age * 2 + 1) > 10", "First.Name == Tags", "Nope == 1", "First.Age ==", "First.Age == \"x\"", "age > 4", "label @= \"a/\"", "old == true", "ageOver > 14", "Email == \"e\"", "Email ^^ [\"e\"]"
        ];
        foreach (var filter in filters)
        {
            failures += Filter(rows, filter, null) + Filter(rows, filter, Config);
        }

        foreach (var sort in (string[])["First.Age desc", "First.Name, -age", "Pair.Low", "label", "Email", "Tags", "Nope", "Kids.Count"])
        {
            failures += Sort(rows, sort, null) + Sort(rows, sort, Config);
        }

        Console.WriteLine($"{failures} exceptions are not from QueryKit");
        return failures;
    }

    private static IEnumerable<string> ValueFilters()
    {
        foreach (var (name, value) in Numbers.Select(name => (name, "5")).Concat(Others))
        {
            foreach (var member in (string[])[name, "Maybe" + name])
            {
                foreach (var op in Comparisons.Concat(Texts))
                {
                    yield return $"{member} {op} {value}";
                }

                yield return $"{member} ^^ [{value}]";
                yield return $"{member} !^^* [{value}]";
                yield return $"{member} == null";
                yield return $"{member} != null";
                yield return $"{member} == Maybe{name}";
            }
        }

        foreach (var name in Numbers)
        {
            foreach (var op in Arithmetic)
            {
                yield return $"({name} {op} 2) > 3";
                yield return $"(Maybe{name} {op} 2) > 3";
                yield return $"({name} {op} {name}) != Maybe{name}";
                if (name is not ("Int128" or "UInt128" or "Half" or "Big"))
                {
                    // .NET refuses to compile this for the other four types in a native app
                    yield return $"(Maybe{name} {op} Maybe{name}) >= {name}";
                }

                yield return $"({name} {op} Decimal) >= 1";
                yield return $"({name} {op} Int) >= 1";
            }
        }
    }

    private static int Filter<T>(T[] rows, string filter, QueryKitConfiguration? config)
        => Print($"{typeof(T).Name}: {filter}", () =>
        {
            var tree = FilterParser.ParseFilter<T>(filter, config);
            return $"{tree} -> {rows.Count(tree.Compile())}";
        });

    private static int Sort<T>(T[] rows, string sort, QueryKitConfiguration? config)
        => Print($"{typeof(T).Name}: {sort}", () => string.Join("; ", SortParser.ParseSort<T>(sort, config).Select(info =>
            $"{info.Expression} {info.IsAscending} -> {string.Join(' ', rows.Select(info.Expression?.Compile() ?? (_ => "ignored")))}")));

    private static int Print(string input, Func<string> answer)
    {
        try
        {
            Console.WriteLine($"{input} => {answer()}");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine($"{input} => {e.GetType().Name}: {e.Message}");
            return e is QueryKitException ? 0 : 1;
        }
    }
}
