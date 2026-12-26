namespace QueryKit.UnitTests;

using FluentAssertions;
using Memory;

// The formal check of the joins covers the steps and not the compiled code, so this test compares the two on generated filters.
public class CompiledFilterTests
{
    private static readonly string[] Comparisons = ["==", "!=", "<", "<=", ">", ">="];
    private static readonly string[] TextOperators = ["==", "!=", "@=", "!@=", "_=", "!_=", "_-=", "!_-=", "==*", "!=*", "@=*", "!_=*"];
    private static readonly string[] Numbers = ["Age", "Rank", "Price", "Cost", "Total", "Hits", "Boss.Hits", "Boss.Age", "Boss.Rank", "Boss.Cost", "Boss.Boss.Age", "Boss.Rank.Value", "Boss.Spot.Low", "Boss.Spot.High"];
    private static readonly string[] Texts = ["Name", "Nick", "Boss.Name", "Boss.Nick", "Boss.Boss.Nick", "Boss.Spot.Label"];
    private static readonly string[] Lists = ["Tags", "Scores", "Boss.Tags", "Boss.Scores", "Team", "Boss.Team", "Team.Tags"];

    [Fact]
    public void compiled_code_gives_the_rows_that_the_steps_give()
    {
        var random = new Random(1);
        var rows = Rows();
        var withRows = 0;
        for (var i = 0; i < 1_200; i++)
        {
            var filter = Filter(random, depth: 4);
            var steps = Results(rows, () => rows.ApplyQueryKitFilter(filter));

            Results(rows, () => rows.Where(RowFilter.Create<Person>(filter, null, compile: true))).Should().Be(steps, filter);
            withRows += steps.Length > 0 && char.IsDigit(steps[0]) ? 1 : 0;
        }

        withRows.Should().BeGreaterThan(700);
    }

    [Fact]
    public void a_getter_cannot_change_a_struct_of_the_row()
    {
        const string filter = "Count.Next == 1 && Count.Next == 1 && Count.Inner.Next == 1 && Count.Inner.Next == 1";
        Holder[] rows = [new()];

        rows.ApplyQueryKitFilter(filter).Should().ContainSingle();
        rows.Where(RowFilter.Create<Holder>(filter, null, compile: true)).Should().ContainSingle();
        rows[0].Count.Reads.Should().Be(0);
    }

    private static string Filter(Random random, int depth)
    {
        if (depth == 0 || random.Next(5) == 0)
        {
            return Clause(random);
        }

        var (left, right) = (Filter(random, depth - 1), Filter(random, depth - 1));
        var join = random.Next(2) == 0 ? "&&" : "||";
        return random.Next(3) == 0 ? $"{left} {join} {right}" : $"({left}) {join} ({right})";
    }

    private static string Clause(Random random)
    {
        return random.Next(9) switch
        {
            0 or 1 => $"{One(Numbers)} {One(Comparisons)} {random.Next(3)}",
            2 => $"{One(Numbers)} {One(Comparisons)} {One(Numbers)}",
            3 => $"({One(Numbers)} {One("+", "-", "*")} {One(Numbers)}) {One(Comparisons)} {One(Numbers)}",
            4 => $"({One(Numbers)} {One("+", "-", "*", "/", "%")} {Number()}) {One(Comparisons)} {Number()}",
            5 => $"{One(Texts)} {One(TextOperators)} \"{One("a", "b", "ab", "")}\"",
            6 => $"{One(Texts)} {One(TextOperators)} {One(Texts)}",
            7 => $"{One(Lists)} {One("#==", "#!=", "#>", "#<=")} {random.Next(3)}",
            _ => One("Boss.Tags == \"a\"", "Tags %!= \"a\"", "Boss.Age ^^ [1, 2]", "Boss.Rank.HasValue == false", "Rank.HasValue == true", "Boss.Rank == null", "Boss.Nick != null", "Team.Age > 1",
                "Ranks.HasValue == false", "Ranks.HasValue %!= false", "Boss.Ranks.HasValue !^$ false", "Team.Rank.HasValue ^^ [false]", "Ranks %!= 1",
                "Badge == Boss.Badge", "Badge != Medal", "Medal >= Boss.Badge", "(Badge + Boss.Medal) > Medal")
        };

        string One(params string[] values) => values[random.Next(values.Length)];
        string Number() => One("0", "1", "2", "1.5");
    }

