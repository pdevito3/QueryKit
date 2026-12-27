namespace QueryKit.UnitTests;

using Configuration;
using Exceptions;
using FluentAssertions;

public class PreventNestedTests
{
    [Theory]
    [InlineData("""Boss.Name == "Ann" """, "Boss.Name")]
    [InlineData("""Boss.Home.City == "Oslo" """, "Boss.Home.City")]
    [InlineData("""boss.NAME == "Ann" """, "boss.NAME")]
    [InlineData("BossName == Boss.Name", "Boss.Name")]
    [InlineData("(Boss.Age + 1) > 2", "Boss.Age")]
    [InlineData("(Id + 0) < (Boss.Age * 2)", "Boss.Age")]
    [InlineData("""(BossName, Boss.Name) == "Ann" """, "Boss.Name")]
    [InlineData("""Kids.Name == "Kim" """, "Kids.Name")]
    [InlineData("""Kids.Home.City == "Oslo" """, "Kids.Home.City")]
    [InlineData("""Kids.Toys == "car" """, "Kids.Toys")]
    [InlineData("CreatedAt.Year == 2024", "CreatedAt.Year")]
    [InlineData("LeftAt.Value.Year == 2024", "LeftAt.Value.Year")]
    [InlineData("Title.Length == 1", "Title.Length")]
    public void prevented_property_closes_the_members_below_it_in_a_filter(string input, string path)
    {
        var act = () => Filter(input, Closed(IgnoredClauseBehavior.Throw));

        act.Should().Throw<PreventedPropertyException>().Which.PropertyName.Should().Be(path);
        Filter(input).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(IgnoredClauseBehavior.Remove, """Boss.Name == "Ann" || Id == 2""", "2")]
    [InlineData(IgnoredClauseBehavior.Remove, """Boss.Name == "Ann" && Id == 2""", "2")]
    [InlineData(IgnoredClauseBehavior.Remove, """(BossName, Boss.Name) == "Zoe" """, "2")]
    [InlineData(IgnoredClauseBehavior.ReplaceWithTrue, """Boss.Name == "Nobody" || Id == 2""", "1,2")]
    public void clause_below_a_prevented_property_is_ignored(IgnoredClauseBehavior behavior, string input, string ids)
    {
        Filter(input, Closed(behavior)).Should().Be(ids);
    }

    [Theory]
    [InlineData("Boss.Name desc", "Boss.Name")]
    [InlineData("boss.home.city desc", "boss.home.city")]
    [InlineData("CreatedAt.Year desc", "CreatedAt.Year")]
    [InlineData("Title.Length desc", "Title.Length")]
    [InlineData("Kids.Count desc", "Kids.Count")]
    [InlineData("kids.count desc", "kids.count")]
    public void prevented_property_closes_the_members_below_it_in_a_sort(string input, string path)
    {
        var act = () => Sort(input, Closed(IgnoredClauseBehavior.Throw));

        act.Should().Throw<PreventedPropertyException>().Which.PropertyName.Should().Be(path);
        Sort(input, Closed(IgnoredClauseBehavior.Remove)).Should().Be("1,2");
        Sort(input).Should().Be("2,1");
    }

    [Theory]
    [InlineData("""Boss.Name == "Ann" """)]
    [InlineData("""boss.name == "Ann" """)]
    [InlineData("BossName == Boss.Name")]
    [InlineData("""Title == "Zoe" """)]
    public void prevented_derived_property_with_the_name_of_a_member_closes_the_filter(string input)
    {
        var act = () => Filter(input, DerivedWithNameOfMember());

        act.Should().Throw<PreventedPropertyException>();
        Filter(input).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("Boss.Name desc")]
    [InlineData("Title desc")]
    public void prevented_derived_property_with_the_name_of_a_member_closes_the_sort(string input)
    {
        var act = () => Sort(input, DerivedWithNameOfMember());

        act.Should().Throw<PreventedPropertyException>();
    }

    private static QueryKitConfiguration DerivedWithNameOfMember() => Config(x =>
    {
        x.DerivedProperty<User>(u => u.Boss.Name).PreventFilter().PreventSort();
        x.DerivedProperty<User>(u => u.Boss.Age).HasQueryName("Title").PreventFilter().PreventSort();
    });

    [Fact]
    public void prevented_property_closes_only_the_members_below_it()
    {
        var config = Config(x => x.Property<User>(u => u.Boss).PreventFilter().PreventSort());

        Filter("""BossName == "Zoe" """, config).Should().Be("2");
        Filter("""Kids.Boss.Name == "Ann" """, config).Should().Be("1");
        Sort("BossName desc", config).Should().Be("2,1");
    }

