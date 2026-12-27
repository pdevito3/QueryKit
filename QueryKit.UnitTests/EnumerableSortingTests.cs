namespace QueryKit.UnitTests;

using Exceptions;
using FluentAssertions;
using QueryKit.WebApiTestProject.Entities;
using SharedTestingHelper.Fakes;

public class EnumerableSortingTests
{
    [Fact]
    public async Task can_sort_items_with_mixed_order_directions()
    {
        // Arrange
        var personOne = new FakeTestingPersonBuilder()
            .WithTitle("alpha")
            .WithAge(10)
            .WithBirthMonth(BirthMonthEnum.January)
            .Build();
        var personTwo = new FakeTestingPersonBuilder()
            .WithTitle("beta")
            .WithAge(100)
            .WithBirthMonth(BirthMonthEnum.February)
            .Build();
        var personThree = new FakeTestingPersonBuilder()
            .WithTitle("beta")
            .WithAge(50)
            .WithBirthMonth(BirthMonthEnum.March)
            .Build();
        var personFour = new FakeTestingPersonBuilder()
            .WithTitle("beta")
            .WithAge(20)
            .WithBirthMonth(BirthMonthEnum.April)
            .Build();
        List<TestingPerson> peopleList = [personOne, personTwo, personThree, personFour];

        var input = $"Title desc, Age asc, BirthMonth desc";

        // Act
        var appliedQueryable = peopleList.ApplyQueryKitSort(input);
        var people = appliedQueryable.ToList();

        // Assert
        people.Count.Should().Be(4);
        people[0].Id.Should().Be(personFour.Id);
        people[1].Id.Should().Be(personThree.Id);
        people[2].Id.Should().Be(personTwo.Id);
        people[3].Id.Should().Be(personOne.Id);
    }

    [Theory]
    [InlineData("Age")]
    [InlineData("Age ASC")]
    public void a_sort_is_ascending_by_default(string sort) => Ages(sort).Should().Equal(10, 20, 50);

    [Theory]
    [InlineData("Age desc")]
    [InlineData("-Age")]
    [InlineData("-Age desc")]
    [InlineData("-Age ASC")]
    public void a_minus_or_desc_makes_a_sort_descending(string sort) => Ages(sort).Should().Equal(50, 20, 10);

    [Theory]
    [InlineData("Age nonsense")]
    [InlineData("-Age nonsense")]
    [InlineData("Title, -Age down")]
    public void a_word_after_the_name_that_is_no_direction_throws(string sort)
    {
        var apply = () => Ages(sort);

        apply.Should().Throw<QueryKitParsingException>().WithMessage("Invalid direction: *. Allowed values are 'asc' and 'desc'.");
    }

    private static IEnumerable<int?> Ages(string sort)
    {
        TestingPerson[] people = [new() { Age = 20 }, new() { Age = 50 }, new() { Age = 10 }];
        return people.ApplyQueryKitSort(sort).Select(x => x.Age);
    }
}
