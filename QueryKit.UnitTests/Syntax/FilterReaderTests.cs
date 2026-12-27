namespace QueryKit.UnitTests.Syntax;

using Configuration;
using Exceptions;
using FluentAssertions;
using Operators;
using QueryKit.Syntax;

public class FilterReaderTests
{
    [Theory]
    [InlineData("a == 1", "Compare ==(Name'a', Number'1')")]
    [InlineData("  Author.Name  !=*  \"x\"  ", "Compare !=*(Name'Author.Name', Text'x')")]
    [InlineData("a %^^* [1]", "Compare %^^*(Name'a', List(Number'1'))")]
    [InlineData("a == 1 && b == 2 && c == 3", "And(Compare ==(Name'a', Number'1'), Compare ==(Name'b', Number'2'), Compare ==(Name'c', Number'3'))")]
    [InlineData("a==1||b==2&&c==3", "Or(Compare ==(Name'a', Number'1'), And(Compare ==(Name'b', Number'2'), Compare ==(Name'c', Number'3')))")]
    [InlineData("(a==1||b==2)&&c==3", "And(Or(Compare ==(Name'a', Number'1'), Compare ==(Name'b', Number'2')), Compare ==(Name'c', Number'3'))")]
    [InlineData("((a == 1))", "Compare ==(Name'a', Number'1')")]
    public void clauses_and_groups(string filter, string tree)
    {
        Read.Filter(filter).Should().Be(tree);
    }

    [Theory]
    [InlineData("null", "Null'null'")]
    [InlineData("-12.5", "Number'-12.5'")]
    [InlineData(".5", "Number'.5'")]
    [InlineData("2024-01-02", "Date'2024-01-02'")]
    [InlineData("2024-01-02T03:04:05.1234567+01:30", "Date'2024-01-02T03:04:05.1234567+01:30'")]
    [InlineData("2024-01-02Z", "Date'2024-01-02Z'")]
    [InlineData("03:04:05.1", "Time'03:04:05.1'")]
    [InlineData("abcdefab-0000-0000-0000-000000000000", "Guid'abcdefab-0000-0000-0000-000000000000'")]
    [InlineData("Active", "Bare'Active'")]
    [InlineData("Author.Name", "Bare'Author.Name'")]
    [InlineData("new", "Bare'new'")]
    [InlineData("nullable", "Bare'nullable'")]
    [InlineData("null.x", "Bare'null.x'")]
    [InlineData("NULL", "Bare'NULL'")]
    [InlineData("@\"x\"", "@Text'x'")]
    [InlineData("@ 5", "@Number'5'")]
    [InlineData("\"(a) && b == 'c'\"", "Text'(a) && b == 'c''")]
    [InlineData("\"\"", "Text''")]
    [InlineData("\"\"\"a \"b\" c\"\"\"", "Text'a \"b\" c'")]
    [InlineData("\"\"\" \"a\" \"\"\"", "Text'\"a\"'")]
    [InlineData("\"\"\" a\"\"\"", "Text' a'")]
    [InlineData("\"\"\"  \"\"\"", "Text'  '")]
    [InlineData("\"\"\"\"a\"\"\"b\"\"\"\"", "Text'a\"\"\"b'")]
    [InlineData("[1 , \"a, b\",x,null]", "List(Number'1', Text'a, b', Bare'x', Null'null')")]
    [InlineData("[ 1\t]", "List(Number'1')")]
    [InlineData("[ nope , null ]", "List(Bare'nope', Null'null')")]
    public void values(string value, string node)
    {
        Read.Filter($"a == {value}").Should().Be($"Compare ==(Name'a', {node})");
    }

    [Theory]
    [InlineData("(a, b) == 1", "Compare ==(PropertyList(Name'a', Name'b'), Number'1')")]
    [InlineData("(Title) @=* \"C\"", "Compare @=*(PropertyList(Name'Title'), Text'C')")]
    [InlineData(" (a, b) == 1", "Compare ==(PropertyList(Name'a', Name'b'), Number'1')")]
    [InlineData("( (a) == 1 )", "Compare ==(PropertyList(Name'a'), Number'1')")]
    [InlineData("((a) == 1 || (b , c) == 2)", "Or(Compare ==(PropertyList(Name'a'), Number'1'), Compare ==(PropertyList(Name'b', Name'c'), Number'2'))")]
    [InlineData("(a + 1) > 2", "Compare >(Add(Name'a', Number'1'), Number'2')")]
    [InlineData("(a - b * -2 - c) > d", "Compare >(Subtract(Subtract(Name'a', Multiply(Name'b', Number'-2')), Name'c'), Bare'd')")]
    [InlineData("((a + b) * c) > (d)", "Compare >(Multiply(Add(Name'a', Name'b'), Name'c'), Name'd')")]
    [InlineData("((a + b) > 1)", "Compare >(Add(Name'a', Name'b'), Number'1')")]
    [InlineData("((a + b)) > 1", "Compare >(Add(Name'a', Name'b'), Number'1')")]
    [InlineData("(( ((a + b)) ) > ((c)))", "Compare >(Add(Name'a', Name'b'), Name'c')")]
    [InlineData("( ( (a + b) %== 1 ) )", "Compare %==(Add(Name'a', Name'b'), Number'1')")]
    [InlineData("((a + b) > 1 && (c) == 2)", "And(Compare >(Add(Name'a', Name'b'), Number'1'), Compare ==(PropertyList(Name'c'), Number'2'))")]
    public void a_parenthesis_is_a_list_arithmetic_or_a_group(string filter, string tree)
    {
        Read.Filter(filter).Should().Be(tree);
    }