    [Fact]
    public void mapping_below_a_prevented_property_opens_its_path_and_the_members_below_it()
    {
        var config = Config(x =>
        {
            x.Property<User>(u => u.Boss.Home);
            x.Property<User>(u => u.Kids.Select(k => k.Name));
            x.Property<User>(u => u.Kids.Count);
            x.Property<User>(u => u.Boss).PreventFilter().PreventSort();
            x.Property<User>(u => u.Kids).PreventFilter().PreventSort();
        });

        Filter("""Boss.Home.City == "Rome" """, config).Should().Be("2");
        Filter("Boss.Home.City.Length == 4 && Id == 2", config).Should().Be("2");
        Filter("""Kids.Name == "Kim" """, config).Should().Be("1");
        Sort("Boss.Home.City desc", config).Should().Be("2,1");
        Sort("Kids.Count desc", config).Should().Be("2,1");
        FilterIsClosed("""Boss.Name == "Ann" """, config);
        FilterIsClosed("Kids.Age == 7", config);
        SortIsClosed("Boss.Name", config);
    }

    [Fact]
    public void nearest_mapping_decides()
    {
        var config = Config(x =>
        {
            x.Property<User>(u => u.Boss).PreventFilter().PreventSort();
            x.Property<User>(u => u.Boss.Home);
            x.Property<User>(u => u.Boss.Home.City).PreventFilter();
        });

        Filter("Boss.Home.Number == 9", config).Should().Be("2");
        FilterIsClosed("""Boss.Home.City == "Rome" """, config);
        FilterIsClosed("Boss.Home.City.Length == 4", config);
        Sort("Boss.Home.City.Length, Boss.Home.City desc", config).Should().Be("2,1");
    }

    [Fact]
    public void filter_and_sort_are_independent()
    {
        var config = Config(x =>
        {
            x.Property<User>(u => u.Boss).PreventFilter();
            x.Property<User>(u => u.CreatedAt).PreventSort();
        });

        FilterIsClosed("""Boss.Name == "Ann" """, config);
        Sort("Boss.Name desc", config).Should().Be("2,1");
        Filter("CreatedAt.Year == 2024", config).Should().Be("1");
        SortIsClosed("CreatedAt.Year desc", config);
    }

    [Fact]
    public void mapping_that_prevents_nothing_changes_nothing()
    {
        var config = Config(x => x.Property<User>(u => u.Boss).HasQueryName("lead"));

        Filter("""Boss.Name == "Ann" """, config).Should().Be("1");
        Sort("Boss.Name desc", config).Should().Be("2,1");
    }

    [Fact]
    public void prevented_property_with_a_conversion_closes_its_members()
    {
        var closed = Config(x => x.Property<User>(u => u.Email).HasConversion<string>().PreventFilter().PreventSort());
        var opened = Config(x =>
        {
            x.Property<User>(u => u.Email).HasConversion<string>().PreventFilter().PreventSort();
            x.Property<User>(u => u.Email.Value);
        });

        FilterIsClosed("""Email == "a@x.com" """, closed);
        FilterIsClosed("""Email.Value == "a@x.com" """, closed);
        SortIsClosed("Email.Value", closed);
        FilterIsClosed("""Email == "a@x.com" """, opened);
        Filter("""Email.Value == "a@x.com" """, opened).Should().Be("1");
        Sort("Email.Value desc", opened).Should().Be("2,1");
    }

    [Fact]
    public void query_name_of_a_prevented_property_does_not_open_its_members()
    {
        var config = Config(x => x.Property<User>(u => u.Email).HasQueryName("mail").PreventFilter().PreventSort());
        var byQueryName = () => Filter("""mail.Value == "a@x.com" """, config);

        FilterIsClosed("""mail == "a@x.com" """, config);
        FilterIsClosed("""Email.Value == "a@x.com" """, config);
        SortIsClosed("Email.Value", config);
        byQueryName.Should().Throw<UnknownFilterPropertyException>().Which.PropertyName.Should().Be("mail");
    }

    [Fact]
    public void query_name_of_a_mapping_below_a_prevented_property_works()
    {
        var config = Config(x =>
        {
            x.Property<User>(u => u.Email).PreventFilter().PreventSort();
            x.Property<User>(u => u.Email.Value).HasQueryName("mail");
        });

        Filter("""mail == "a@x.com" && Email.Value == "a@x.com" """, config).Should().Be("1");
        Sort("mail desc", config).Should().Be("2,1");
    }

