namespace QueryKit.UnitTests;

using Configuration;
using Exceptions;
using FluentAssertions;

// No app can catch a stack overflow. When one of these tests fails, the test process ends.
public class StackLimitTests
{
    private static readonly int[] StackSizes = [256 * 1024, 512 * 1024, 1536 * 1024];

    private static readonly QueryKitConfiguration NoLimits = new(settings => (settings.MaxNestingDepth, settings.MaxInputLength, settings.MaxTerms) = (int.MaxValue, int.MaxValue, int.MaxValue));

    // Each entry reads the rows through another chain of calls
    private static readonly Dictionary<string, Func<int, string>> Filters = new()
    {
        ["a path"] = n => $"{Repeat("Self.", n)}Id == 1",
        ["a path through structs"] = n => $"{Repeat("Pair.Owner.", n / 2)}Id == 1",
        ["a path on both sides"] = n => $"{Repeat("Self.", n)}Id == {Repeat("Self.", n)}Id",
        ["a path in arithmetic"] = n => $"({Repeat("Self.", n)}Id + 1) == 2",
        ["a path through collections"] = n => $"{Repeat("Kids.", n)}Id == 1",
        ["a path through collections of structs"] = n => $"Pair.Pairs.{Repeat("Pairs.", n)}Number == 1",
        ["a negative path through collections"] = n => $"{Repeat("Kids.", n)}Id != 2",
        ["the items of a path and a property"] = n => $"{Repeat("Kids.", n)}Id == Id",
        ["the count of a path"] = n => $"{Repeat("Kids.", n)}Kids #== 1",
        ["the count of the values of a path"] = n => $"{Repeat("Kids.", n)}Id #== 1",
        ["a sum"] = n => $"({Repeat("Id + ", n)}0) == {n}",
        ["a sum on the right"] = n => $"({n} + 0) == ({Repeat("Id + ", n)}0)",
        ["a sum with nulls"] = n => $"({Repeat("Rank + ", n)}0) == {n}",
        ["a sum of two types"] = n => $"({Repeat("Id - Price + ", n / 2)}0) == 0",
        ["arithmetic in parentheses"] = n => $"(0 + {Repeat("(1 + ", n)}0{new string(')', n)}) == {n}"
    };

    private static readonly Dictionary<string, Func<int, string>> Sorts = new()
    {
        ["a number"] = n => $"{Repeat("Self.", n)}Id",
        ["a text"] = n => $"{Repeat("Self.", n)}Name desc",
        ["a path through structs"] = n => $"{Repeat("Pair.Owner.", n / 2)}Id"
    };

    public static TheoryData<string, int> FilterCases => Cases(Filters);

    public static TheoryData<string, int> SortCases => Cases(Sorts);

    [Theory]
    [MemberData(nameof(FilterCases))]
    public void a_filter_with_100_levels_runs_on_a_small_stack(string filter, int stackSize)
    {
        var count = 0;

        OnThread(stackSize, () => count = Rows().ApplyQueryKitFilter(Filters[filter](100), NoLimits).Count()).Should().BeNull();

        count.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(FilterCases))]
    public void a_filter_that_needs_too_much_stack_throws_when_QueryKit_builds_it(string filter, int stackSize)
        => OnThread(stackSize, () => Rows().ApplyQueryKitFilter(Filters[filter](TooLong(stackSize)), NoLimits)).Should().BeOfType<ParsingException>();

    [Theory]
    [MemberData(nameof(FilterCases))]
    public void a_filter_throws_when_the_thread_that_reads_the_rows_has_too_little_stack(string filter, int stackSize)
    {
        var rows = Enumerable.Empty<Node>();
        OnThread(256 * 1024 * 1024, () => rows = Rows().ApplyQueryKitFilter(Filters[filter](TooLong(stackSize)), NoLimits)).Should().BeNull();

        OnThread(stackSize, () => rows.Count()).Should().BeOfType<InsufficientExecutionStackException>();
    }

