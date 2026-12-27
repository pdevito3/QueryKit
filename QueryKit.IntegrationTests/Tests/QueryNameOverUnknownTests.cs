namespace QueryKit.IntegrationTests.Tests;

using Configuration;
using Exceptions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SharedTestingHelper.Fakes;
using WebApiTestProject.Entities;

// A query name can have a space. A filter with such a name that fails throws the exception of its fault.
public class QueryNameOverUnknownTests : TestBase
{
    [Fact]
    public async Task failed_filter_with_a_spaced_query_name_throws_its_own_exception()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = $"query name {Guid.NewGuid()}";
        var fakePersonOne = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(30)
            .Build();
        var fakePersonTwo = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(10)
            .Build();
        await testingServiceScope.InsertAsync(fakePersonOne, fakePersonTwo);

        var config = new QueryKitConfiguration(config =>
        {
            config.CustomOperation<TestingPerson>((x, op, value) => x.Age > 17).HasQueryName("is adult");
        });

        // Act
        var failedFilter = () => testingServiceScope.DbContext().People
            .ApplyQueryKitFilter("""is adult == true && Title ==""", config);
        var appliedQueryable = testingServiceScope.DbContext().People
            .ApplyQueryKitFilter($"""is adult == true && Title == "{title}" """, config);
        var people = await appliedQueryable.ToListAsync();

        // Assert
        failedFilter.Should().ThrowExactly<ParsingException>().Which.Column.Should().Be(29);
        people.Count.Should().Be(1);
        people[0].Id.Should().Be(fakePersonOne.Id);
    }
}
