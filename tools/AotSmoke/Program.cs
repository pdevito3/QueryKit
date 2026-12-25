using System.Runtime.CompilerServices;
using QueryKit;
using QueryKit.Configuration;
using QueryKit.Exceptions;

// Runs filters and sorts in memory, the way a consumer app does. Exits 1 on a wrong result or an exception.
// It has no IQueryable, because .NET itself marks AsQueryable() as unsafe for trimming and AOT.
var rows = Enumerable.Range(0, 100).Select(i => new Order
{
    Number = i,
    Customer = i % 2 == 0 ? $"Ann {i}" : $"bob {i}",
    Note = i % 10 == 0 ? null : $"note {i}",
    Total = i * 1.5m,
    Discount = i % 4 == 0 ? null : i,
    Weight = i / 2.0,
    Paid = i % 5 == 0,
    Status = (Status)(i % 3),
    Id = new Guid(i, 0, 0, new byte[8]),
    PlacedAt = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i),
    SentAt = i % 2 == 0 ? null : new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(i),
    Due = new DateOnly(2024, 1, 1).AddDays(i),
    Slot = new TimeOnly(i % 24, 0),
    Address = new Address { City = $"city {i % 10}" },
    Tags = i % 2 == 0 ? ["even", $"t{i}"] : ["odd"],
    Lines = [new Line { Sku = $"s{i}", Quantity = i }, new Line { Sku = "gift", Quantity = 0 }]
}).ToList();

var config = new QueryKitConfiguration(x =>
{
    x.Property<Order>(o => o.Customer).HasQueryName("buyer");
    x.Property<Order>(o => o.Address.City).HasQueryName("city");
    x.Property<Order>(o => o.Weight).PreventFilter().PreventSort();
    x.DerivedProperty<Order>(o => o.Customer + "/" + o.Address.City).HasQueryName("label");
    x.DerivedProperty<Order>(o => o.Weight > 40 ? Size.Large : Size.Small).HasQueryName("size");
    x.DerivedProperty<Order>(o => o.Lines.Where(l => l.Quantity > 90)).HasQueryName("bigkids");
    x.CustomOperation<Order>((o, op, value) => o.Lines.Sum(l => l.Quantity) > (int)value).HasQueryName("quantityOver");
});

(string Filter, int Count)[] filters =
[
    ("Number < 5", 5), ("Number >= 95", 5), ("Number != 3", 99), ("Total == 1.5", 1), ("Discount == null", 25), ("Discount > 90", 7), ("Weight <= 1.5", 4),
    ("Customer == \"Ann 2\"", 1), ("Customer ==* \"ANN 2\"", 1), ("Customer @= \"nn 1\"", 5), ("Customer _=* \"BOB\"", 50), ("Customer _-= \"9\"", 10), ("Customer !@= \"Ann\"", 50), ("Note == null", 10), ("Note @=* \"NOTE\"", 90),
    ("Paid == true", 20), ("Status == \"Sent\"", 33), ("Status == 1", 33), ("Status ^^ [\"New\", \"Sent\"]", 67), ("Id == \"00000007-0000-0000-0000-000000000000\"", 1),
    ("PlacedAt >= \"2024-02-01T00:00:00Z\"", 69), ("SentAt < \"2024-01-05T00:00:00Z\"", 2), ("Due == \"2024-01-10\"", 1), ("Slot == \"03:00:00\"", 5),
    ("Number ^^ [1, 2, 300]", 2), ("Number !^^ [1, 2]", 98), ("Address.City == \"city 3\"", 10), ("Tags ^$ \"even\"", 50), ("Tags !^$ \"even\"", 50), ("Tags #> 1", 50), ("Lines.Sku == \"s7\"", 1), ("Lines.Quantity %< 5", 5),
    ("(Number < 10 || Number > 90) && Paid == true", 3), ("(Customer, Note) @=* \"note 1\"", 10), ("(Number + 1) > 95", 5), ("Total > Number", 99)
];
(string Filter, int Count)[] configured = [("buyer == \"Ann 2\"", 1), ("city == \"city 3\" && Number < 50", 5), ("Weight > 1000", 100), ("label @= \"city 4\"", 10), ("quantityOver > 97", 2), ("size ^^ [Large]", 19), ("bigkids #> 0", 9)];
(string Sort, int[] First)[] sorts =
[
    ("Number desc", [99, 98, 97]), ("-Paid, Number", [0, 5, 10]), ("Status desc, Number desc", [98, 95, 92]), ("Address.City, Number", [0, 10, 20]), ("Discount, Number desc", [96, 92, 88]), ("Due", [0, 1, 2]), ("Customer desc", [99, 97, 95])
];

