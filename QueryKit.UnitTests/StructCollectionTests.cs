namespace QueryKit.UnitTests;

using System.Collections;
using System.Collections.Immutable;
using FluentAssertions;

// An ImmutableArray, an ArraySegment, and a collection of the app are structs. EF Core maps none of them, so 1.18.0 is the reference for a sort.
public class StructCollectionTests
{
    [Theory]
    [InlineData("Tags.Length", 3, 1, 2)]
    [InlineData("Tags.Length desc", 2, 1, 3)]
    [InlineData("Tags.IsEmpty desc, Id", 3, 1, 2)]
    [InlineData("Part.Count", 2, 3, 1)]
    [InlineData("Part.Offset desc", 3, 2, 1)]
    [InlineData("Bag.Size", 1, 3, 2)]
    [InlineData("Bag.Label", 2, 3, 1)]
    [InlineData("Bag.Limit", 3, 1, 2)]
    [InlineData("Bag.Owner.Id", 3, 1, 2)]
    [InlineData("Maybe.Value.Length", 3, 2, 1)]
    [InlineData("Maybe.HasValue desc, Id", 1, 2, 3)]
    [InlineData("Home.Tags.Length", 3, 1, 2)]
    public void a_sort_reads_a_member_of_the_collection(string sort, params int[] expected)
    {
        Rows.ApplyQueryKitSort(sort).Select(x => x.Id).Should().Equal(expected);
        Rows.AsQueryable().ApplyQueryKitSort(sort).Select(x => x.Id).Should().Equal(expected);
    }

    private static readonly Row[] Rows =
    [
        new() { Id = 1, Tags = ["a"], Part = new([1, 2, 3]), Bag = new(1, "c", 5), Maybe = ["a", "b"], Home = new() { Tags = ["a"] } },
        new() { Id = 2, Tags = ["a", "b"], Part = new([1, 2, 3], 1, 1), Bag = new(3, "a", 6), Maybe = ["b"], Home = new() { Tags = ["a", "b"] } },
        new() { Id = 3, Tags = [], Part = new([1, 2, 3, 4], 2, 2), Bag = new(2, "b", null) }
    ];

    public class Row
    {
        public int Id { get; init; }
        public ImmutableArray<string> Tags { get; init; }
        public ArraySegment<int> Part { get; init; }
        public Bag Bag { get; init; }
        public ImmutableArray<string>? Maybe { get; init; }
        public Home? Home { get; init; }
    }

    public class Home
    {
        public int Id { get; init; }
        public ImmutableArray<string> Tags { get; init; }
    }

    public readonly struct Bag(int size, string label, int? limit) : IEnumerable<int>
    {
        public int Size { get; } = size;
        public string Label { get; } = label;
        public int? Limit { get; } = limit;
        public Home? Owner { get; } = limit is null ? null : new() { Id = size };
        public IEnumerator<int> GetEnumerator() => Enumerable.Range(0, Size).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
