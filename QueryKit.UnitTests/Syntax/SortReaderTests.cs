namespace QueryKit.UnitTests.Syntax;

using Exceptions;
using FluentAssertions;

public class SortReaderTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData(" \t", "")]
    [InlineData("Title", "Title asc")]
    [InlineData(" Title  DESC , Age asc", "Title desc, Age asc")]
    [InlineData("-Author.Name", "Author.Name desc")]
    [InlineData("-Title asc", "Title desc")]
    [InlineData("-Title DESC", "Title desc")]
    [InlineData("-", " desc")]
    [InlineData("Title desc nulls last", "Title desc")]
    [InlineData("Title,,Age,", "Title asc,  asc, Age asc,  asc")]
    [InlineData("years-old desc", "years-old desc")]
    public void a_sort_is_a_list_of_names_with_a_direction(string sort, string expected)
    {
        Read.Sort(sort).Should().Be(expected);
    }

    [Theory]
    [InlineData("Title Down")]
    [InlineData("Title - desc")]
    [InlineData("-Title nonsense")]
    [InlineData("- Title")]
    [InlineData("Title de\u017fc")]
    public void a_wrong_direction_throws_the_exception_of_a_sort(string sort)
    {
        var read = () => Read.Sort(sort);
        var parse = () => SortParser.ParseSort<object>(sort);

        var expected = parse.Should().Throw<QueryKitParsingException>().Which;
        var error = read.Should().Throw<QueryKitParsingException>().Which;
        error.Message.Should().Be(expected.Message);
        error.Reason.Should().Be(expected.Reason);
        error.Operator.Should().Be(expected.Operator);
    }
}
