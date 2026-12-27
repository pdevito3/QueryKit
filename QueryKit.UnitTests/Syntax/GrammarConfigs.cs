namespace QueryKit.UnitTests.Syntax;

using Configuration;
using WebApiTestProject.Entities;

/// <summary>The configurations that can change how a text reads.</summary>
internal static class GrammarConfigs
{
    public static readonly Dictionary<string, IQueryKitConfiguration?> All = new()
    {
        ["none"] = null,
        ["words"] = new QueryKitConfiguration(c =>
        {
            c.AndOperator = "and";
            c.OrOperator = "or";
            c.EqualsOperator = "eq";
            c.NotEqualsOperator = "not eq";
            c.GreaterThanOperator = "gt";
            c.GreaterThanOrEqualOperator = "gte";
            c.InOperator = "in";
            c.NotInOperator = "not in";
            c.HasOperator = "has";
            c.ContainsOperator = "contains";
            c.CaseInsensitiveAppendix = "/i";
        }),
        ["dashes"] = new QueryKitConfiguration(c =>
        {
            c.AndOperator = "-and";
            c.OrOperator = "-or";
            c.EqualsOperator = "-eq";
            c.GreaterThanOperator = "-gt";
            c.ContainsOperator = "@@$";
            c.StartsWithOperator = "@@$$";
            c.InOperator = "%in";
        }),
        ["names"] = new QueryKitConfiguration(c =>
        {
            c.Property<TestingPerson>(x => x.Title!).HasQueryName("last, first");
            c.Property<TestingPerson>(x => x.Rating!).HasQueryName("price (usd)");
            c.Property<TestingPerson>(x => x.Age!).HasQueryName("years-old");
            c.Property<TestingPerson>(x => x.FirstName!).HasQueryName("first");
            c.DerivedProperty<TestingPerson>(x => x.FirstName + x.Title).HasQueryName("first name");
            c.CustomOperation<TestingPerson>((_, _, _) => true).HasQueryName("(raw)");
        }),
        ["symbols"] = new QueryKitConfiguration(c =>
        {
            // Each text here also starts arithmetic, a group, or a value
            c.AndOperator = "+";
            c.OrOperator = "*";
            c.EqualsOperator = "-";
            c.NotEqualsOperator = "- 1";
            c.ContainsOperator = "%";
            c.CaseInsensitiveAppendix = "";
            c.Property<TestingPerson>(x => x.Title!).HasQueryName("(a");
            c.Property<TestingPerson>(x => x.Rating!).HasQueryName("a + 1");
            c.Property<TestingPerson>(x => x.Age!).HasQueryName("Title == 1");
            c.Property<TestingPerson>(x => x.FirstName!).HasQueryName("1");
        }),
        ["limits"] = new QueryKitConfiguration(c =>
        {
            c.MaxNestingDepth = 2;
            c.MaxInputLength = 60;
        })
    };
}
