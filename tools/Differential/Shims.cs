// The harvested tests are in namespace QueryKit.Harvest.*, so each type here hides the QueryKit or test type of the same name.
namespace QueryKit.Harvest
{
    using System.Linq.Expressions;
    using System.Reflection;
    using System.Runtime.CompilerServices;
    using Bogus;
    using Configuration;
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
            SameSeed.Start();
            return [.. known, .. Enumerable.Range(0, count).Select(_ => make())];
        }
    }

    internal static class Fixed
    {
        private static Random _random = new(1);

        public static DateTime UtcNow { get; } = new DateTime(2024, 6, 15, 10, 20, 30, 123, DateTimeKind.Utc).AddTicks(4567);

        public static Guid NewGuid()
        {
            var bytes = new byte[16];
            _random.NextBytes(bytes);
            return new Guid(bytes);
        }

        public static void Start() => _random = new Random(1);
    }

    internal sealed class SameSeed : BeforeAfterTestAttribute
    {
        public override void Before(MethodInfo methodUnderTest)
        {
            // xunit runs the test classes in a random order, so make the shared rows before the first test takes a random value
            StandardRows.For<Recipe>();
            Start();
        }

        public static void Start()
        {
            Fixed.Start();
            Randomizer.Seed = new Random(1);
            Bogus.DataSets.Date.SystemClock = () => Fixed.UtcNow;
            AutoBogus.AutoFaker.Configure(x => x.WithDateTimeKind(DateTimeKind.Utc).WithRecursiveDepth(3).WithTreeDepth(1).WithRepeatCount(1));
        }
    }

    internal static class ExpressionDisplay
    {
        public static string ToDisplayString(this Expression expression) => expression.ToString();
    }

    // The tests name this internal type only in assertions, which run after the recorder
    internal sealed class FilterValue<T>;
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
