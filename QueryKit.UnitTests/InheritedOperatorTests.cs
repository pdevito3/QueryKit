namespace QueryKit.UnitTests;

using Configuration;
using FluentAssertions;
using Memory;

// A derived class uses the operators of its base class, as in C#. So each filter has the clause that the C# compiler reads.
public class InheritedOperatorTests
{
    private static readonly Address Oslo = new("Oslo");

    private static readonly Order[] Rows =
    [
        new() { Id = 1, Bill = new Address("Oslo"), Ship = new Address("Oslo"), Place = new Address("Oslo"), Shop = new Shop("Oslo"), Home = new Home("Oslo"), Box = new Box("OSLO"), Fee = new Fee(3), Tax = new Fee(1), Total = new Amount(2), Key = new OrderId(1), Other = new OrderId(1), Label = new Label("a", 1), Name = new Label("a", 1) },
        new() { Id = 2, Bill = new Address("Oslo"), Ship = new Address("Rome"), Place = new Address("Rome"), Shop = new Shop("Rome"), Home = new Home("Rome"), Box = new Box("Rome"), Fee = new Fee(1), Tax = new Fee(3), Total = new Amount(2), Key = new OrderId(1), Other = new OrderId(2), Label = new Label("a", 1), Name = new Text("a") },
        new() { Id = 3 },
        new() { Id = 4, Bill = Oslo, Ship = Oslo, Place = Oslo, Box = new Box("Oslo"), Fee = new Fee(2) }
    ];

    private static readonly Dictionary<string, Func<Order, bool>> Clauses = new()
    {
        ["Bill == Place"] = x => x.Bill == x.Place,
        ["Place == Bill"] = x => x.Place == x.Bill,
        ["Bill != Place"] = x => x.Bill != x.Place,
        ["Bill == Ship"] = x => x.Bill == x.Ship,
        ["Bill != Ship"] = x => x.Bill != x.Ship,
        ["Bill == Shop"] = x => x.Bill == x.Shop,
        ["Home == Bill"] = x => x.Home == x.Bill,
        ["Home != Place"] = x => x.Home != x.Place,
        ["Bill == Any"] = x => ReferenceEquals(x.Bill, x.Any),
        ["Box == OtherBox"] = x => x.Box == x.OtherBox,
        ["Box == Place"] = x => x.Box == x.Place,
        ["Bills == Place"] = x => x.Bills.Any(bill => bill == x.Place),
        ["Bills %!= Ship"] = x => x.Bills.All(bill => bill != x.Ship),
        ["Key == Other"] = x => x.Key == x.Other,
        ["Key != Other"] = x => x.Key != x.Other,
        ["Label == Name"] = x => x.Label == x.Name,
        ["Name != Label"] = x => x.Name != x.Label,
        ["Fee > Tax"] = x => x.Fee > x.Tax,
        ["Fee <= Total"] = x => x.Fee <= x.Total,
        ["Total < Fee"] = x => x.Total < x.Fee,
        ["(Fee + Tax) > Total"] = x => x.Fee + x.Tax > x.Total,
        ["(Total + Fee) > Tax"] = x => x.Total + x.Fee > x.Tax,
        ["(Fee + Id) >= Tax"] = x => x.Fee + x.Id >= x.Tax,
        ["(Fee * 2) > (Tax + Total)"] = x => x.Fee * 2 > x.Tax + x.Total
    };

    public static TheoryData<string> Filters() => [.. Clauses.Keys];

