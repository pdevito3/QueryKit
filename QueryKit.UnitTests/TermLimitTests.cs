namespace QueryKit.UnitTests;

using Configuration;
using Exceptions;
using FluentAssertions;

public class TermLimitTests
{
    private static readonly Dictionary<string, Func<int, string>> FilterWithTerms = new()
    {
        ["clauses with and"] = n => Join(" && ", "Age == 1", n),
        ["clauses with or"] = n => Join(" || ", "Age == 1", n),
        ["clauses in groups"] = n => $"({Join(" && ", "Age == 1", n / 2)}) || ({Join(" && ", "(Age > 1)", n - n / 2)})",
        ["clauses with words"] = n => Join(" && ", "IsActive == true", n),
        ["a path on the left"] = n => $"{Repeat("Self.", n - 1)}Age == 1",
        ["a path on the right"] = n => $"Age == {Repeat("Self.", n - 2)}Age",
        ["a path in arithmetic"] = n => $"({Repeat("Self.", n - 2)}Age + 1) > 1",
        ["a path in a list"] = n => $"(Age, {Repeat("Self.", n - 2)}Age) == 1",
        ["a list of properties"] = n => $"({Join(", ", "Age", n)}) == 1",
        ["one property in parentheses in each clause"] = n => Join(" && ", "(Age) == 1", n),
        ["a sum of numbers"] = n => $"(Age + {Join(" + ", "2.5", n - 1)}) > 1.5",
        ["a sum of properties"] = n => $"({Join(" - ", "Age", n)}) > 1",
        ["arithmetic on the right"] = n => $"(Age + 1) > ({Join(" * ", "Age", n - 2)})",
        ["short paths"] = n => Join(" || ", "Self.Age == 1", n / 2 - 1) + $" || {Repeat("Self.", n - 2 * (n / 2) + 1)}Age == 1"
    };

    public static TheoryData<string> Names => [.. FilterWithTerms.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void the_default_limit_is_100_terms(string name)
    {
        FilterParser.ParseFilter<Row>(FilterWithTerms[name](100)).Should().NotBeNull();

        var act = () => FilterParser.ParseFilter<Row>(FilterWithTerms[name](101));
        act.Should().Throw<QueryKitTermCountExceededException>();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void a_custom_limit_applies(string name)
    {
        FilterParser.ParseFilter<Row>(FilterWithTerms[name](12), Limit(12)).Should().NotBeNull();

        var act = () => FilterParser.ParseFilter<Row>(FilterWithTerms[name](13), Limit(12));
        act.Should().Throw<QueryKitTermCountExceededException>();
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void the_largest_int_turns_the_limit_off(string name)
        => FilterParser.ParseFilter<Row>(FilterWithTerms[name](200), Limit(int.MaxValue)).Should().NotBeNull();

    [Fact]
    public void the_message_names_the_count_the_limit_the_setting_and_the_short_form()
    {
        var act = () => FilterParser.ParseFilter<Row>(Join(" || ", "Self.Age == 1", 60));

        act.Should().Throw<QueryKitTermCountExceededException>()
            .WithMessage("The filter has 120 terms*maximum allowed count of 100*'^^' with a list*MaxTerms*");
    }

    [Fact]
    public void the_values_of_a_list_do_not_count()
    {
        var numbers = string.Join(", ", Enumerable.Range(0, 900));
        var texts = string.Join(", ", Enumerable.Range(0, 300).Select(i => $"\"a.b {i}\""));
        var rows = new List<Row> { new() { Age = 899, Name = "a.b 7" }, new() { Age = 900, Name = "a.b 7" } };

        rows.ApplyQueryKitFilter($"Age ^^ [{numbers}]").Should().Equal(rows[0]);
        rows.ApplyQueryKitFilter($"Name ^^ [{texts}]", Limit(1)).Should().Equal(rows);
    }

    [Theory]
    [InlineData("Name == \"a.b.c.d\"")]
    [InlineData("Age > -5")]
    [InlineData("IsActive == true")]
    [InlineData("((((Age == 1))))")]
    [InlineData("long == 1")]
    public void one_name_and_its_value_are_one_term(string filter)
    {
        var config = new QueryKitConfiguration(settings =>
        {
            settings.MaxTerms = 1;
            settings.Property<Row>(x => x.Self.Self.Age).HasQueryName("long");
        });

        FilterParser.ParseFilter<Row>(filter, config).Should().NotBeNull();
    }

    [Theory]
    [InlineData("no configuration")]
    [InlineData("a configuration with no limits")]
    [InlineData("limits with no term limit")]
    public void each_kind_of_configuration_has_the_default_limit(string configuration)
    {
        IQueryKitConfiguration? config = configuration switch
        {
            "no configuration" => null,
            "a configuration with no limits" => new FilterBehaviorInterfaceTests.InterfaceOnlyConfiguration(),
            _ => new OldLimits()
        };
        var rows = new List<Row> { new() };

        rows.ApplyQueryKitFilter(Join(" && ", "Age == 0", 100), config).Should().Equal(rows);
        var act = () => rows.ApplyQueryKitFilter(Join(" && ", "Age == 0", 101), config);
        act.Should().Throw<QueryKitTermCountExceededException>();
    }

    [Fact]
    public void a_wrong_text_with_too_many_terms_is_a_parsing_error()
    {
        var act = () => FilterParser.ParseFilter<Row>(Join(" && ", "Age == 1", 200) + " &&");

        act.Should().Throw<ParsingException>().Which.Line.Should().Be(1);
    }

    private static QueryKitConfiguration Limit(int terms) => new(settings => settings.MaxTerms = terms);

    private static string Join(string separator, string item, int count) => string.Join(separator, Enumerable.Repeat(item, count));

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private sealed class OldLimits : FilterBehaviorInterfaceTests.InterfaceOnlyConfiguration, IQueryKitParseLimits
    {
        public int MaxNestingDepth => 100;
        public int MaxInputLength => 5000;
    }

    internal class Row
    {
        public int Age { get; set; }
        public string Name { get; set; } = "";
        public bool IsActive { get; set; }
        public Row Self => this;
    }
}
