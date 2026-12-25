namespace QueryKit.UnitTests;

using Exceptions;
using FluentAssertions;

public class NullableItemTests
{
    private static readonly Row[] Rows =
    [
        new() { Id = 1, Age = 1, Rating = 1, Cost = new(1), Price = new(1), Levels = [1, 2], Ranks = [1, null], Kids = [new() { Age = 1, Rating = 1, Cost = new(1), Price = new(1) }] },
        new() { Id = 2, Age = 2, Levels = [1], Ranks = [null], Kids = [new() { Age = 5, Cost = new(5) }] },
        new() { Id = 3, Age = 3, Rating = 3 },
    ];

    [Theory]
    [InlineData("Levels == Rating", 1)]
    [InlineData("Levels ==* Rating", 1)]
    [InlineData("Levels > Rating", 1)]
    [InlineData("Levels != Rating", 1, 2)]
    [InlineData("Levels %!= Rating", 2, 3)]
    [InlineData("Ranks == Age", 1)]
    [InlineData("Ranks !^$ Age", 2, 3)]
    [InlineData("Ranks %== Age", 3)]
    [InlineData("Kids.Age == Rating", 1)]
    [InlineData("Kids.Rating == Age", 1)]
    [InlineData("Kids.Rating !=* Age", 2)]
    [InlineData("Kids.Rating <= Age", 1)]
    [InlineData("Kids.Cost == Price", 1)]
    [InlineData("Kids.Price == Cost", 1)]
    [InlineData("Kids.Price > Cost")]
    [InlineData("Kids.Cost %>= Price", 1, 3)]
    public void an_item_compares_with_a_property_that_differs_only_in_null(string filter, params int[] expected)
    {
        Rows.ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
        Rows.AsQueryable().ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Kids.Age == Total")]
    [InlineData("Kids.Total == Age")]
    public void an_item_does_not_compare_with_a_number_of_another_type(string filter)
    {
        var inMemory = () => Rows.ApplyQueryKitFilter(filter);
        var tree = () => Rows.AsQueryable().ApplyQueryKitFilter(filter);

        inMemory.Should().Throw<ParsingException>();
        tree.Should().Throw<ParsingException>();
    }

    public readonly record struct Money(decimal Amount)
    {
        public static bool operator >(Money left, Money right) => left.Amount > right.Amount;
        public static bool operator <(Money left, Money right) => left.Amount < right.Amount;
        public static bool operator >=(Money left, Money right) => left.Amount >= right.Amount;
        public static bool operator <=(Money left, Money right) => left.Amount <= right.Amount;
    }

    public class Row
    {
        public int Id { get; set; }
        public int Age { get; set; }
        public int? Rating { get; set; }
        public long? Total { get; set; }
        public Money Cost { get; set; }
        public Money? Price { get; set; }
        public List<int> Levels { get; set; } = [];
        public List<int?> Ranks { get; set; } = [];
        public List<Kid> Kids { get; set; } = [];
    }

    public class Kid
    {
        public int Age { get; set; }
        public int? Rating { get; set; }
        public long? Total { get; set; }
        public Money Cost { get; set; }
        public Money? Price { get; set; }
    }
}
