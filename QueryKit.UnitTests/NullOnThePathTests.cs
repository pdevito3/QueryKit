namespace QueryKit.UnitTests;

using Configuration;
using FluentAssertions;
using Memory;

// NullOnThePathTests in QueryKit.IntegrationTests has Postgres as the reference. This class has the cases that a database does not have.
public class NullOnThePathTests
{
    [Theory]
    [InlineData("""Home.Place.City == "a" """, 1)]
    [InlineData("""Home.Place.City != "a" """, 2, 3, 4)]
    [InlineData("""Home.Place.Street.Name @= "s" """, 1)]
    [InlineData("""Home.Place.Street.Name !@= "s" """, 2, 3, 4)]
    [InlineData("Home.Place.Floor == 3", 1)]
    [InlineData("Home.Place.Floor == null", 2, 3, 4)]
    [InlineData("Home.Place.Floor.Value != 3", 2, 3, 4)]
    [InlineData("Home.Place.Floor.HasValue == false", 2, 3, 4)]
    [InlineData("Second.Value.City == City", 1)]
    [InlineData("Second.Value.Street.Name == null", 2, 3, 4)]
    [InlineData("Second.Value.Floor > 1", 1)]
    [InlineData("(Home.Place.Floor.Value * 2) == 6", 1)]
    [InlineData("Home.Place.Street.Name @= City", 1)]
    public void a_path_through_a_struct_reads_a_null_as_a_null_value(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("""Home.Code == "a" """, 1)]
    [InlineData("""Home.Code != "a" """, 2, 3, 4)]
    [InlineData("Home.Code == null", 2, 3, 4)]
    [InlineData("Home.Cost > Price", 1)]
    [InlineData("Home.Cost != Price", 1, 2, 4)]
    [InlineData("(Home.Cost + Price) > Price", 1)]
    public void an_operator_of_the_app_does_not_receive_a_null_struct(string filter, params int[] expected)
        => Matches(filter, new QueryKitConfiguration(config => config.Property<Row>(x => x.Home!.Code!).HasConversion<string>())).Should().Equal(expected);

    [Theory]
    [InlineData("""Items.Name == "a" """, 1, 2)]
    [InlineData("""Items.Name != "a" """, 2)]
    [InlineData("""Items.Name %== "a" """, 1, 3, 4)]
    [InlineData("Items.Number %> 0", 1, 3, 4)]
    [InlineData("Items.Name == City", 1)]
    [InlineData("Items #> 1", 1, 2)]
    [InlineData("Items.Name #> 1", 1, 2)]
    [InlineData("Items.Items.Name #== 0", 1, 2, 3, 4)]
    [InlineData("Items.Items.Name %== City", 1, 2, 3, 4)]
    public void a_null_item_has_null_values(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Fact]
    public void a_derived_property_that_gives_a_null_collection_has_no_items()
    {
        var config = new QueryKitConfiguration(config => config.DerivedProperty<Row>(x => x.City == "a" ? new[] { "a" } : null!).HasQueryName("names"));

        Matches("""names == "a" """, config).Should().Equal(1);
        Matches("""names %== "a" """, config).Should().Equal(1, 2, 3, 4);
        Matches("names #== 0", config).Should().BeEmpty();
        Matches("names #!= 1", config).Should().Equal(2, 3, 4);
    }

    [Fact]
    public void an_exception_of_the_app_still_throws()
    {
        var config = new QueryKitConfiguration(config =>
        {
            config.DerivedProperty<Row>(x => x.Home!.Code!.Value).HasQueryName("code");
            config.CustomOperation<Row>((row, op, value) => row.Home!.Code != null).HasQueryName("hasCode");
        });

        foreach (var filter in (string[])["""code == "a" """, "hasCode == true"])
        {
            Rows().Invoking(rows => rows.ApplyQueryKitFilter(filter, config).ToList()).Should().Throw<NullReferenceException>();
        }
    }

    [Theory]
    [InlineData("(Home.Number / 0) > 1")]
    [InlineData("(Home.Total / 0) > 1")]
    public void an_error_that_no_null_causes_still_throws(string filter)
    {
        foreach (var compile in (bool[])[false, true])
        {
            var test = RowFilter.Create<Row>(filter, null, compile);
            Rows().Invoking(rows => rows.Count(test)).Should().Throw<DivideByZeroException>();
        }
    }

    [Fact]
    public void a_queryable_reads_the_path_as_a_database_does_and_throws()
        => Rows().AsQueryable().ApplyQueryKitFilter("""Home.Place.City == "a" """).Invoking(rows => rows.ToList()).Should().Throw<NullReferenceException>();

    private static int[] Matches(string filter, IQueryKitConfiguration? config = null)
    {
        var ids = Rows().ApplyQueryKitFilter(filter, config).Select(x => x.Id).ToArray();
        Rows().Where(RowFilter.Create<Row>(filter, config, compile: true)).Select(x => x.Id).Should().Equal(ids);
        return ids;
    }

    private static Row[] Rows() =>
    [
        new()
        {
            Id = 1, City = "a", Price = new(1), Second = new("a", new Street("s"), 2), Items = [new() { Name = "a", Number = 1 }, new() { Name = "a", Number = 2 }],
            Home = new() { Place = new("a", new Street("sa"), 3), Code = new("a"), Cost = new(5), Number = 5, Total = 5 }
        },
        new() { Id = 2, City = "b", Home = new(), Price = new(1), Items = [new() { Name = "a", Number = 1 }, null] },
        new() { Id = 3, City = "c", Home = new(), Items = [] },
        new() { Id = 4, City = "d" }
    ];

    public readonly record struct Place(string? City, Street? Street, int? Floor);

    public record Street(string Name);

    public record Code(string Value);

    public readonly record struct Money(decimal Amount)
    {
        public static bool operator >(Money left, Money right) => left.Amount > right.Amount;
        public static bool operator <(Money left, Money right) => left.Amount < right.Amount;
        public static Money operator +(Money left, Money right) => new(left.Amount + right.Amount);
    }

    public class Row
    {
        public int Id { get; set; }
        public string City { get; set; } = "";
        public Money Price { get; set; }
        public Place? Second { get; set; }
        public Home? Home { get; set; }
        public List<Item?>? Items { get; set; }
    }

    public class Home
    {
        public Place Place { get; set; }
        public Code? Code { get; set; }
        public Money Cost { get; set; }
        public int Number { get; set; }
        public decimal Total { get; set; }
    }

    public class Item
    {
        public string? Name { get; set; }
        public int Number { get; set; }
        public List<Item>? Items { get; set; }
    }
}
