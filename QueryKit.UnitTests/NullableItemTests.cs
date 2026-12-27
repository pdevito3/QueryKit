namespace QueryKit.UnitTests;

using System.Collections.Immutable;
using Exceptions;
using FluentAssertions;
using Memory;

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

    public static TheoryData<string, string, int[]> HasValueFilters()
    {
        string[] paths = ["Ranks", "Array", "Set", "Immutable", "Days", "Prices", "Kids.Rating", "Kids.Ranks"];
        (string Operator, int[] Expected)[] cases =
        [
            ("== false", [1, 3]), ("!= false", [1, 2]), ("%== false", [3, 4]), ("%!= false", [2, 4]), ("^$ false", [1, 3]), ("!^$ false", [2, 4]), ("^^ [false]", [1, 3]), ("!^^ [false]", [2, 4]),
            ("== true", [1, 2]), ("%== true", [2, 4]), ("!^$ true", [3, 4]), ("%^^ [true]", [2, 4]), ("== No", [1, 3]), ("%!= No", [2, 4])
        ];
        var filters = new TheoryData<string, string, int[]>();
        foreach (var path in paths)
        {
            foreach (var (op, expected) in cases)
            {
                filters.Add(path, op, expected);
            }
        }

        return filters;
    }

    [Theory]
    [MemberData(nameof(HasValueFilters))]
    public void HasValue_of_a_null_item_is_false(string path, string op, int[] expected)
    {
        var filter = $"{path}.HasValue {op}";
        ItemRow[] rows = [new(1, [5, null]), new(2, [5]), new(3, [null]), new(4, [])];

        rows.ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
        rows.Where(RowFilter.Create<ItemRow>(filter, null, compile: true)).Select(x => x.Id).Should().Equal(expected);
        rows.AsQueryable().ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Nested.HasValue == false")]
    [InlineData("Nested.HasValue #== 1")]
    [InlineData("NestedKids.Rating == 5")]
    public void a_member_of_a_collection_of_collections_is_an_error(string filter)
    {
        ItemRow[] rows = [new(1, [5, null])];
        var inMemory = () => rows.ApplyQueryKitFilter(filter).ToList();
        var tree = () => rows.AsQueryable().ApplyQueryKitFilter(filter).ToList();

        inMemory.Should().Throw<ParsingException>();
        tree.Should().Throw<ParsingException>();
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

    public class ItemRow(int id, int?[] items)
    {
        public int Id => id;
        public bool No => false;
        public List<int?> Ranks { get; } = [.. items];
        public int?[] Array => items;
        public HashSet<int?> Set { get; } = [.. items];
        public ImmutableArray<int?> Immutable { get; } = [.. items];
        public List<DateOnly?> Days { get; } = [.. items.Select(x => x is { } day ? new DateOnly(2020, 1, day) : (DateOnly?)null)];
        public List<Money?> Prices { get; } = [.. items.Select(x => x is { } amount ? new Money(amount) : (Money?)null)];
        public List<Kid> Kids { get; } = [.. items.Select(x => new Kid { Rating = x, Ranks = [x] })];
        public List<List<int?>> Nested { get; } = [[.. items]];
        public List<List<Kid>> NestedKids { get; } = [[.. items.Select(x => new Kid { Rating = x })]];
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
        public List<int?> Ranks { get; set; } = [];
    }
}
