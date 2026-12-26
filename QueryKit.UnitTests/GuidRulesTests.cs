namespace QueryKit.UnitTests;

using Exceptions;
using FluentAssertions;

public class GuidRulesTests
{
    private const string One = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string Two = "bbbbbbbb-0000-0000-0000-000000000002";

    private static readonly Row[] Rows =
    [
        new() { Id = 1, Ref = new(One), Key = new(One), Refs = [new(One)], Keys = [new(One), null], Kids = [new() { Id = new(One), Key = new(Two), Kids = [new() { Id = new(Two) }] }] },
        new() { Id = 2, Ref = new(Two), Refs = [new(Two), new(One)], Keys = [new(Two)], Kids = [new() { Id = new(Two) }, new() { Id = new(One) }] },
        new() { Id = 3 },
    ];

    [Theory]
    [InlineData("Kids.Id == \"AAAAAAAA-0000-0000-0000-000000000001\"", 1, 2)]
    [InlineData("Kids.Id == \"{aaaaaaaa-0000-0000-0000-000000000001}\"", 1, 2)]
    [InlineData("Kids.Id == \"aaaaaaaa000000000000000000000001\"", 1, 2)]
    [InlineData("Kids.Id == AAAAAAAA-0000-0000-0000-000000000001", 1, 2)]
    [InlineData("Kids.Id ==* \"AAAAAAAA-0000-0000-0000-000000000001\"", 1, 2)]
    [InlineData("Kids.Id %== \"AAAAAAAA-0000-0000-0000-000000000001\"", 1, 3)]
    [InlineData("Kids.Id != \"AAAAAAAA-0000-0000-0000-000000000001\"", 2)]
    [InlineData("Kids.Id ^^ [\"AAAAAAAA-0000-0000-0000-000000000001\"]", 1, 2)]
    [InlineData("Kids.Id !^^ [\"BBBBBBBB-0000-0000-0000-000000000002\"]", 1, 3)]
    [InlineData("Kids.Id > \"AAAAAAAA-0000-0000-0000-000000000001\"", 2)]
    [InlineData("Kids.Kids.Id == \"BBBBBBBB-0000-0000-0000-000000000002\"", 1)]
    [InlineData("Kids.Key == \"BBBBBBBB-0000-0000-0000-000000000002\"", 1)]
    [InlineData("Refs == \"BBBBBBBB-0000-0000-0000-000000000002\"", 2)]
    [InlineData("Keys ^^ [\"AAAAAAAA-0000-0000-0000-000000000001\"]", 1)]
    [InlineData("Kids.Id == Ref", 1, 2)]
    public void a_guid_in_a_collection_compares_as_a_guid(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("Kids.Id @= \"bbbb\"", 2)]
    [InlineData("Kids.Id @=* \"BBBB\"", 2)]
    [InlineData("Kids.Id !@= \"bbbb\"", 1, 3)]
    [InlineData("Kids.Kids.Id _= \"bbbb\"", 1)]
    [InlineData("Kids.Key _-= \"0002\"", 1)]
    [InlineData("Kids.Key !_-= \"0002\"", 2, 3)]
    [InlineData("Refs _= \"bbbb\"", 2)]
    [InlineData("Keys _= \"aaaa\"", 1)]
    [InlineData("Keys %_= \"aaaa\"", 3)]
    [InlineData("Kids.Id @= Ref", 1, 2)]
    [InlineData("Kids.Key @= Ref")]
    [InlineData("Key @= Ref", 1)]
    [InlineData("Key !@= Ref", 2, 3)]
    [InlineData("Key !@= \"Ref\"", 1, 2, 3)]
    public void a_text_operator_reads_the_text_of_a_guid_at_any_depth(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("Key == null", 2, 3)]
    [InlineData("Key != null", 1)]
    [InlineData("Key > null")]
    [InlineData("Key <= null")]
    [InlineData("Kids.Key == null", 2)]
    [InlineData("Kids.Key != null", 1)]
    [InlineData("Kids.Key %== null", 2, 3)]
    [InlineData("Keys ^$ null", 1)]
    public void null_is_a_value_of_a_nullable_guid(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("Ref == Key", 1)]
    [InlineData("Key == ref", 1)]
    [InlineData("Ref != Key", 2, 3)]
    [InlineData("Ref == Ref", 1, 2, 3)]
    [InlineData("Ref >= Key", 1)]
    [InlineData("Key @= Ref", 1)]
    [InlineData("Key !@= Ref", 2, 3)]
    [InlineData("Ref ^^ Refs", 1, 2)]
    [InlineData("Ref == First.Id", 1, 2)]
    [InlineData("Ref == aaaaaaaa-0000-0000-0000-000000000001", 1)]
    public void a_word_beside_a_guid_is_a_property(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Fact]
    public void an_unknown_name_beside_a_guid_throws()
    {
        var word = () => Matches("Ref == Nope");
        var path = () => Matches("Ref == Nope.Id");

        word.Should().Throw<ParsingException>().WithMessage("*'Nope'*Guid*'Ref'*");
        path.Should().Throw<UnknownFilterPropertyException>().WithMessage("*'Nope'*");
    }

    [Theory]
    [InlineData("Ref == null")]
    [InlineData("Kids.Id == null")]
    [InlineData("Kids.Kids.Id == null")]
    [InlineData("Kids.Id == \"aaaa\"")]
    public void a_value_that_is_no_guid_throws(string filter)
    {
        var apply = () => Matches(filter);

        apply.Should().Throw<ParsingException>();
    }

    private static int[] Matches(string filter)
    {
        var ids = Rows.ApplyQueryKitFilter(filter).Select(x => x.Id).ToArray();
        Rows.AsQueryable().ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(ids);
        return ids;
    }

    public class Row
    {
        public int Id { get; set; }
        public Guid Ref { get; set; }
        public Guid? Key { get; set; }
        public List<Guid> Refs { get; set; } = [];
        public Guid?[] Keys { get; set; } = [];
        public Kid First => Kids.FirstOrDefault() ?? new() { Id = new("cccccccc-0000-0000-0000-000000000003") };
        public List<Kid> Kids { get; set; } = [];
    }

    public class Kid
    {
        public Guid Id { get; set; }
        public Guid? Key { get; set; }
        public List<Kid> Kids { get; set; } = [];
    }
}