    [Theory]
    [MemberData(nameof(Filters))]
    public void a_filter_uses_the_operator_that_the_compiler_picks(string filter)
    {
        var expected = Rows.Where(Clauses[filter]).Select(x => x.Id).ToArray();

        Rows.ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
        Rows.Where(RowFilter.Create<Order>(filter, null, compile: true)).Select(x => x.Id).Should().Equal(expected);
        Rows.AsQueryable().ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Weight == null", 2)]
    [InlineData("Weight != null", 1, 3)]
    public void a_check_for_null_does_not_call_an_inherited_operator(string filter, params int[] expected)
    {
        var config = new QueryKitConfiguration(x => x.Property<Parcel>(y => y.Weight!).HasConversion<string>());

        Parcels.ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(expected);
        Parcels.Where(RowFilter.Create<Parcel>(filter, config, compile: true)).Select(x => x.Id).Should().Equal(expected);
        Parcels.AsQueryable().ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(expected);
    }

    [Fact]
    public void a_sort_does_not_call_an_inherited_operator()
    {
        Parcels.ApplyQueryKitSort("Weight.Grams").Select(x => x.Id).Should().Equal(2, 3, 1);
        Parcels.AsQueryable().ApplyQueryKitSort("Weight.Grams").Select(x => x.Id).Should().Equal(2, 3, 1);
    }

    private static readonly Parcel[] Parcels = [new() { Id = 1, Weight = new Weight("5") }, new() { Id = 2 }, new() { Id = 3, Weight = new Weight("4") }];

    public class Parcel
    {
        public int Id { get; init; }
        public Weight? Weight { get; init; }
    }

    public class Order
    {
        public int Id { get; init; }
        public Address? Bill { get; init; }
        public Address? Ship { get; init; }
        public Place? Place { get; init; }
        public Shop? Shop { get; init; }
        public Home? Home { get; init; }
        public Box? Box { get; init; }
        public Box? OtherBox => Box is null ? null : new Box("oslo");
        public object? Any => Id == 1 ? new Address("Oslo") : Bill;
        public Address?[] Bills => [Bill];
        public Fee? Fee { get; init; }
        public Fee? Tax { get; init; }
        public Amount? Total { get; init; }
        public OrderId? Key { get; init; }
        public OrderId? Other { get; init; }
        public Label? Label { get; init; }
        public Text? Name { get; init; }
    }

#pragma warning disable CS0660, CS0661 // No filter calls Equals or GetHashCode
    public abstract class Place(string city)
    {
        public string City => city;

        public static bool operator ==(Place? left, Place? right) => left?.City == right?.City;
        public static bool operator !=(Place? left, Place? right) => !(left == right);
    }

    public class Address(string city) : Place(city);

    public class Home(string city) : Address(city);

    public class Shop(string city) : Place(city);

    /// <summary>Declares its own operators, so a Box beside a Box does not use the ones of Place.</summary>
    public class Box(string city) : Place(city)
    {
        public static bool operator ==(Box? left, Box? right) => string.Equals(left?.City, right?.City, StringComparison.OrdinalIgnoreCase);
        public static bool operator !=(Box? left, Box? right) => !(left == right);
    }

    public abstract class IdOf<T>(T value)
    {
        public T Value => value;

        public static bool operator ==(IdOf<T>? left, IdOf<T>? right) => left is null ? right is null : right is not null && Equals(left.Value, right.Value);
        public static bool operator !=(IdOf<T>? left, IdOf<T>? right) => !(left == right);
    }

    public class OrderId(int value) : IdOf<int>(value);

    /// <summary>The operators refuse a null.</summary>
    public abstract class Measure(int grams)
    {
        public int Grams => grams;

        public static bool operator ==(Measure left, Measure right) => left.Grams == right.Grams;
        public static bool operator !=(Measure left, Measure right) => left.Grams != right.Grams;
    }

    public class Weight(string grams) : Measure(int.Parse(grams));
#pragma warning restore CS0660, CS0661

    public class Amount(int units)
    {
        public int Units => units;

        public static bool operator >(Amount? left, Amount? right) => left?.Units > right?.Units;
        public static bool operator <(Amount? left, Amount? right) => left?.Units < right?.Units;
        public static bool operator >=(Amount? left, Amount? right) => left?.Units >= right?.Units;
        public static bool operator <=(Amount? left, Amount? right) => left?.Units <= right?.Units;
        public static Amount? operator +(Amount? left, Amount? right) => left is null || right is null ? null : new Amount(left.Units + right.Units);
        public static Amount? operator +(Amount? left, int right) => left is null ? null : new Amount(left.Units + right);
        public static Amount? operator *(Amount? left, int right) => left is null ? null : new Amount(left.Units * right);
    }

    public class Fee(int units) : Amount(units);

    public record Text(string Value);

    public record Label(string Value, int Size) : Text(Value);
}