    [Theory]
    [MemberData(nameof(SortCases))]
    public void a_sort_with_100_levels_runs_on_a_small_stack(string sort, int stackSize)
    {
        var ids = new List<int>();

        OnThread(stackSize, () => ids.AddRange(Rows().Append(new Node { Id = 0, Name = "z" }).ApplyQueryKitSort(Sorts[sort](100)).Select(x => x.Id)))
            .Should().BeNull();

        ids.Should().Equal(0, 1);
    }

    [Theory]
    [MemberData(nameof(SortCases))]
    public void a_sort_that_needs_too_much_stack_throws_when_QueryKit_builds_it(string sort, int stackSize)
        => OnThread(stackSize, () => Rows().ApplyQueryKitSort(Sorts[sort](TooLong(stackSize)))).Should().BeOfType<ParsingException>();

    [Theory]
    [MemberData(nameof(SortCases))]
    public void a_sort_throws_when_the_thread_that_reads_the_rows_has_too_little_stack(string sort, int stackSize)
    {
        var rows = Enumerable.Empty<Node>();
        OnThread(256 * 1024 * 1024, () => rows = Rows().Append(new Node { Id = 0 }).ApplyQueryKitSort(Sorts[sort](TooLong(stackSize)))).Should().BeNull();

        OnThread(stackSize, () => rows.ToList()).Should().BeOfType<InsufficientExecutionStackException>();
    }

    // LINQ calls from each key to the next one, so QueryKit can only refuse the sort
    [Theory]
    [InlineData(256 * 1024)]
    [InlineData(512 * 1024)]
    [InlineData(1536 * 1024)]
    public void a_sort_with_too_many_keys_throws_when_QueryKit_builds_it(int stackSize)
    {
        var count = 0;

        OnThread(stackSize, () => count = Rows().ApplyQueryKitSort(Repeat("Id, Name desc, ", 200) + "Id").ToList().Count).Should().BeNull();
        OnThread(stackSize, () => Rows().ApplyQueryKitSort(Repeat("Id, Name desc, ", TooLong(stackSize)) + "Id").ToList()).Should().BeOfType<ParsingException>();

        count.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(FilterCases))]
    public void an_expression_tree_of_any_length_needs_little_stack(string filter, int stackSize)
    {
        var error = OnThread(stackSize, () => FilterParser.ParseFilter<Node>(Filters[filter](TooLong(stackSize)), NoLimits));

        // Only parentheses need stack
        (error is null || filter == "arithmetic in parentheses" && error is ParsingException).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(SortCases))]
    public void the_expression_tree_of_a_sort_needs_little_stack(string sort, int stackSize)
        => OnThread(stackSize, () => SortParser.ParseSort<Node>(Sorts[sort](TooLong(stackSize)))).Should().BeNull();

    private static TheoryData<string, int> Cases(Dictionary<string, Func<int, string>> texts)
    {
        var cases = new TheoryData<string, int>();
        foreach (var name in texts.Keys)
        {
            foreach (var stackSize in StackSizes)
            {
                cases.Add(name, stackSize);
            }
        }

        return cases;
    }

    // The smallest call uses about 50 bytes. On Linux, a new thread can get the stack of a thread that ended, up to 4 times as large.
    private static int TooLong(int stackSize) => 4 * stackSize / 25;

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private static IEnumerable<Node> Rows() => [new() { Id = 1, Name = "a" }];

    private static Exception? OnThread(int stackSize, Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => error = Record.Exception(action), stackSize);
        thread.Start();
        thread.Join();
        return error;
    }

    internal class Node
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int? Rank => Id;
        public decimal Price => Id;
        public Node Self => this;
        public List<Node> Kids => [this];
        public Pair Pair => new() { Owner = this };
    }

    internal struct Pair
    {
        public Node Owner { get; init; }
        public readonly int Number => Owner.Id;
        public readonly Pair[] Pairs => [this];
    }
}
