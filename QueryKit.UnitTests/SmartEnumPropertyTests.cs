namespace QueryKit.UnitTests;

using FluentAssertions;
using WebApiTestProject.Entities.Recipes;

/// <summary>QueryKit has no reference to Ardalis.SmartEnum, and an app can still filter and sort by its own SmartEnum types.</summary>
public class SmartEnumPropertyTests
{
    [Theory]
    [InlineData("""Visibility.Name == "Friends Only" """, "Friends Only")]
    [InlineData("""Visibility.Name @=* "PRIV" """, "Private")]
    [InlineData("Visibility.Value > 0", "Friends Only, Private")]
    [InlineData("Visibility.Value ^^ [0, 2]", "Public, Private")]
    public void can_filter_by_a_smart_enum(string filter, string expected)
    {
        Names(Rows().ApplyQueryKitFilter(filter)).Should().Be(expected);
        Names(Rows().AsQueryable().ApplyQueryKitFilter(filter)).Should().Be(expected);
    }

    [Theory]
    [InlineData("Visibility.Name", "Friends Only, Private, Public")]
    [InlineData("Visibility.Value desc", "Private, Friends Only, Public")]
    public void can_sort_by_a_smart_enum(string sort, string expected)
    {
        Names(Rows().ApplyQueryKitSort(sort)).Should().Be(expected);
        Names(Rows().AsQueryable().ApplyQueryKitSort(sort)).Should().Be(expected);
    }

    private static List<SmartEnumRow> Rows() => [new(VisibilityEnum.Public), new(VisibilityEnum.FriendsOnly), new(VisibilityEnum.Private)];

    private static string Names(IEnumerable<SmartEnumRow> rows) => string.Join(", ", rows.Select(row => row.Visibility.Name));

    internal sealed record SmartEnumRow(VisibilityEnum Visibility);
}