    private static string Results(Person[] rows, Func<IEnumerable<Person>> filter)
    {
        try
        {
            return string.Join(",", filter().Select(row => Array.IndexOf(rows, row)));
        }
        catch (Exception e)
        {
            return $"{e.GetType().Name}: {e.Message}";
        }
    }

    private static Person[] Rows()
    {
        var random = new Random(2);
        var rows = new Person[40];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new Person
            {
                Name = One("a", "b", "AB", ""), Nick = One("a", "Ab", null), Age = random.Next(4), Rank = random.Next(3) == 0 ? null : random.Next(4), Price = random.Next(4), Total = random.Next(8) == 0 ? double.NaN : random.Next(-2, 3), Hits = random.Next(6) == 0 ? ulong.MaxValue : (ulong)random.Next(4),
                Cost = random.Next(3) == 0 ? null : random.Next(4), Spot = new Spot(random.Next(4), random.Next(2) == 0 ? null : 2, One("a", "b", null)), Tags = random.Next(3) == 0 ? null : [.. rows.Take(random.Next(Math.Min(i, 2) + 1)).Select(x => x.Nick)],
                Scores = random.Next(3) == 0 ? null : [.. Enumerable.Range(0, random.Next(3))], Ranks = random.Next(3) == 0 ? null : [.. rows.Take(random.Next(Math.Min(i, 2) + 1)).Select(x => x.Rank)], Badge = random.Next(3) == 0 ? null : new Badge(random.Next(3)), Medal = random.Next(3) == 0 ? null : new Medal(random.Next(3)), Boss = i < 5 || random.Next(4) == 0 ? null : rows[random.Next(i)], Team = random.Next(3) == 0 ? null : [.. rows.Take(random.Next(Math.Min(i, 2) + 1))]
            };
        }

        return rows;

        string? One(params string?[] values) => values[random.Next(values.Length)];
    }

    public class Holder
    {
        public Counter Count;
    }

    public struct Counter
    {
        public int Reads;
        public InnerCounter Inner;
        public int Next => ++Reads;
    }

    public struct InnerCounter
    {
        public int Reads;
        public int Next => ++Reads;
    }

    public readonly record struct Spot(int Low, decimal? High, string? Label);

    public record Medal(int Level)
    {
        public static bool operator >(Medal? left, Medal? right) => left?.Level > right?.Level;
        public static bool operator <(Medal? left, Medal? right) => left?.Level < right?.Level;
        public static bool operator >=(Medal? left, Medal? right) => left?.Level >= right?.Level;
        public static bool operator <=(Medal? left, Medal? right) => left?.Level <= right?.Level;
        public static Medal? operator +(Medal? left, Medal? right) => left is null || right is null ? null : new Medal(left.Level + right.Level);
    }

    public record Badge(int Level) : Medal(Level);

    public class Person
    {
        public string? Name { get; init; }
        public string? Nick { get; init; }
        public int Age { get; init; }
        public int? Rank { get; init; }
        public decimal Price { get; init; }
        public double Total { get; init; }
        public ulong Hits { get; init; }
        public decimal? Cost { get; init; }
        public Spot Spot { get; init; }
        public List<string?>? Tags { get; init; }
        public int[]? Scores { get; init; }
        public List<int?>? Ranks { get; init; }
        public Badge? Badge { get; init; }
        public Medal? Medal { get; init; }
        public Person? Boss { get; init; }
        public List<Person>? Team { get; init; }
    }
}
