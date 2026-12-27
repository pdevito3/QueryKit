namespace QueryKit.UnitTests;

using System.Globalization;
using Configuration;
using Exceptions;
using FluentAssertions;

// Rows in memory have no expression tree. QueryKit.AotTests compares every operator and type with the result of the tree,
// so these tests hold only what that comparison cannot show.
public class InMemoryStepsTests
{
    private static readonly QueryKitConfiguration NoLimits = new(settings => (settings.MaxNestingDepth, settings.MaxInputLength, settings.MaxTerms) = (int.MaxValue, int.MaxValue, int.MaxValue));

    [Fact]
    public void a_filter_allocates_nothing_for_each_row()
    {
        const string filter = """(Name == "n1" || Age >= 40) && Home.City != "c3" && Tags @=* "B" """;
        const int rows = 10_000;
        var people = People(rows);

        // One object for each row is at least 24 bytes. The filter itself allocates about 1 KB, and the JIT changes that number.
        BytesForOne(() => people.ApplyQueryKitFilter(filter).Count()).Should().BeLessThan(rows);
    }

    [Fact]
    public void the_lambda_of_a_derived_property_compiles_one_time_for_each_configuration()
    {
        var config = new QueryKitConfiguration(settings => settings.DerivedProperty<Person>(x => x.Age * 2 + 1).HasQueryName("twice"));
        var people = People(10);

        // One Compile() allocates more than 4 KB
        BytesForOne(() => people.ApplyQueryKitFilter("twice > 5", config).Count()).Should().BeLessThan(2 * 1024);
    }

    [Fact]
    public void a_filter_with_10_000_clauses_runs()
    {
        var filter = string.Join(" || ", Enumerable.Range(0, 10_000).Select(i => $"Age == {i + 50}"));

        People(100).ApplyQueryKitFilter(filter, NoLimits).Select(x => x.Age).Should().Equal(Enumerable.Range(50, 50));
    }

    [Fact]
    public void the_deepest_filter_that_the_parser_accepts_runs_on_the_same_thread()
    {
        var deepest = 0;
        var thread = new Thread(
            () =>
            {
                try
                {
                    for (var depth = 16; ; depth *= 2)
                    {
                        // The operator changes at each level, so no two levels share a loop. Each clause goes on to the next one.
                        var levels = Enumerable.Range(0, depth).Select(i => i % 2 == 0 ? "(Age >= 0 && " : "(Age < 0 || ");
                        var filter = string.Concat(levels) + "Age == 7" + new string(')', depth);
                        if (People(10).ApplyQueryKitFilter(filter, NoLimits).Single().Age == 7)
                        {
                            deepest = depth;
                        }
                    }
                }
                catch (ParsingException)
                {
                }
            },
            maxStackSize: 1024 * 1024);
        thread.Start();
        thread.Join();

        deepest.Should().BeGreaterThan(500);
    }

    [Fact]
    public void a_deep_filter_throws_when_the_thread_that_reads_the_rows_has_too_little_stack()
    {
        // On Linux, a new thread can get the stack of a thread that ended, up to 4 times as large
        const int depth = 16_000;
        var levels = Enumerable.Range(0, depth).Select(i => i % 2 == 0 ? "(Age >= 0 && " : "(Age < 0 || ");
        var filter = string.Concat(levels) + "Age == 7" + new string(')', depth);
        IEnumerable<Person>? rows = null;
        List<Person>? found = null;
        Exception? error = null;

        Run(
            () =>
            {
                rows = People(10).ApplyQueryKitFilter(filter, NoLimits);
                found = rows.ToList();
            },
            stackSize: 64 * 1024 * 1024);
        Run(() => error = Record.Exception(() => rows!.Count()), stackSize: 256 * 1024);

        found!.Single().Age.Should().Be(7);
        error.Should().BeOfType<InsufficientExecutionStackException>();

        static void Run(Action action, int stackSize)
        {
            var thread = new Thread(() => action(), stackSize);
            thread.Start();
            thread.Join();
        }
    }

    // ToLower() uses the culture of the thread. In tr-TR, the lower case of 'I' is a dotless i.
    [Theory]
    [InlineData("en-US", "Name ==* \"I\"", 2)]
    [InlineData("tr-TR", "Name ==* \"I\"", 1)]
    [InlineData("en-US", "Name @=* \"I\"", 2)]
    [InlineData("tr-TR", "Name @=* \"I\"", 1)]
    public void an_operator_that_ignores_case_uses_the_culture_of_the_thread(string culture, string filter, int expected)
    {
        var people = new[] { new Person { Name = "i" }, new Person { Name = "I" } };
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            people.ApplyQueryKitFilter(filter).Should().HaveCount(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void a_sort_reads_rows_that_are_structs()
    {
        var points = new[] { new Point { X = 3, Y = 1 }, new Point { X = 1, Y = 2 }, new Point { X = 2, Y = 2 } };

        points.ApplyQueryKitSort("Y desc, X").Should().Equal(points[1], points[2], points[0]);
    }

    private static long BytesForOne(Func<int> run)
    {
        for (var i = 0; i < 3; i++)
        {
            run();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        run();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static List<Person> People(int count)
        => [.. Enumerable.Range(0, count).Select(i => new Person { Name = $"n{i}", Age = i, Tags = ["a", $"b{i}"], Home = new Home { City = $"c{i % 5}" } })];

    public class Person
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public List<string> Tags { get; set; } = [];
        public Home Home { get; set; } = new();
    }

    public class Home
    {
        public string City { get; set; } = "";
    }

    public struct Point
    {
        public int X { get; set; }
        public int Y { get; set; }
    }
}
