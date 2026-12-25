namespace Benchmarks;

using BenchmarkDotNet.Attributes;
using QueryKit;

public class FilterBenchmarks
{
    private static readonly List<Person> Thousand = Person.Rows(1_000);
    private static readonly List<Person> TwentyThousand = Person.Rows(20_000);
    private static readonly List<Person> HundredThousand = Person.Rows(100_000);

    public static IEnumerable<FilterCase> Filters =>
    [
        new("simple", "Age > 25"),
        new("string", "Name @=* \"n1\""),
        new("typical", "(Name == \"n1\" || Age >= 40) && Score < 100.5 && Home.City != \"c3\""),
        new("in-list", "Age ^^ [1,2,3,4,5,6,7,8,9,10]"),
        new("collection", "Tags ^$ \"a\""),
        new("20 clauses", string.Join(" && ", Enumerable.Range(0, 20).Select(i => $"Age != {i + 100}")))
    ];

    [ParamsSource(nameof(Filters))]
    public required FilterCase Filter { get; set; }

    [Benchmark]
    public object StringToExpression() => FilterParser.ParseFilter<Person>(Filter.Text);

    [Benchmark]
    public bool FirstRow()
    {
        using var rows = Thousand.ApplyQueryKitFilter(Filter.Text).GetEnumerator();
        return rows.MoveNext();
    }

    [Benchmark]
    public int Rows1000() => Thousand.ApplyQueryKitFilter(Filter.Text).Count();

    [Benchmark]
    public int Rows20000() => TwentyThousand.ApplyQueryKitFilter(Filter.Text).Count();

    [Benchmark]
    public int Rows100000() => HundredThousand.ApplyQueryKitFilter(Filter.Text).Count();
}

public class SortBenchmarks
{
    private const string Sort = "Age, Name desc";
    private static readonly List<Person> Ten = Person.Rows(10);
    private static readonly List<Person> Thousand = Person.Rows(1_000);
    private static readonly List<Person> TwentyThousand = Person.Rows(20_000);

    [Benchmark]
    public int Sort10() => Ten.ApplyQueryKitSort(Sort).ToList().Count;

    [Benchmark]
    public int Sort1000() => Thousand.ApplyQueryKitSort(Sort).ToList().Count;

    [Benchmark]
    public int Sort20000() => TwentyThousand.ApplyQueryKitSort(Sort).ToList().Count;

    [Benchmark]
    public object SortToExpressions() => SortParser.ParseSort<Person>("Name desc, Age");
}

public sealed record FilterCase(string Name, string Text)
{
    public override string ToString() => Name;
}

public sealed class Home
{
    public string City { get; set; } = "";
}

public sealed class Person
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Score { get; set; }
    public List<string> Tags { get; set; } = [];
    public Home Home { get; set; } = new();

    public static List<Person> Rows(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new Person { Id = new Guid(i, 0, 0, new byte[8]), Name = $"n{i}", Age = i % 90, Score = i / 3m, Tags = ["a", $"b{i}"], Home = new Home { City = $"c{i % 10}" } })];
}
