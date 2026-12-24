namespace QueryKit.UnitTests.Syntax;

using Configuration;
using Exceptions;
using FluentAssertions;

/// <summary>
/// The position is the first character that no reading of the text can continue with. The end of the text is length + 1.
/// </summary>
public class FilterReaderErrorTests
{
    [Theory]
    [InlineData("", "1:1")]
    [InlineData("  ", "1:3")]
    [InlineData("== 1", "1:1")]
    [InlineData("1 == 1", "1:1")]
    [InlineData("Author..Name == 1", "1:8")]
    [InlineData("Title == \"a\" && Count", "1:22")]
    [InlineData("Age = 1", "1:6")]
    [InlineData("Age ! 1", "1:6")]
    [InlineData("Age !_1", "1:7")]
    [InlineData("Age is 1", "1:5")]
    [InlineData("Age % == 1", "1:6")]
    public void a_name_or_a_comparison_operator_is_wrong(string filter, string position) => Position(filter).Should().Be(position);

    [Theory]
    [InlineData("a ==", "1:5")]
    [InlineData("a == ?", "1:6")]
    [InlineData("a == @", "1:7")]
    [InlineData("a == \"b", "1:8")]
    [InlineData("a == \"\"\"b\"\"", "1:12")]
    [InlineData("a == \"b\"c\"", "1:9")]
    [InlineData("a == 5.", "1:8")]
    [InlineData("a == -x", "1:7")]
    [InlineData("a == 5x", "1:7")]
    [InlineData("a == 2024-1-01", "1:12")]
    [InlineData("a == 2024-01-01T10", "1:19")]
    [InlineData("a == 2024-01-01T10:20:30+5", "1:27")]
    [InlineData("a == 2024-01-01T10:20:30.12345678", "1:33")]
    [InlineData("a == 10:20", "1:11")]
    [InlineData("a == 3f2504e0-4f89-11d3-9a0g-000000000000", "1:28")]
    [InlineData("a == nullable", "1:10")]
    [InlineData("a == new", "1:7")]
    [InlineData("a == Author.", "1:13")]
    [InlineData("a == Author.1", "1:13")]
    public void a_value_is_wrong(string filter, string position) => Position(filter).Should().Be(position);

    [Theory]
    [InlineData("a == [", "1:7")]
    [InlineData("a == []", "1:7")]
    [InlineData("a == [ 1]", "1:7")]
    [InlineData("a == [1 ]", "1:9")]
    [InlineData("a == [1", "1:8")]
    [InlineData("a == [1,]", "1:9")]
    [InlineData("a == [1 2]", "1:9")]
    [InlineData("a == [b.c]", "1:8")]
    [InlineData("a == [[1]]", "1:7")]
    [InlineData("a == [1]]", "1:9")]
    public void a_list_is_wrong(string filter, string position) => Position(filter).Should().Be(position);

    [Theory]
    [InlineData("a == 1 &&", "1:10")]
    [InlineData("a == 1 & b == 2", "1:9")]
    [InlineData("a == 1 | b == 2", "1:9")]
    [InlineData("a == 1 b == 2", "1:8")]
    [InlineData("a == 1 and b == 2", "1:8")]
    [InlineData("a == 1 && || b == 2", "1:11")]
    public void a_logical_operator_is_wrong(string filter, string position) => Position(filter).Should().Be(position);

    [Theory]
    [InlineData("(a == 1", "1:8")]
    [InlineData("a == 1)", "1:7")]
    [InlineData("()", "1:2")]
    [InlineData("((a == 1) && b", "1:15")]
    [InlineData("(a, ) == 1", "1:5")]
    [InlineData("(a b) == 1", "1:4")]
    [InlineData("(a, b)", "1:7")]
    [InlineData("(a, b) == Author.Name", "1:17")]
    [InlineData("(a, b) == (c)", "1:11")]
    [InlineData(" (a, b) == 1", "1:4")]
    [InlineData("(5) == 1", "1:3")]
    [InlineData("(a + ) > 1", "1:6")]
    [InlineData("(a + b", "1:7")]
    [InlineData("(a + b) && c == 1", "1:9")]
    [InlineData("(a + b) > (c + )", "1:16")]
    [InlineData("(a + b) > ", "1:11")]
    [InlineData("(a + \"b\") > 1", "1:6")]
    public void a_parenthesis_is_wrong(string filter, string position) => Position(filter).Should().Be(position);

    [Theory]
    [InlineData("words", "a eqx 1", "1:5")]
    [InlineData("words", "a eq", "1:5")]
    [InlineData("words", "a not 1", "1:7")]
    [InlineData("words", "a eq 1 andb eq 2", "1:11")]
    [InlineData("names", "first nope == 1", "1:8")]
    public void a_name_of_the_configuration_is_wrong(string config, string filter, string position)
        => Read.ErrorIn(filter, GrammarConfigs.All[config]).Should().Be(position);

    [Theory]
    [InlineData("a == 1\n&& b = 2", "2:7")]
    [InlineData("a == 1 &&\r\n\r\n b", "3:3")]
    [InlineData("a == \"x\ny", "2:2")]
    [InlineData("a == 1 &&\n", "2:1")]
    public void a_line_feed_starts_a_line(string filter, string position) => Position(filter).Should().Be(position);

    [Fact]
    public void the_exception_has_the_message_of_v1_and_no_inner_exception()
    {
        var read = () => Read.Filter("Age = 1");
        var parse = () => FilterParser.ParseFilter<object>("= 1");

        var error = read.Should().Throw<ParsingException>().Which;
        error.Message.Should().Be(parse.Should().Throw<ParsingException>().Which.Message.Replace("Column 1.", "Column 6."));
        error.InnerException.Should().BeNull();
        error.Value.Should().BeNull();
        error.PropertyName.Should().BeNull();
        error.TargetType.Should().BeNull();
    }

    [Theory]
    [InlineData("a == new", "a == New")]
    [InlineData(" (a, b) == 1", "(a, b) == 1")]
    [InlineData("a == [1 ]", "a == [1]")]
    [InlineData("a == [ 1]", "a == [1]")]
    public void a_text_that_v1_refuses_without_need_stays_an_error(string refused, string accepted)
    {
        var config = V1Grammar.ConfigFor(null);

        V1Grammar.Ask(refused, config).Should().Be(V1Grammar.Answer.Rejects);
        V1Grammar.Ask(accepted, config).Should().Be(V1Grammar.Answer.Accepts);
        Read.ErrorIn(refused).Should().NotBeNull();
        Read.ErrorIn(accepted).Should().BeNull();
    }

    private static string? Position(string filter) => Read.ErrorIn(filter);
}