var (checks, failures) = (0, 0);
foreach (var (filter, count) in filters)
    Check(filter, count, () => rows.ApplyQueryKitFilter(filter).Count());
foreach (var (filter, count) in configured)
    Check($"{filter} [config]", count, () => rows.ApplyQueryKitFilter(filter, config).Count());
foreach (var (sort, first) in sorts)
    Check($"sort {sort}", string.Join(",", first), () => string.Join(",", rows.ApplyQueryKitSort(sort).Take(3).Select(x => x.Number)));
Check("sort buyer desc [config]", 99, () => rows.ApplyQueryKitSort("buyer desc", config).First().Number);
Check("decimal in the lambda of a derived property", 2, () => rows.ApplyQueryKitFilter("twice >= 294", new QueryKitConfiguration(x =>
    x.DerivedProperty<Order>(o => o.Total * 2).HasQueryName("twice"))).Count());
Check("decimal in the lambda of a custom operation", 1, () => rows.ApplyQueryKitFilter("totalOver > 147", new QueryKitConfiguration(x =>
    x.CustomOperation<Order>((o, op, value) => o.Total > (int)value).HasQueryName("totalOver"))).Count());
Check("unknown property throws", nameof(UnknownFilterPropertyException), () => ErrorOf("Nope == 1"));
Check("malformed filter throws", nameof(ParsingException), () => ErrorOf("Number =="));

Console.WriteLine($"dynamic code: {RuntimeFeature.IsDynamicCodeSupported}. {checks - failures} of {checks} checks passed, {failures} failed");
return failures == 0 ? 0 : 1;

string ErrorOf(string filter)
{
    try
    {
        return $"{rows.ApplyQueryKitFilter(filter).Count()} rows";
    }
    catch (QueryKitException e)
    {
        return e.GetType().Name;
    }
}

void Check<T>(string name, T expected, Func<T> run)
{
    checks++;
    string problem;
    try
    {
        var actual = run();
        if (EqualityComparer<T>.Default.Equals(actual, expected))
            return;
        problem = $"expected {expected}, got {actual}";
    }
    catch (Exception e)
    {
        problem = $"{e.GetType().Name}: {e.Message.Split('\n')[0]}{(e.InnerException is { } inner ? $" <- {inner.GetType().Name}: {inner.Message.Split('\n')[0]}" : "")}";
    }

    failures++;
    Console.WriteLine($"FAIL {name}: {problem}");
}

public enum Status { New, Sent, Done }

// Only a derived property has this type
public enum Size { Small, Large }

public sealed class Order
{
    public int Number { get; set; }
    public string Customer { get; set; } = "";
    public string? Note { get; set; }
    public decimal Total { get; set; }
    public int? Discount { get; set; }
    public double Weight { get; set; }
    public bool Paid { get; set; }
    public Status Status { get; set; }
    public Guid Id { get; set; }
    public DateTime PlacedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateOnly Due { get; set; }
    public TimeOnly Slot { get; set; }
    public Address Address { get; set; } = new();
    public List<string> Tags { get; set; } = [];
    public List<Line> Lines { get; set; } = [];
}

public sealed class Address
{
    public string City { get; set; } = "";
}

public sealed class Line
{
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
}
