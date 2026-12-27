namespace QueryKit.UnitTests;

using Configuration;
using Exceptions;
using FluentAssertions;
using WebApiTestProject.Entities;

// A query name can have a space or a hyphen. A filter with such a name that fails throws the exception of its fault.
public class QueryNameOverUnknownTests
{
    private static readonly QueryKitConfiguration Config = new(config =>
    {
        config.DerivedProperty<TestingPerson>(x => (x.Age * 2)!).HasQueryName("double age");
        config.DerivedProperty<TestingPerson>(x => x.FirstName + " " + x.LastName).HasQueryName("full-name");
        config.CustomOperation<TestingPerson>((x, op, value) => x.Age > 17).HasQueryName("is adult");
    });

    [Theory]
    [InlineData("double age > 6")]
    [InlineData("DOUBLE AGE > 6")]
    public void derived_property_with_a_space_in_its_name_filters(string input)
    {
        var filterExpression = FilterParser.ParseFilter<TestingPerson>(input, Config);

        filterExpression.ToDisplayString().Should().Be("x => ((x.Age * Convert(2, Nullable`1)) > 6)");
    }

    [Theory]
    [InlineData("""full-name == "Ann Lee" && Title ==""", 35)]
    [InlineData("is adult", 9)]
    [InlineData("is adult ==", 12)]
    [InlineData("""is adult == true && Title ==""", 29)]
    [InlineData("""((is adult == true)) || (Title == "a" && is adult ==)""", 53)]
    public void grammar_error_after_a_query_name_has_its_position(string input, int column)
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>(input, Config);

        act.Should().ThrowExactly<ParsingException>().Which.Column.Should().Be(column);
    }

    [Fact]
    public void unknown_property_after_a_query_name_throws_its_own_exception()
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>("""is adult == true && Nope == "x" """, Config);

        act.Should().ThrowExactly<UnknownFilterPropertyException>().WithMessage("*'Nope'*");
    }

    [Fact]
    public void value_error_after_a_query_name_throws_its_own_exception()
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>("""is adult == true && Age > "x" """, Config);

        act.Should().ThrowExactly<ParsingException>().Which.PropertyName.Should().Be("Age");
    }

    [Fact]
    public void failure_before_the_query_name_throws_parsing_exception()
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>("""Title == && is adult == true""", Config);

        act.Should().ThrowExactly<ParsingException>();
    }

    [Fact]
    public void failure_before_the_query_name_throws_its_own_parsing_exception()
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>("""Age > "x" && is adult == true""", Config);

        act.Should().ThrowExactly<ParsingException>().WithInnerExceptionExactly<FormatException>();
    }

    [Fact]
    public void failure_before_the_query_name_throws_its_own_unknown_property()
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>("""Nope == "x" && is adult == true""", Config);

        act.Should().ThrowExactly<UnknownFilterPropertyException>().WithMessage("*'Nope'*");
    }

    [Fact]
    public void filter_with_a_query_name_still_succeeds()
    {
        var filterExpression = FilterParser.ParseFilter<TestingPerson>("""is adult == true && Title == "x" """, Config);

        filterExpression.ToDisplayString().Should().Be("""x => (Invoke((entity, op, value) => (Convert(entity, TestingPerson).Age > Convert(17, Nullable`1)), Convert(x, Object), ==, True) AndAlso (x.Title == "x"))""");
    }
}
