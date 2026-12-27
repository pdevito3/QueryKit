namespace QueryKit.UnitTests.Syntax;

using Configuration;
using Exceptions;
using FluentAssertions;
using QueryKit.Syntax;

[Collection("pooled arrays")]
public class FilterReaderLimitTests
{
    private const int Length = 200_000;

    private static readonly QueryKitConfiguration NoLimits = new(settings => (settings.MaxNestingDepth, settings.MaxInputLength, settings.MaxTerms) = (int.MaxValue, int.MaxValue, int.MaxValue));

    [Theory]
    [InlineData("none", "Title == \"lamb\" && (Age > 25 || Rating <= 4.5) && (FirstName, Author.Name) @=* \"x\" && ((Age + 1) * 2) > 5")]
    [InlineData("none", "Id ^^ [3f2504e0-4f89-11d3-9a0c-0305e82c3301, null] || Date >= 2024-01-01T10:20:30Z")]
    [InlineData("words", "Title eq \"lamb\" and Age gte 25 or Name contains/i \"x\"")]
    [InlineData("names", "first name == \"a\" && (last, first) == \"b\" && years-old > 3 && price (usd) < 5")]
    public void a_filter_reads_with_no_allocation(string config, string filter)
    {
        var configuration = GrammarConfigs.All[config];
        ReadOnce(filter, configuration);

        // A garbage collection that another test causes counts the unused rest of this thread's allocation buffer, up to 8 KB.
        // A read that allocates does so in every batch.
        Enumerable.Range(0, 10).Min(_ => BytesOfBatch(filter, configuration)).Should().Be(0);
    }

    [Fact]
    public void a_long_flat_chain_is_one_node_with_many_operands()
    {
        const string clause = "a == 1 && ";
        var filter = string.Concat(Enumerable.Repeat(clause, Length / clause.Length)) + "a == 1";
        var nodes = new SyntaxBuffer();
        try
        {
            var root = FilterReader.Read(filter, NoLimits, ref nodes);

            var operands = 0;
            for (var i = nodes[root].First; i >= 0; i = nodes[i].Next)
            {
                operands++;
            }

            nodes[root].Kind.Should().Be(NodeKind.And);
            operands.Should().Be(Length / clause.Length + 1);
        }
        finally
        {
            nodes.Dispose();
        }
    }

    [Theory]
    [InlineData("(", "a == 1", ")")]
    [InlineData("( ", "a == 1", " )")]
    [InlineData("(", "a + 1", ") > 1")]
    [InlineData("(1 + ", "a", ")")]
    [InlineData("(a == 1 && ", "a == 1", ")")]
    [InlineData("(", "", "")]
    [InlineData("(a, ", "a", ")")]
    public void deep_nesting_is_a_parsing_error_and_does_not_end_the_process(string open, string inner, string close)
    {
        var filter = Nested(open, inner, close, Length);

        var read = () => Read.Filter(filter, NoLimits);

        read.Should().Throw<ParsingException>().Which.Line.Should().Be(1);
    }

    [Fact]
    public void nesting_that_fits_on_the_stack_reads()
    {
        Read.Filter(Nested("(", "a == 1", ")", 500), NoLimits).Should().Be("Compare ==(Name'a', Number'1')");
        Read.ErrorIn(Nested("(1 + ", "a", ")", 500) + " > 1", NoLimits).Should().BeNull();
    }

    private static string Nested(string open, string inner, string close, int depth)
        => string.Concat(Enumerable.Repeat(open, depth)) + inner + string.Concat(Enumerable.Repeat(close, depth));

    private static long BytesOfBatch(string filter, IQueryKitConfiguration? config)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            ReadOnce(filter, config);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static void ReadOnce(string filter, IQueryKitConfiguration? config)
    {
        var nodes = new SyntaxBuffer();
        FilterReader.Read(filter, config, ref nodes);
        nodes.Dispose();
    }
}
