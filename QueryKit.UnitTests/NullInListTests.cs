namespace QueryKit.UnitTests;

using Configuration;
using Exceptions;
using FluentAssertions;

public class NullInListTests
{
    private static readonly Row[] Rows =
    [
        new() { Id = 1, Title = "a", Rating = 1, Price = 1, Day = new DateTime(2020, 1, 1), On = true, Mark = 'a', Size = Size.Big, Key = new("00000001-0000-0000-0000-000000000000"), Code = new Code("a"), Tags = ["a"], Levels = [1], Kids = [new() { Title = "a", Rating = 1 }] },
        new() { Id = 2, Tags = ["b", null], Levels = [2, null], Kids = [new() { Title = "b", Rating = 2 }, new()] },
        new() { Id = 3, Title = "null", Rating = 3, Price = 3, Day = new DateTime(2023, 1, 1), On = false, Mark = 'c', Size = Size.Small, Key = new("00000003-0000-0000-0000-000000000000"), Code = new Code("null"), Tags = ["null"], Levels = [3], Kids = [new() { Title = "null", Rating = 3 }] },
        new() { Id = 4, Title = "", Rating = 0, Price = 0, Tags = [""], Levels = [0], Kids = [new() { Title = "", Rating = 0 }] },
    ];

    [Theory]
    [InlineData("""Title ^^ [null, "a"]""", 1, 2)]
    [InlineData("""Title !^^ [null, "a"]""", 3, 4)]
    [InlineData("""Title ^^* [null, "A"]""", 1, 2)]
    [InlineData("""Title !^^* [null, "A"]""", 3, 4)]
    [InlineData("""Title ^^ [null]""", 2)]
    [InlineData("""Title ^^ ["null"]""", 3)]
    [InlineData("""Title !^^ ["null", "a"]""", 2, 4)]
    [InlineData("""Title ^^ "[a, null]" """, 1, 2)]
    [InlineData(""""Title ^^ """["null", ""]""" """", 3, 4)]
    [InlineData("""Title ^^ ["a", "q", "w", "e", "r", "t", "y", null]""", 1, 2)]
    [InlineData("Rating ^^ [1, null]", 1, 2)]
    [InlineData("Rating !^^ [1, null]", 3, 4)]
    [InlineData("""Rating ^^ "[1, null]" """, 1, 2)]
    [InlineData("Rating ^^ [1, null, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24]", 1, 2)]
    [InlineData("Price ^^ [1.0, null]", 1, 2)]
    [InlineData("Day ^^ [null, 2020-01-01]", 1, 2, 4)]
    [InlineData("On ^^ [null, true]", 1, 2, 4)]
    [InlineData("On !^^ [null, true]", 3)]
    [InlineData("""Mark ^^ [null, "a"]""", 1, 2, 4)]
    [InlineData("""Size ^^ [null, "Big"]""", 1, 2, 4)]
    [InlineData("Key ^^ [null, 00000001-0000-0000-0000-000000000000]", 1, 2, 4)]
    [InlineData("Key !^^ [null, 00000001-0000-0000-0000-000000000000]", 3)]
    public void an_unquoted_null_in_a_list_is_null(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("""^^ [null, "a"]""", 1, 2)]
    [InlineData("""!^^ [null, "a"]""", 3, 4)]
    [InlineData("""%^^ [null, "b"]""", 2)]
    [InlineData("""%!^^ [null, "a"]""", 2, 3, 4)]
    [InlineData("""^^* [null, "A"]""", 1, 2)]
    [InlineData("""!^^* [null, "A"]""", 3, 4)]
    public void a_null_in_a_list_finds_a_null_item(string clause, params int[] expected)
    {
        Matches($"Tags {clause}").Should().Equal(expected);
        Matches($"Kids.Title {clause}").Should().Equal(expected);
    }

    [Theory]
    [InlineData("Levels ^^ [1, null]", 1, 2)]
    [InlineData("Levels !^^ [1, null]", 3, 4)]
    [InlineData("Kids.Rating ^^ [1, null]", 1, 2)]
    [InlineData("Kids.Rating %^^ [2, null]", 2)]
    public void a_null_in_a_list_finds_a_null_number_of_an_item(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Fact]
    public void a_null_in_a_list_finds_a_null_converted_value()
    {
        var config = new QueryKitConfiguration(config => config.Property<Row>(x => x.Code!).HasConversion<string>());

        Matches("""Code ^^ [null, "a"]""", config).Should().Equal(1, 2, 4);
        Matches("""Code !^^ [null, "a"]""", config).Should().Equal(3);
        Matches("""Code ^^ ["null"]""", config).Should().Equal(3);
    }

    [Theory]
    [InlineData("Id ^^ [1, null]")]
    [InlineData("Ref ^^ [null]")]
    [InlineData("""Id ^^ "[1, null]" """)]
    public void a_null_in_a_list_throws_for_a_type_that_has_no_null(string filter)
    {
        var apply = () => Matches(filter);

        apply.Should().Throw<ParsingException>().WithMessage("*'null'*");
    }

    private static int[] Matches(string filter, IQueryKitConfiguration? config = null)
    {
        var ids = Rows.ApplyQueryKitFilter(filter, config).Select(x => x.Id).ToArray();
        Rows.AsQueryable().ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(ids);
        return ids;
    }

    public enum Size { Small, Big }

    public record Code(string Value);

    public class Row
    {
        public int Id { get; set; }
        public Guid Ref { get; set; }
        public string? Title { get; set; }
        public int? Rating { get; set; }
        public decimal? Price { get; set; }
        public DateTime? Day { get; set; }
        public bool? On { get; set; }
        public char? Mark { get; set; }
        public Size? Size { get; set; }
        public Guid? Key { get; set; }
        public Code? Code { get; set; }
        public List<string?> Tags { get; set; } = [];
        public List<int?> Levels { get; set; } = [];
        public List<Kid> Kids { get; set; } = [];
    }

    public class Kid
    {
        public string? Title { get; set; }
        public int? Rating { get; set; }
    }
}
