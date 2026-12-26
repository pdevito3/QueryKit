namespace QueryKit.UnitTests;

using System.Linq.Expressions;
using System.Reflection;
using Configuration;
using Exceptions;
using FluentAssertions;
using WebApiTestProject.Entities;

/// <summary>A configuration class that implements only IQueryKitConfiguration gets the same defaults as no configuration.</summary>
public class PlainConfigurationTests
{
    private static readonly IQueryKitConfiguration Plain = PlainConfiguration.Of(new QueryKitConfiguration(settings =>
    {
        settings.AllowUnknownProperties = true;
        settings.ParameterizeFilterValues = false;
        settings.IgnoredClauseBehavior = IgnoredClauseBehavior.Throw;
        settings.DateTimeKindForValuesWithoutOffset = DateTimeKind.Local;
        settings.MaxInputLength = 1;
    }));

    [Fact]
    public void a_value_is_a_parameter()
        => Right("""Title == "lamb" """).Should().BeAssignableTo<MemberExpression>();

    [Fact]
    public void an_ignored_clause_is_removed()
        => FilterParser.ParseFilter<TestingPerson>("""Nope == "x" || Age > 100""", Plain).ToDisplayString().Should().Be("x => (x.Age > 100)");

    [Fact]
    public void a_date_with_no_offset_is_utc()
        => Expression.Lambda<Func<DateTime>>(Right("SpecificDateTime == 2024-01-15T08:00:00")).Compile()().Kind.Should().Be(DateTimeKind.Utc);

    [Fact]
    public void the_length_limit_is_5000()
    {
        var act = () => FilterParser.ParseFilter<TestingPerson>($"Title == \"{new string('a', 5000)}\"", Plain);

        act.Should().Throw<QueryKitInputLengthExceededException>();
    }

    private static Expression Right(string filter) => ((BinaryExpression)FilterParser.ParseFilter<TestingPerson>(filter, Plain).Body).Right;
}

/// <summary>Hides each interface of a configuration but IQueryKitConfiguration.</summary>
public class PlainConfiguration : DispatchProxy
{
    private IQueryKitConfiguration _inner = null!;

    public static IQueryKitConfiguration Of(IQueryKitConfiguration inner)
    {
        var plain = Create<IQueryKitConfiguration, PlainConfiguration>();
        ((PlainConfiguration)(object)plain)._inner = inner;
        return plain;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Invoke(_inner, args);
}