    [Fact]
    public void derived_property_and_custom_operation_can_read_a_prevented_property()
    {
        var config = Config(x =>
        {
            x.Property<User>(u => u.Boss).PreventFilter().PreventSort();
            x.DerivedProperty<User>(u => u.Boss.Name).HasQueryName("lead");
            x.CustomOperation<User>((u, op, value) => u.Boss.Name == (string)value).HasQueryName("leadIs");
        });

        Filter("""lead == "Ann" && leadIs == "Ann" """, config).Should().Be("1");
        Sort("lead desc", config).Should().Be("2,1");
    }

    [Fact]
    public void path_that_is_not_on_the_allow_list_stays_unknown()
    {
        var config = Config(x =>
        {
            x.UseAllowList = true;
            x.Property<User>(u => u.Boss).PreventFilter().PreventSort();
            x.Property<User>(u => u.Boss.Home);
            x.Property<User>(u => u.Boss.Age);
        });
        var name = () => Filter("""Boss.Name == "Ann" """, config);
        var city = () => Filter("""Boss.Home.City == "Rome" """, config);
        var sort = () => Sort("Boss.Name", config);

        name.Should().Throw<UnknownFilterPropertyException>();
        city.Should().Throw<UnknownFilterPropertyException>();
        sort.Should().Throw<SortParsingException>();
        Filter("Boss.Age == 50", config).Should().Be("2");
    }

    [Fact]
    public void mapping_that_changes_after_the_configuration_is_built_applies()
    {
        var config = new QueryKitConfiguration(x => x.IgnoredClauseBehavior = IgnoredClauseBehavior.Throw);
        config.PropertyMappings.Property<User>(u => u.Boss).PreventFilter().PreventSort();

        FilterIsClosed("""Boss.Name == "Ann" """, config);
        SortIsClosed("Boss.Name", config);
    }

    private static QueryKitConfiguration Closed(IgnoredClauseBehavior behavior) => Config(x =>
    {
        x.IgnoredClauseBehavior = behavior;
        x.Property<User>(u => u.Boss).PreventFilter().PreventSort();
        x.Property<User>(u => u.Kids).PreventFilter().PreventSort();
        x.Property<User>(u => u.CreatedAt).PreventFilter().PreventSort();
        x.Property<User>(u => u.LeftAt!).PreventFilter();
        x.Property<User>(u => u.Title).PreventFilter().PreventSort();
    });

    private static QueryKitConfiguration Config(Action<QueryKitSettings> configure) => new(settings =>
    {
        settings.IgnoredClauseBehavior = IgnoredClauseBehavior.Throw;
        configure(settings);
    });

    private static void FilterIsClosed(string input, IQueryKitConfiguration config)
        => FluentActions.Invoking(() => Filter(input, config)).Should().Throw<PreventedPropertyException>();

    private static void SortIsClosed(string input, IQueryKitConfiguration config)
        => FluentActions.Invoking(() => Sort(input, config)).Should().Throw<PreventedPropertyException>();

    private static string Filter(string input, IQueryKitConfiguration? config = null)
        => string.Join(',', Rows.ApplyQueryKitFilter(input, config).Select(x => x.Id));

    private static string Sort(string input, IQueryKitConfiguration? config = null)
        => string.Join(',', Rows.ApplyQueryKitSort(input, config).Select(x => x.Id));

    private static readonly List<User> Rows =
    [
        new()
        {
            Id = 1, Title = "A", BossName = "Ann", Email = new Email("a@x.com"), CreatedAt = new DateTime(2024, 1, 1), LeftAt = new DateTime(2024, 1, 1),
            Boss = new Person { Name = "Ann", Age = 40, Home = new Home { City = "Oslo", Number = 5 } },
            Kids = [new Person { Name = "Kim", Age = 7, Toys = ["car"], Home = new Home { City = "Oslo" }, Boss = new Person { Name = "Ann" } }]
        },
        new()
        {
            Id = 2, Title = "Zoe", BossName = "Zoe", Email = new Email("b@x.com"), CreatedAt = new DateTime(2025, 1, 1),
            Boss = new Person { Name = "Zoe", Age = 50, Home = new Home { City = "Rome", Number = 9 } },
            Kids = [new Person { Name = "Lea" }, new Person { Name = "Max" }]
        }
    ];

    public class User
    {
        public int Id { get; set; }
        public string Title { get; set; } = "";
        public string BossName { get; set; } = "";
        public Email Email { get; set; } = null!;
        public Person Boss { get; set; } = null!;
        public List<Person> Kids { get; set; } = [];
        public DateTime CreatedAt { get; set; }
        public DateTime? LeftAt { get; set; }
    }

    public class Person
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public Home Home { get; set; } = new();
        public List<string> Toys { get; set; } = [];
        public Person? Boss { get; set; }
    }

    public class Home
    {
        public string City { get; set; } = "";
        public int Number { get; set; }
    }

    public record Email(string Value);
}
