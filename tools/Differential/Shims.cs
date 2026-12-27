// The harvested tests are in namespace QueryKit.Harvest.*, so each type here hides the QueryKit or test type of the same name.
namespace QueryKit.Harvest
{
    using System.Linq.Expressions;
    using System.Reflection;
    using System.Runtime.CompilerServices;
    using Configuration;
    using LeanFake;
    using WebApiTestProject.Database;
    using WebApiTestProject.Entities;
    using WebApiTestProject.Entities.Recipes;
    using Xunit.Sdk;

    internal static class FilterParser
    {
        public static Expression<Func<T, bool>> ParseFilter<T>(string input, IQueryKitConfiguration? config = null,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            config = V1Configuration.Or(config);
            Recorder.Filter<T>(Site.Of(file, line), input, config, StandardRows.For<T>());
            return QueryKit.FilterParser.ParseFilter<T>(input, config);
        }
    }

    internal static class SortParser
    {
        public static List<QueryKit.SortParser.SortExpressionInfo<T>> ParseSort<T>(string input, IQueryKitConfiguration? config = null,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            config = V1Configuration.Or(config);
            Recorder.Sort<T>(Site.Of(file, line), input, config, StandardRows.For<T>());
            return QueryKit.SortParser.ParseSort<T>(input, config);
        }
    }

    internal static class QueryKitExtensions
    {
        public static IEnumerable<T> ApplyQueryKitFilter<T>(this IEnumerable<T> source, string filter, IQueryKitConfiguration? config = null,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            config = V1Configuration.Or(config);
            var rows = source.ToList();
            Recorder.Filter(Site.Of(file, line), filter, config, rows);
            return QueryKit.QueryKitExtensions.ApplyQueryKitFilter(rows.AsEnumerable(), filter, config);
        }

        public static IQueryable<T> ApplyQueryKitFilter<T>(this IQueryable<T> source, string filter, IQueryKitConfiguration? config = null,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            config = V1Configuration.Or(config);
            var rows = source.ToList();
            Recorder.Filter(Site.Of(file, line), filter, config, rows);
            return QueryKit.QueryKitExtensions.ApplyQueryKitFilter(rows.AsQueryable(), filter, config);
        }

        public static IOrderedEnumerable<T> ApplyQueryKitSort<T>(this IEnumerable<T> source, string sort, IQueryKitConfiguration? config = null,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            config = V1Configuration.Or(config);
            var rows = source.ToList();
            Recorder.Sort(Site.Of(file, line), sort, config, rows);
            return QueryKit.QueryKitExtensions.ApplyQueryKitSort(rows.AsEnumerable(), sort, config);
        }

        public static IOrderedQueryable<T> ApplyQueryKitSort<T>(this IQueryable<T> source, string sort, IQueryKitConfiguration? config = null,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            config = V1Configuration.Or(config);
            var rows = source.ToList();
            Recorder.Sort(Site.Of(file, line), sort, config, rows);
            return QueryKit.QueryKitExtensions.ApplyQueryKitSort(rows.AsQueryable(), sort, config);
        }

