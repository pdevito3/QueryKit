namespace QueryKit.IntegrationTests.Tests;

using Configuration;
using Exceptions;
using FluentAssertions;
using LeanFake;
using Microsoft.EntityFrameworkCore;
using SharedTestingHelper.Fakes;
using SharedTestingHelper.Fakes.Author;
using SharedTestingHelper.Fakes.Recipes;
using WebApiTestProject.Entities;
using WebApiTestProject.Entities.Recipes;

public class PropertyResolverTests : TestBase
{
    [Fact]
    public async Task unknown_property_clause_under_or_is_true_when_replaced_with_true()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (Nope == "x" || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.ReplaceWithTrue;
            config.AllowUnknownProperties = true;
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle(x => x.Id == fakePerson.Id);
    }

    [Fact]
    public async Task unknown_property_clause_under_or_does_not_return_every_row()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (Nope == "x" || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.AllowUnknownProperties = true;
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Fact]
    public async Task prevented_property_clause_under_or_does_not_return_every_row()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(30)
            .WithRating(1)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (Rating == 1 || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.Property<TestingPerson>(x => x.Rating!).PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Fact]
    public async Task prevented_property_is_found_by_its_path_when_another_query_name_matches_that_path()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var firstName = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithFirstName(firstName)
            .Build();
        var otherPerson = new FakeTestingPersonBuilder().Build();
        await testingServiceScope.InsertAsync(fakePerson, otherPerson);

