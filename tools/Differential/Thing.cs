namespace QueryKit.Harvest;

using System.Globalization;
using Configuration;
using Operators;

/// <summary>One property for each kind of value that a filter can compare, plus the names that the README examples use.</summary>
public class Thing
{
    public string Name { get; set; } = "";
    public string? Title { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string Status { get; set; } = "";
    public string Type { get; set; } = "";
    public string Category { get; set; } = "";
    public char Initial { get; set; }
    public bool Active { get; set; }
    public bool? Favorite { get; set; }
    public byte Small { get; set; }
    public short Shorter { get; set; }
    public int Age { get; set; }
    public int? Rating { get; set; }
    public long Big { get; set; }
    public uint Unsigned { get; set; }
    public decimal Price { get; set; }
    public decimal? Cost { get; set; }
    public double Weight { get; set; }
    public double? Rate { get; set; }
    public float Ratio { get; set; }
    public Level Level { get; set; }
    public Level? MaybeLevel { get; set; }
    public Guid Id { get; set; }
    public Guid? ParentId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public DateTimeOffset SpecificDate { get; set; }
    public DateTimeOffset? MaybeDate { get; set; }
    public DateOnly Birthday { get; set; }
    public DateOnly? MaybeDay { get; set; }
    public TimeOnly Time { get; set; }
    public TimeOnly? MaybeTime { get; set; }
    public TimeSpan Length { get; set; }
    public Code Code { get; set; }
    public Contact? Email { get; set; }
    public Maker? Author { get; set; }
    public List<string> Tags { get; set; } = [];
    public string[]? Labels { get; set; }
    public int[] Numbers { get; set; } = [];
    public HashSet<Guid> Keys { get; set; } = [];
    public List<Level> Levels { get; set; } = [];
    public List<Part> Parts { get; set; } = [];

    public static readonly IReadOnlyList<Thing> Rows =
    [
        new()
        {
            Name = "salt", Title = "lamb", FirstName = "Jane", LastName = "Doe", Status = "Active", Type = "x", Category = "Electronics", Initial = 'a', Active = true, Favorite = true,
            Small = 1, Shorter = 2, Age = 9, Rating = 5, Big = 10_000_000_000, Unsigned = 7, Price = 100.5m, Cost = 10m, Weight = 1.5, Rate = 0.1, Ratio = 2.5f,
            Level = Level.High, MaybeLevel = Level.Low, Id = new("6d623e92-d2cf-4496-a2df-f49fa77328ee"), ParentId = new("8b1f0a62-4a5e-4c52-9f39-2a8d8a1c9e11"),
            CreatedAt = new(2022, 7, 1, 0, 0, 3, DateTimeKind.Utc), EndedAt = new(2022, 7, 2), SpecificDate = new(2022, 7, 1, 0, 0, 3, TimeSpan.Zero), MaybeDate = new(2022, 7, 1, 0, 0, 3, TimeSpan.FromHours(1)),
            Birthday = new(2022, 7, 1), MaybeDay = new(2022, 7, 2), Time = new(12, 30), MaybeTime = new(12, 30, 0, 500), Length = TimeSpan.FromMinutes(90),
            Code = new("7"), Email = new("hello@gmail.com"), Author = new() { Name = "lamb", Score = 3, Home = new() { City = "Paris" } },
            Tags = ["winner", "sweet"], Labels = ["a", "b"], Numbers = [1, 2, 3], Keys = [new("6d623e92-d2cf-4496-a2df-f49fa77328ee")], Levels = [Level.Low, Level.High],
            Parts = [new() { Name = "salt", Stock = 3, Tags = ["dry"] }, new() { Name = "pepper", Stock = 0, Tags = [] }]
        },
        new()
        {
            Name = "SALT", Title = "Lamb is great on a \"gee-ro\" not a \"gy-ro\" sandwich", FirstName = "John", LastName = "John", Status = "Inactive", Type = "Active", Category = "", Initial = 'Z', Favorite = false,
            Small = 255, Shorter = -2, Age = 25, Rating = null, Big = -1, Unsigned = 0, Price = 0.01m, Cost = null, Weight = -1.5e10, Rate = null, Ratio = 0,
            Level = Level.Low, MaybeLevel = null, Id = new("8b1f0a62-4a5e-4c52-9f39-2a8d8a1c9e11"), ParentId = null,
            CreatedAt = new DateTime(2022, 7, 1, 0, 0, 3, 678).AddTicks(7220), EndedAt = null, SpecificDate = new(2022, 6, 30, 23, 0, 3, TimeSpan.Zero), MaybeDate = null,
            Birthday = new(1999, 12, 31), MaybeDay = null, Time = new TimeOnly(12, 30).Add(TimeSpan.FromTicks(6787220)), MaybeTime = null, Length = TimeSpan.Zero,
            Code = new("12"), Email = new(null), Author = new() { Name = null, Score = null, Home = null },
            Tags = [], Labels = null, Numbers = [], Keys = [], Levels = [], Parts = []
        },
        new()
        {
            Name = "", Title = "", FirstName = " Jane ", LastName = "O'Neil, Jr", Status = "Active", Type = "Active", Category = "null", Initial = ' ', Active = true,
            Small = 0, Shorter = 0, Age = -10, Rating = 0, Big = 25, Unsigned = 25, Price = 25, Cost = 25, Weight = 25, Rate = 25, Ratio = 25,
            Level = Level.Medium, MaybeLevel = Level.Medium, CreatedAt = new(2030, 1, 1), SpecificDate = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), Birthday = new(2030, 1, 1),
            Code = new("0"), Email = null, Author = null,
            Tags = ["Winner"], Labels = [], Numbers = [25], Keys = [Guid.Empty], Levels = [Level.Medium], Parts = [new() { Name = "SALT", Stock = 25, Tags = ["dry", "white"] }]
        },
        new()
        {
            Name = "ça va? ß İ", Title = null, FirstName = "\"hi\"", LastName = "[a, b]", Status = "(x) && y || z", Type = "%", Category = "*", Initial = '"',
            Age = int.MaxValue, Rating = int.MinValue, Big = long.MaxValue, Unsigned = uint.MaxValue, Price = decimal.MaxValue, Cost = -0.5m, Weight = double.NaN, Rate = double.PositiveInfinity, Ratio = float.Epsilon,
            Level = (Level)99, Id = Guid.Empty, CreatedAt = DateTime.MinValue, SpecificDate = DateTimeOffset.MinValue, Birthday = DateOnly.MinValue, Time = TimeOnly.MaxValue,
            Code = new("-1"), Email = new("HELLO@gmail.com"), Author = new() { Name = "Ann", Score = 9, Home = new() { City = null } },
            Tags = ["a,b", "\"q\"", ""], Labels = ["winner"], Numbers = [-1, 1], Keys = [], Levels = [], Parts = [new() { Name = null, Stock = -1, Tags = ["wet"] }]
        }
    ];
}

