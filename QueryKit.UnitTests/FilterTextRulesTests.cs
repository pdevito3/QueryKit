namespace QueryKit.UnitTests;

using Exceptions;
using FluentAssertions;

public class FilterTextRulesTests
{
    private static readonly Row[] Rows =
    [
        new() { Id = 1, Title = "a", nickname = "a", Name = "b", nullable = "x", Age = 3, Rating = 4, State = State.next },
        new() { Id = 2, Title = "q", nickname = null, Name = "a", nullable = "q", Age = 1, Rating = 1, State = State.Old },
        new() { Id = 3, Title = null, nickname = "z", Name = "z", nullable = "x", Age = 5, Rating = 2, State = State.Old },
    ];

    [Theory]
    [InlineData("Title == nickname", 1)]
    [InlineData("Title == nullable", 2)]
    [InlineData("nickname == nested.name", 3)]
    [InlineData("State == next", 1)]
    [InlineData("State ^^ [next]", 1)]
    [InlineData("Title == null", 3)]
    [InlineData("Title==null&&Age > 0", 3)]
    [InlineData("(Rating - 1) == nights", 1, 2)]
    public void only_the_word_null_is_null(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("Title == nothing")]
    [InlineData("Title == nullx")]
    [InlineData("Title ^^ [nullable]")]
    public void a_word_that_is_no_property_and_no_value_still_throws(string filter)
    {
        var apply = () => Matches(filter);

        apply.Should().Throw<ParsingException>();
    }

    [Theory]
    [InlineData("Id ^^ [1, 2 ]", 1, 2)]
    [InlineData("Id ^^ [ 1 ]", 1)]
    [InlineData("Id !^^ [\t1 , 2\n]", 3)]
    [InlineData("Title ^^ [ \"a\", \"q\" ]", 1, 2)]
    [InlineData("Title ^^ [ \" a \" ]")]
    public void whitespace_around_the_items_of_a_list_does_not_count(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("(Title, Name) == \"a\"")]
    [InlineData(" (Title, Name) == \"a\"")]
    [InlineData("\t( Title , Name ) == \"a\" ")]
    [InlineData("( (Title, Name) == \"a\")")]
    [InlineData("( ( (Title, Name) == \"a\" ) )")]
    [InlineData("( (Title, Name) == \"a\" && Age > 0)")]
    public void whitespace_before_a_property_list_does_not_count(string filter) => Matches(filter).Should().Equal(1, 2);

    [Theory]
    [InlineData("(Age + Rating) > 5", 1, 3)]
    [InlineData("((Age + Rating)) > 5", 1, 3)]
    [InlineData("( ((Age + Rating)) ) > 5", 1, 3)]
    [InlineData("((Age + Rating)) > ((Id + 4))", 1)]
    [InlineData("(((Age + Rating)) > 5)", 1, 3)]
    [InlineData("((Age + Rating)) > 5 && Id > 1", 3)]
    public void more_than_one_pair_of_parentheses_around_arithmetic_changes_nothing(string filter, params int[] expected)
        => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("((Age)) > 2")]
    [InlineData("(5) > Age")]
    [InlineData("((5)) > 2")]
    public void parentheses_with_no_arithmetic_in_them_are_not_arithmetic(string filter)
    {
        var apply = () => Matches(filter);

        apply.Should().Throw<ParsingException>();
    }

    [Theory]
    [InlineData("(Age + 1) > Rating", 2, 3)]
    [InlineData("(Age + 1) > \"4\"", 3)]
    public void arithmetic_compares_with_a_property_or_a_number(string filter, params int[] expected) => Matches(filter).Should().Equal(expected);

    [Theory]
    [InlineData("(Age + 1) > \"Rating\"")]
    [InlineData("(Age + 1) > \"\"\"Rating\"\"\"")]
    public void a_quoted_property_name_is_a_text_and_arithmetic_has_no_texts(string filter)
    {
        var apply = () => Matches(filter);

        apply.Should().Throw<ParsingException>().WithInnerException<InvalidOperationException>().WithMessage("'Rating' is not a property or a number.");
    }

    [Theory]
    [InlineData("Title ^^ @[\"a\", \"q\"]")]
    [InlineData("(Title, Name) ^^ @[\"a\"]")]
    [InlineData("Title == @nested.name")]
    [InlineData("(Age + 1) > @nested.name")]
    public void an_at_sign_belongs_to_one_value(string filter)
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
        public string? Title { get; set; }
        public string? nickname { get; set; }
        public string? Name { get; set; }
        public string? nullable { get; set; }
        public int Age { get; set; }
        public int Rating { get; set; }
        public int nights => Age == 1 ? 0 : 3;
        public State State { get; set; }
        public Nested nested => new() { name = Name };
    }

    public class Nested
    {
        public string? name { get; set; }
    }

    public enum State
    {
        Old,
        next
    }
}