        var input = $"""nick == "{firstName}" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.Title!).HasQueryName("firstname");
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName("nick").PreventFilter();
        });

        // Act
        var queryable = testingServiceScope.DbContext().People.ApplyQueryKitFilter(input, config);
        var people = await queryable.ToListAsync();

        // Assert
        queryable.ToQueryString().Should().NotContain("WHERE");
        people.Should().Contain(x => x.Id == fakePerson.Id);
        people.Should().Contain(x => x.Id == otherPerson.Id);
    }

    [Fact]
    public async Task property_is_not_prevented_by_another_property_whose_query_name_matches_its_path()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var firstName = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithFirstName(firstName)
            .Build();
        var otherPerson = new FakeTestingPersonBuilder().Build();
        await testingServiceScope.InsertAsync(fakePerson, otherPerson);

        var input = $"""nick == "{firstName}" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.Title!).HasQueryName("firstname").PreventFilter();
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName("nick");
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle();
        people[0].Id.Should().Be(fakePerson.Id);
    }

    [Fact]
    public async Task property_path_on_the_right_side_is_compared()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var name = Guid.NewGuid().ToString();
        var matchingRecipe = new FakeRecipeBuilder()
            .WithTitle(name)
            .Build();
        matchingRecipe.SetAuthor(new FakeAuthorBuilder().WithName(name).Build());
        var otherRecipe = new FakeRecipeBuilder()
            .WithTitle(name)
            .Build();
        otherRecipe.SetAuthor(new FakeAuthorBuilder().WithName(Guid.NewGuid().ToString()).Build());
        await testingServiceScope.InsertAsync(matchingRecipe, otherRecipe);

        var input = $"""Title == "{name}" && Title == Author.Name""";

        // Act
        var recipes = await testingServiceScope.DbContext().Recipes
            .ApplyQueryKitFilter(input)
            .ToListAsync();

        // Assert
        recipes.Should().ContainSingle(x => x.Id == matchingRecipe.Id);
    }

    [Fact]
    public async Task prevented_property_path_on_the_right_side_is_not_compared()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var name = Guid.NewGuid().ToString();
        var recipe = new FakeRecipeBuilder()
            .WithTitle(name)
            .WithRating(5)
            .Build();
        recipe.SetAuthor(new FakeAuthorBuilder().WithName(name).Build());
        await testingServiceScope.InsertAsync(recipe);

        var input = $"""Title == "{name}" && (Title == Author.Name || Rating > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.Property<Recipe>(x => x.Author.Name).PreventFilter();
        });

        // Act
        var recipes = await testingServiceScope.DbContext().Recipes
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        recipes.Should().BeEmpty();
    }

    [Fact]
    public async Task prevented_property_closes_the_members_below_it()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Guid.NewGuid().ToString();
        var firstRecipe = new FakeRecipeBuilder().WithTitle(title).WithRating(1).Build();
        firstRecipe.SetAuthor(new FakeAuthorBuilder().WithName("Ann").Build());
        var secondRecipe = new FakeRecipeBuilder().WithTitle(title).WithRating(2).Build();
        secondRecipe.SetAuthor(new FakeAuthorBuilder().WithName("Zoe").Build());
        await testingServiceScope.InsertAsync(firstRecipe, secondRecipe);

        var input = $"""Title == "{title}" && (Author.Name == "Ann" || Rating == 2)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<Recipe>(x => x.Author).PreventFilter().PreventSort();
        });

        // Act
        var filtered = await testingServiceScope.DbContext().Recipes
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();
        var sorted = await testingServiceScope.DbContext().Recipes
            .Where(x => x.Title == title)
            .ApplyQueryKitSort("Author.Name desc, Rating", config)
            .ToListAsync();

        // Assert
        filtered.Select(x => x.Id).Should().Equal(secondRecipe.Id);
        sorted.Select(x => x.Id).Should().Equal(firstRecipe.Id, secondRecipe.Id);
    }

    [Fact]
    public async Task prevented_property_in_arithmetic_is_not_filtered()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(5)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (Age + 0) > 10""";
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.Age!).PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle(x => x.Id == fakePerson.Id);
    }

    [Fact]
    public async Task prevented_property_on_the_right_side_is_not_compared()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("Same")
            .WithLastName("Same")
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (FirstName == LastName || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.Property<TestingPerson>(x => x.LastName!).PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Fact]
    public async Task prevented_property_on_the_right_side_is_not_compared_when_another_query_name_matches_its_name()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("Same")
            .WithLastName("Same")
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (FirstName == LastName || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName("lastname");
            config.Property<TestingPerson>(x => x.LastName!).PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Fact]
    public async Task prevented_property_in_a_list_is_not_filtered_in_any_case()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("Paul")
            .WithLastName("Other")
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (firstname, LastName) == "Paul" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.FirstName!).PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Fact]
    public async Task prevented_sort_property_with_a_query_name_is_not_sorted_when_written_by_its_member_name()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var firstPerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("A")
            .WithAge(1)
            .Build();
        var secondPerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("B")
            .WithAge(2)
            .Build();
        await testingServiceScope.InsertAsync(firstPerson, secondPerson);

        var input = "firstname desc, Age";
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName("first").PreventSort();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .Where(x => x.Title == title)
            .ApplyQueryKitSort(input, config)
            .ToListAsync();

        // Assert
        people.Select(x => x.Id).Should().Equal(firstPerson.Id, secondPerson.Id);
    }

    [Fact]
    public async Task prevented_custom_operation_is_not_filtered()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(5)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && adult == true""";
        var config = new QueryKitConfiguration(config =>
        {
            config.CustomOperation<TestingPerson>((x, op, value) => x.Age > 17).HasQueryName("adult").PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle(x => x.Id == fakePerson.Id);
    }

    [Fact]
    public async Task prevented_derived_property_is_not_filtered()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("Paul")
            .WithLastName("Other")
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && full == "no match" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.DerivedProperty<TestingPerson>(x => x.FirstName + " " + x.LastName).HasQueryName("full").PreventFilter();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle(x => x.Id == fakePerson.Id);
    }

    [Fact]
    public async Task prevented_derived_sort_property_is_not_sorted()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var firstPerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("A")
            .WithAge(1)
            .Build();
        var secondPerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("B")
            .WithAge(2)
            .Build();
        await testingServiceScope.InsertAsync(firstPerson, secondPerson);

        var input = "full desc, Age";
        var config = new QueryKitConfiguration(config =>
        {
            config.DerivedProperty<TestingPerson>(x => x.FirstName + " " + x.LastName).HasQueryName("full").PreventSort();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .Where(x => x.Title == title)
            .ApplyQueryKitSort(input, config)
            .ToListAsync();

        // Assert
        people.Select(x => x.Id).Should().Equal(firstPerson.Id, secondPerson.Id);
    }

    [Fact]
    public async Task query_name_in_a_property_list_is_filtered()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("Paul")
            .WithLastName("Other")
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (first, LastName) == "Paul" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName("first");
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle(x => x.Id == fakePerson.Id);
    }

    [Fact]
    public async Task query_name_in_arithmetic_is_filtered()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (years + 0) > 20""";
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.Age!).HasQueryName("years");
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle(x => x.Id == fakePerson.Id);
    }

    [Fact]
    public async Task prevented_property_clause_by_its_query_name_under_or_does_not_return_every_row()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithFirstName("Paul")
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && (first == "Paul" || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName("first").PreventFilter().PreventSort();
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Fact]
    public async Task unknown_property_in_arithmetic_removes_the_clause_when_unknown_properties_are_allowed()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithTitle(title)
            .WithAge(30)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Title == "{title}" && ((Nope + 1) > 3 || Age > 100)""";
        var config = new QueryKitConfiguration(config =>
        {
            config.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove;
            config.AllowUnknownProperties = true;
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().BeEmpty();
    }

    [Theory]
    [InlineData("first-name")]
    [InlineData("_first")]
    [InlineData("first name")]
    public async Task query_name_that_is_not_a_plain_identifier_filters_by_its_property(string queryName)
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var firstName = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder()
            .WithFirstName(firstName)
            .Build();
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""{queryName} == "{firstName}" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.Property<TestingPerson>(x => x.FirstName!).HasQueryName(queryName);
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle();
        people[0].Id.Should().Be(fakePerson.Id);
    }

    [Fact]
    public void non_public_mapped_property_is_unknown()
    {
        var testingServiceScope = new TestingServiceScope();

        var act = () => testingServiceScope.DbContext().People.ApplyQueryKitFilter("""nickname == "x" """);

        act.Should().Throw<UnknownFilterPropertyException>().Which.PropertyName.Should().Be("nickname");
    }

    [Fact]
    public async Task non_public_mapped_property_is_ignored_when_unknown_properties_are_allowed()
    {
        // Arrange
        var testingServiceScope = new TestingServiceScope();
        var title = Gen.Shared.Lorem.Sentence();
        var fakePerson = new FakeTestingPersonBuilder().WithTitle(title).Build();
        fakePerson.Nickname = "other";
        await testingServiceScope.InsertAsync(fakePerson);

        var input = $"""Nickname == "x" && Title == "{title}" """;
        var config = new QueryKitConfiguration(config =>
        {
            config.AllowUnknownProperties = true;
        });

        // Act
        var people = await testingServiceScope.DbContext().People
            .ApplyQueryKitFilter(input, config)
            .ToListAsync();

        // Assert
        people.Should().ContainSingle();
        people[0].Id.Should().Be(fakePerson.Id);
    }
}