public enum Level { Low = 1, Medium, High }

public readonly record struct Code(int Value)
{
    public Code(string value) : this(int.Parse(value, CultureInfo.InvariantCulture)) { }
}

public record Contact(string? Value);

public class Maker
{
    public string? Name { get; set; }
    public int? Score { get; set; }
    public Home? Home { get; set; }
}

public class Home
{
    public string? City { get; set; }
}

public class Part
{
    public string? Name { get; set; }
    public int Stock { get; set; }
    public List<string> Tags { get; set; } = [];
}

public class WithSoundsLike
{
    public static string SoundsLike(string text) => text.Length == 0 ? "" : text[..1].ToUpperInvariant();
}

internal static class Configs
{
    /// <summary>Settings that name no property, so they apply to every type.</summary>
    public static readonly (string Name, IQueryKitConfiguration? Config)[] ForAnyType =
    [
        ("no config", null),
        ("parameters, upper", New(x => (x.ParameterizeFilterValues, x.CaseInsensitiveComparison) = (true, CaseInsensitiveMode.Upper))),
        ("unknown is true", New(x => x.AllowUnknownProperties = true)),
        ("unknown is removed", New(x => (x.AllowUnknownProperties, x.IgnoredClauseBehavior) = (true, IgnoredClauseBehavior.Remove))),
        ("limits", New(x => (x.MaxNestingDepth, x.MaxInputLength, x.MaxPropertyDepth) = (2, 80, 0))),
        ("word operators", New(x =>
        {
            (x.EqualsOperator, x.NotEqualsOperator, x.GreaterThanOperator, x.LessThanOrEqualOperator, x.ContainsOperator, x.InOperator) = ("eq", "neq", "gt", "lte", "ct", "in");
            (x.HasOperator, x.HasCountGreaterThanOperator, x.AndOperator, x.OrOperator, x.CaseInsensitiveAppendix) = ("has", "count>", "and", "or", "i");
        }))
    ];

