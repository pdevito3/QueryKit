namespace QueryKit.UnitTests;

using Configuration;
using FluentAssertions;

public class NullTextInCollectionTests
{
    private static readonly Row[] Rows =
    [
        new() { Id = 1, Other = "x", Tags = ["x", null], Kids = [new() { Title = null }, new() { Title = "x" }] },
        new() { Id = 2, Other = "Y", Tags = ["Y"], Kids = [new() { Title = "Y" }] },
        new() { Id = 3, Other = "x", Tags = [null], Kids = [new() { Title = null }] },
        new() { Id = 4, Other = "x" },
    ];

    [Theory]
    [InlineData("@= \"Y\"", 2)]
    [InlineData("_= \"Y\"", 2)]
    [InlineData("_-= \"Y\"", 2)]
    [InlineData("@=* \"y\"", 2)]
    [InlineData("==* \"y\"", 2)]
    [InlineData("^$* \"y\"", 2)]
    [InlineData("%@= \"x\"", 4)]
    [InlineData("%==* \"X\"", 4)]
    [InlineData("%@=* \"y\"", 2, 4)]
    [InlineData("!@= \"Y\"", 1, 3, 4)]
    [InlineData("!_= \"Y\"", 1, 3, 4)]
    [InlineData("!_-=* \"y\"", 1, 3, 4)]
    [InlineData("!@= \"x\"", 2, 3, 4)]
    [InlineData("!^$* \"X\"", 2, 3, 4)]
    [InlineData("!=* \"x\"", 1, 2, 3)]
    [InlineData("%!=* \"x\"", 2, 3, 4)]
    [InlineData("%!@= \"x\"", 1, 2, 3)]
    public void a_null_text_contains_nothing_and_matches_a_negative_operator(string clause, params int[] expected)
    {
        Matches($"Tags {clause}").Should().Equal(expected);
        Matches($"Kids.Title {clause}").Should().Equal(expected);
        Matches($"titles {clause}", new QueryKitConfiguration(config => config.DerivedProperty<Row>(x => x.Kids.Select(k => k.Title)).HasQueryName("titles")))
            .Should().Equal(expected);
    }

    [Theory]
    [InlineData("Tags @= Other", 1, 2)]
    [InlineData("Tags ==* Other", 1, 2)]
    [InlineData("Tags !@= Other", 3, 4)]
    [InlineData("Kids.Title %@= Other", 2, 4)]
    public void a_null_text_beside_a_property_follows_the_same_rule(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Fact]
    public void a_null_collection_still_throws()
    {
        var apply = () => new[] { new Row { Tags = null! } }.ApplyQueryKitFilter("Tags @= \"x\"").ToList();

        apply.Should().Throw<ArgumentNullException>();
    }

    private static int[] Matches(string filter, IQueryKitConfiguration? config = null)
    {
        var ids = Rows.ApplyQueryKitFilter(filter, config).Select(x => x.Id).ToArray();
        Rows.AsQueryable().ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(ids);
        return ids;
    }

    public class Row
    {
        public int Id { get; set; }
        public string? Other { get; set; }
        public List<string?> Tags { get; set; } = [];
        public List<Kid> Kids { get; set; } = [];
    }

    public class Kid
    {
        public string? Title { get; set; }
    }
}