    [Theory]
    [InlineData("(last, first == \"x\")", "Compare ==(Name'last, first', Text'x')")]
    [InlineData("(last, first) == \"x\"", "Compare ==(PropertyList(Name'last, first'), Text'x')")]
    [InlineData("price (usd) == \"a\"", "Compare ==(Name'price (usd)', Text'a')")]
    [InlineData("(PRICE (USD), a) == 1", "Compare ==(PropertyList(Name'PRICE (USD)', Name'a'), Number'1')")]
    [InlineData("first name == 1", "Compare ==(Name'first name', Number'1')")]
    [InlineData("first == years", "Compare ==(Name'first', Bare'years')")]
    [InlineData("years-old > 1", "Compare >(Name'years-old', Number'1')")]
    [InlineData("(raw) == Author.Name", "Compare ==(Name'(raw)', Bare'Author.Name')")]
    public void a_query_name_can_hold_any_character(string filter, string tree)
    {
        Read.Filter(filter, GrammarConfigs.All["names"]).Should().Be(tree);
    }

    [Theory]
    [InlineData("words", "a not eq 1 AND b eq/i 2 or c == 3", "Or(And(Compare !=(Name'a', Number'1'), Compare ==*(Name'b', Number'2')), Compare ==(Name'c', Number'3'))")]
    [InlineData("words", "a not in [1]", "Compare !^^(Name'a', List(Number'1'))")]
    [InlineData("dashes", "(a -gt 1) -and b @@$$ \"x\"", "And(Compare >(Name'a', Number'1'), Compare _=(Name'b', Text'x'))")]
    [InlineData("dashes", "((a - b) -gt 1)", "Compare >(Subtract(Name'a', Name'b'), Number'1')")]
    public void operator_aliases(string config, string filter, string tree)
    {
        Read.Filter(filter, GrammarConfigs.All[config]).Should().Be(tree);
    }

    [Fact]
    public void the_sounds_like_operators_have_aliases()
    {
        var config = new QueryKitConfiguration(c =>
        {
            c.SoundsLikeOperator = "like";
            c.DoesNotSoundLikeOperator = "unlike";
        });

        Read.Filter("a like \"x\" && b unlike* \"y\"", config).Should()
            .Be("And(Compare ~~(Name'a', Text'x'), Compare !~*(Name'b', Text'y'))");
    }

    [Fact]
    public void an_operator_node_holds_the_value_of_its_comparison_operator()
    {
        for (var value = 0; value < NameTable.DefaultOperators.Length; value++)
        {
            var text = NameTable.DefaultOperators[value];
            ComparisonOperator.GetByOperatorString(text).Value.Should().Be(value, text);
            Read.Filter($"a {text} 1").Should().Be($"Compare {text}(Name'a', Number'1')");
        }
    }

    [Fact]
    public void the_nesting_depth_counts_each_kind_of_parenthesis()
    {
        var config = GrammarConfigs.All["limits"];

        Read.ErrorIn("((a == 1))", config).Should().BeNull();
        Read.ErrorIn("((a + 1) > 2)", config).Should().BeNull();
        foreach (var filter in new[] { "(((a == 1)))", "(((a) == 1))", "(((a + 1) > 2))", "((a + (b)) * 1) > (((2)))" })
        {
            var read = () => Read.Filter(filter, config);
            read.Should().Throw<QueryKitNestingDepthExceededException>(filter)
                .WithMessage("The filter has a nesting depth of 3, which exceeds the maximum allowed depth of 2.");
        }
    }

    [Fact]
    public void the_input_length_is_checked_before_the_text_is_read()
    {
        var read = () => Read.Filter(new string('?', 61), GrammarConfigs.All["limits"]);

        read.Should().Throw<QueryKitInputLengthExceededException>()
            .WithMessage("The filter has a length of 61, which exceeds the maximum allowed length of 60.");
    }
}