    public static readonly (string Name, IQueryKitConfiguration? Config)[] ForThing =
    [
        .. ForAnyType,
        ("query names", New(x =>
        {
            x.Property<Thing>(t => t.Name).HasQueryName("nm");
            x.Property<Thing>(t => t.FirstName!).HasQueryName("first").PreventSort();
            x.Property<Thing>(t => t.Age).HasQueryName("years-old");
            x.Property<Thing>(t => t.Title!).HasQueryName("lastname").HasCaseInsensitiveMode(CaseInsensitiveMode.Upper);
            x.Property<Thing>(t => t.Email!.Value!).HasQueryName("email");
            x.Property<Thing>(t => t.Author!.Name!).HasQueryName("chef");
            x.Property<Thing>(t => t.Parts.SelectMany(p => p.Tags)).HasQueryName("partTags");
            x.Property<Thing>(t => t.Parts.Select(p => p.Name)).HasQueryName("partNames");
        })),
        ("prevented is true", New(Prevent)),
        ("prevented is removed", New(x => { Prevent(x); x.IgnoredClauseBehavior = IgnoredClauseBehavior.Remove; })),
        ("prevented throws", New(x => { Prevent(x); x.IgnoredClauseBehavior = IgnoredClauseBehavior.Throw; })),
        ("allow list", New(x =>
        {
            x.UseAllowList = true;
            x.Property<Thing>(t => t.Title!);
            x.Property<Thing>(t => t.Rating!).PreventSort();
            x.Property<Thing>(t => t.Author!.Name!).HasQueryName("chef");
            x.Property<Thing>(t => t.Tags);
        })),
        ("computed", New(x =>
        {
            x.DbContextType = typeof(WithSoundsLike);
            x.Property<Thing>(t => t.Code).HasConversion<string>();
            x.Property<Thing>(t => t.Email!).HasQueryName("email").HasConversion<string>();
            x.DerivedProperty<Thing>(t => t.FirstName + " " + t.LastName).HasQueryName("fullname");
            x.DerivedProperty<Thing>(t => t.Age >= 18 && t.FirstName == "John").HasQueryName("adult_johns");
            x.DerivedProperty<Thing>(t => t.Price - (t.Cost ?? 0)).HasQueryName("profit").PreventSort();
            x.CustomOperation<Thing>((t, op, value) => t.Parts.Sum(p => p.Stock) > (int)value).HasQueryName("stockOver");
            x.CustomOperation<Thing>((t, op, value) => op == ComparisonOperator.EqualsOperator(false, false) ? t.Active == (bool)value : t.Active != (bool)value).HasQueryName("isActive");
            x.CustomOperation<Thing>((t, op, value) => t.CreatedAt > (DateTime)value).HasQueryName("isAfterDate");
            x.CustomOperation<Thing>((t, op, value) => t.Name == (string)value).HasQueryName("named").PreventFilter();
        })),
        ("depth", New(x =>
        {
            x.MaxPropertyDepth = 1;
            x.Property<Thing>(t => t.Author!).HasMaxDepth(2);
            x.DbContextType = typeof(Thing);
        }))
    ];

    private static void Prevent(QueryKitSettings settings)
    {
        settings.AllowUnknownProperties = true;
        settings.Property<Thing>(t => t.Title!).PreventFilter().PreventSort();
        settings.Property<Thing>(t => t.Age).HasQueryName("years").PreventFilter();
        settings.Property<Thing>(t => t.Author!.Name!).PreventFilter().PreventSort();
        settings.Property<Thing>(t => t.Tags).PreventFilter();
        settings.DerivedProperty<Thing>(t => t.FirstName + " " + t.LastName).HasQueryName("fullname").PreventFilter().PreventSort();
    }

    private static QueryKitConfiguration New(Action<QueryKitSettings> settings) => new(settings);
}
