namespace QueryKit.IntegrationTests.Tests;

using System.Runtime.ExceptionServices;
using Configuration;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

public class NestingDepthTests() : TestBase
{
    private const int DefaultDepth = 100;

    // EF Core reads the tree with recursion. If it needs more stack than this thread has, the test process ends.
    // 256 KB is not always enough. See section 4.5 of docs/v2/design.md.
    [Theory]
    [InlineData("(Rating > 0 && ", "(Rating < 0 || ", "Rating == 7", ")", ")", "")]
    [InlineData("(Title @=* \"a\" && ", "(Title !@=* \"b\" || ", "Rating == 7", ")", ")", "")]
    [InlineData("(Ingredients.Name @=* \"a\" && ", "(Ingredients.Name == \"b\" || ", "Rating == 7", ")", ")", "")]
    [InlineData("(", "(", "Rating == 7", " && Rating > 0)", " || Rating < 0)", "")]
    [InlineData("(", "(", "Rating", " + 1)", " + 1)", " > 7")]
    public void ef_core_translates_the_deepest_default_filter_on_a_small_stack(
        string evenOpen, string oddOpen, string inner, string evenClose, string oddClose, string end)
    {
        var filter = Levels(evenOpen, oddOpen) + inner + Levels(evenClose, oddClose) + end;
        var config = new QueryKitConfiguration(settings => settings.MaxTerms = int.MaxValue);

        var sql = OnSmallStack(() =>
            new TestingServiceScope().DbContext().Recipes.ApplyQueryKitFilter(filter, config).ToQueryString());

        sql.Should().Contain("WHERE").And.Contain("7");
    }

    private static string Levels(string even, string odd)
        => string.Concat(Enumerable.Range(0, DefaultDepth).Select(level => level % 2 == 0 ? even : odd));

    private static string OnSmallStack(Func<string> run)
    {
        var result = "";
        ExceptionDispatchInfo? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = run();
            }
            catch (Exception e)
            {
                thrown = ExceptionDispatchInfo.Capture(e);
            }
        }, maxStackSize: 512 * 1024);
        thread.Start();
        thread.Join();

        thrown?.Throw();
        return result;
    }
}
