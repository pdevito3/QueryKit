namespace QueryKit.Harvest;

using System.Numerics;

/// <summary>Values that need a rule of their own in memory: an item that can be null, an operator of a base class, and a ulong beside another number.</summary>
public class Mixed
{
    public List<int?> Scores { get; set; } = [];
    public int?[]? Ranks { get; set; }
    public Street? Bill { get; set; }
    public Street? Ship { get; set; }
    public Venue? Shop { get; set; }
    public ulong Hits { get; set; }
    public ulong? MaybeHits { get; set; }
    public long Balance { get; set; }
    public double Rate { get; set; }
    public decimal Price { get; set; }
    public BigInteger Total { get; set; }

    private static readonly Street Oslo = new("Oslo");

    public static readonly IReadOnlyList<Mixed> Rows =
    [
        new() { Scores = [5, null], Ranks = [null], Bill = Oslo, Ship = Oslo, Shop = Oslo, Hits = 10, MaybeHits = 10, Balance = -1, Rate = double.NaN, Price = 10, Total = 9 },
        new() { Scores = [5], Ranks = [], Bill = new("Oslo"), Ship = new("Oslo"), Shop = new Street("Oslo"), Hits = 3, Balance = 3, Rate = 3, Price = 2.5m, Total = 3 },
        new() { Scores = [null], Bill = new("Oslo"), Ship = new("Rome"), Shop = new Street("Rome"), Hits = 10_000_000_000_000_000_000, MaybeHits = 1, Balance = long.MaxValue, Rate = 1e30, Price = -1, Total = BigInteger.Pow(10, 30) },
        new() { Ranks = [1, 2], Ship = new("Rome"), Hits = 0, MaybeHits = ulong.MaxValue, Balance = -5, Rate = -2.5, Total = -1 }
    ];

    public static readonly string[] Filters =
    [
        .. from path in new[] { "Scores", "Ranks" }
           from test in new[] { "HasValue == false", "HasValue == true", "HasValue != true", "HasValue %== false", "HasValue %!= false", "HasValue ^$ false", "HasValue !^$ false", "HasValue ^^ [false]", "HasValue !^^ [false]", "HasValue %^^ [true]", "Value == 5" }
           select $"{path}.{test}",
        "Scores == 5", "Scores %!= 5", "Scores #> 1",
        "Bill == Ship", "Bill != Ship", "Bill == Shop", "Shop != Ship", "Shop == Shop", "Bill > Ship", "(Bill + Ship) > Shop",
        .. from left in new[] { "Hits", "(Hits + 1)", "(Hits - 5)", "(MaybeHits - 5)", "(Hits * Hits)", "(Hits / 2)", "(Hits * 0.5)", "(Hits + Balance)", "(Hits + -3)", "((Hits * Hits) * Price)" }
           from right in new[] { "Hits", "MaybeHits", "Balance", "Rate", "Price", "Total" }
           from comparison in new[] { ">", "==", "<=" }
           select $"{left} {comparison} {right}"
    ];
}

public abstract class Venue(string city)
{
    public string City { get; } = city;
    public static bool operator ==(Venue? left, Venue? right) => left?.City == right?.City;
    public static bool operator !=(Venue? left, Venue? right) => left?.City != right?.City;
    public static bool operator >(Venue? left, Venue? right) => string.CompareOrdinal(left?.City, right?.City) > 0;
    public static bool operator <(Venue? left, Venue? right) => string.CompareOrdinal(left?.City, right?.City) < 0;
    public static Venue? operator +(Venue? left, Venue? right) => left ?? right;
    public override bool Equals(object? obj) => obj is Venue venue && venue == this;
    public override int GetHashCode() => City.GetHashCode();
}

public class Street(string city) : Venue(city);