        public static IQueryable<T> ApplyQueryKit<T>(this IQueryable<T> source, QueryKitData data,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
        {
            var rows = source.ToList();
            data = new QueryKitData { Filters = data.Filters, SortOrder = data.SortOrder, Configuration = data.Configuration ?? V1Configuration.Defaults };
            Recorder.Filter(Site.Of(file, line), data.Filters ?? "", data.Configuration, rows);
            Recorder.Sort(Site.Of(file, line), data.SortOrder ?? "", data.Configuration, rows);
            return QueryKit.QueryKitExtensions.ApplyQueryKit(rows.AsQueryable(), data);
        }

        public static IEnumerable<T> ApplyQueryKit<T>(this IEnumerable<T> source, QueryKitData data,
            [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : class
            => source.AsQueryable().ApplyQueryKit(data, file, line);
    }

    internal static class Site
    {
        public static string Of(string file, int line)
        {
            var suite = file.Contains("IntegrationTests") ? "integration" : "unit";
            return $"harvest/{suite}/{Path.GetFileName(file)}:{line}";
        }
    }

    internal static class StandardRows
    {
        private static readonly List<TestingPerson> People = Generate(6, () => new SharedTestingHelper.Fakes.FakeTestingPersonBuilder().Build(),
            new TestingPerson { Title = "salt", FirstName = "Jane", LastName = "Jane", Age = 9, Rating = 4.5m, BirthMonth = BirthMonthEnum.January, Favorite = true,
                Email = new EmailAddress("hello@gmail.com"), PhysicalAddress = new Address("1 Main", "", "Paris", "TX", "75460", "US"),
                Date = new DateOnly(2022, 7, 1), Time = new TimeOnly(0, 0, 3), SpecificDate = new DateTimeOffset(2022, 7, 1, 0, 0, 3, TimeSpan.Zero), SpecificDateTime = new DateTime(2022, 7, 1, 0, 0, 3) },
            new TestingPerson { Email = new EmailAddress(null), PhysicalAddress = new Address("", "", "", "", "", "") });
        private static readonly List<Recipe> Recipes = Generate(6, () => new SharedTestingHelper.Fakes.Recipes.FakeRecipeBuilder().Build());

        public static IReadOnlyList<T>? For<T>() => People as IReadOnlyList<T> ?? Recipes as IReadOnlyList<T>;

        private static List<T> Generate<T>(int count, Func<T> make, params T[] known)
        {
            Fixed.Start();
            return [.. known, .. Enumerable.Range(0, count).Select(_ => make())];
        }
    }

    internal static class Fixed
    {
        private static Random _random = new(1);

        public static DateTime UtcNow { get; } = new DateTime(2024, 6, 15, 10, 20, 30, 123, DateTimeKind.Utc).AddTicks(4567);

        public static Gen Gen { get; private set; } = new(1, UtcNow);

        public static Guid NewGuid()
        {
            var bytes = new byte[16];
            _random.NextBytes(bytes);
            return new Guid(bytes);
        }

        public static void Start() => (_random, Gen) = (new Random(1), new Gen(1, UtcNow));
    }

    internal sealed class SameSeed : BeforeAfterTestAttribute
    {
        public override void Before(MethodInfo methodUnderTest)
        {
            // xunit runs the test classes in a random order, so make the shared rows before the first test takes a random value
            StandardRows.For<Recipe>();
            Fixed.Start();
        }
    }

    // The harvested tests call these methods, and LeanFake does not have them
    internal static class AddressParts
    {
        public static string StreetAddress(this AddressGen _) => "1 Main St";
        public static string SecondaryAddress(this AddressGen _) => "Apt 2";
        public static string ZipCode(this AddressGen _) => "75460";
        public static string Country(this AddressGen _) => "United States";
    }

    internal static class ExpressionDisplay
    {
        public static string ToDisplayString(this Expression expression) => expression.ToString();
    }

    // The tests name this internal type only in assertions, which run after the recorder
    internal sealed class FilterValue<T>;
}

// The recipes for the harvested builders. They are fixed, so a change to the fakes of the tests does not change the corpus.
namespace SharedTestingHelper.Fakes
{
    using LeanFake;
    using QueryKit.WebApiTestProject.Entities;
    using QueryKit.WebApiTestProject.Entities.Authors.Models;
    using QueryKit.WebApiTestProject.Entities.Ingredients.Models;
    using QueryKit.WebApiTestProject.Entities.Recipes;
    using QueryKit.WebApiTestProject.Entities.Recipes.Models;

    [Fake<TestingPerson>]
    public sealed partial class FakeTestingPerson
    {
        private static string FirstName(Gen g) => g.Name.FirstName();
        private static string LastName(Gen g) => g.Name.LastName();
        private static string Title(Gen g) => g.Lorem.Sentence();
    }

    [Fake<RecipeForCreation>]
    public sealed partial class FakeRecipeForCreation
    {
        private static string Visibility(Gen g) => g.PickRandom(VisibilityEnum.List.ToArray()).Name;
        private static string CollectionEmail(Gen g) => g.Internet.Email();
    }

    [Fake<AuthorForCreation>]
    public sealed partial class FakeAuthorForCreation;

    [Fake<IngredientForCreation>]
    public sealed partial class FakeIngredientForCreation;
}

namespace SharedTestingHelper.Fakes.IngredientPreparations
{
    using LeanFake;
    using QueryKit.WebApiTestProject.Entities.Ingredients;

    [Fake<IngredientPreparation>]
    public sealed partial class FakeIngredientPreparation;
}

namespace QueryKit.WebApiTestProject.Database
{
    using Entities;
    using Entities.Authors;
    using Entities.Ingredients;
    using Entities.Recipes;

    public class TestingDbContext
    {
        private readonly List<object> _rows = [];

        public IQueryable<TestingPerson> People => Set<TestingPerson>();
        public IQueryable<Recipe> Recipes => Set<Recipe>();
        public IQueryable<Ingredient> Ingredients => Set<Ingredient>();
        public IQueryable<Author> Authors => Set<Author>();

        public void Add(IEnumerable<object> rows) => _rows.AddRange(rows);

        public static string SoundsLike(string query) => query.Length == 0 ? "" : query[..1].ToUpperInvariant();

        private IQueryable<T> Set<T>() => _rows.OfType<T>().AsQueryable();
    }
}

namespace QueryKit.Harvest.IntegrationTests
{
    using WebApiTestProject.Database;

    public class TestBase;

    public class TestingServiceScope
    {
        private readonly TestingDbContext _db = new();

        public TestingDbContext DbContext() => _db;

        public Task<int> InsertAsync<T>(params T[] entities) where T : class
        {
            _db.Add(entities);
            return Task.FromResult(entities.Length);
        }
    }
}

// Closer to the tests than their using directive for EF Core, so these win
namespace QueryKit.Harvest.IntegrationTests.Tests
{
    internal static class InMemoryQueries
    {
        public static Task<List<T>> ToListAsync<T>(this IQueryable<T> source) => Task.FromResult(source.ToList());

        public static Task<T?> FirstOrDefaultAsync<T>(this IQueryable<T> source) => Task.FromResult(source.FirstOrDefault());
    }
}
