namespace QueryKit.UnitTests;

using Configuration;
using Exceptions;
using FluentAssertions;

public class DeclaredOperatorTests
{
    private static readonly Item[] Rows =
    [
        new() { Id = 1, Count = 3, Price = new(5), Tax = new(1), Discount = new Money(2), Refund = new Money(9), Points = new(4), Bonus = new Bonus(2), Goal = new(5), Level = new Level(1), Crate = new(1), Text = "abc", Size = Size.Large, Tags = [1, 2, 3], Levels = [new Level(3)], Label = new(1) },
        new() { Id = 2, Count = 1, Price = new(5), Tax = new(7), Points = new(6), Goal = new(5), Level = new Level(0), MaybeCount = 9, Crate = new(9), Text = "a", Levels = [null], Label = new(4) },
        new() { Id = 3, Count = 2, Price = new(1), Tax = new(1), Discount = new Money(1), Points = new(1), Bonus = new Bonus(9), Goal = new(20), MaybeCount = 1, Levels = [] }
    ];

    private static readonly Item[] ManyRows = [.. Enumerable.Range(0, 5_000).Select(i => Rows[i % Rows.Length])];

    private static readonly Dictionary<string, Func<Item, bool>> Clauses = new()
    {
        ["(Count * Price) > Tax"] = x => x.Count * x.Price > x.Tax,
        ["(2 * Price) > Tax"] = x => 2 * x.Price > x.Tax,
        ["Count > Price"] = x => x.Count > x.Price,
        ["(Text + Price) > Tax"] = x => x.Text + x.Price > x.Tax,
        ["Text > Price"] = x => x.Text > x.Price,
        ["(Size + Price) > Tax"] = x => x.Size + x.Price > x.Tax,

        ["(Crate + Tags) > 3"] = x => x.Crate + x.Tags > 3,
        ["Crate > Tags"] = x => x.Crate > x.Tags,

        ["(Points + Bonus) > Goal"] = x => x.Points + x.Bonus > x.Goal,
        ["(Bonus + Points) > Goal"] = x => x.Bonus + x.Points > x.Goal,
        ["Points > Bonus"] = x => x.Points > x.Bonus,
        ["(Crate + MaybeCount) > 3"] = x => x.Crate + x.MaybeCount > 3,
        ["(MaybeCount + Crate) > 3"] = x => x.MaybeCount + x.Crate > 3,

        // The operator that takes a null wins over the lifted one
        ["Level > MaybeLevel"] = x => x.Level > x.MaybeLevel,
        ["(Level + MaybeLevel) > 2"] = x => x.Level + x.MaybeLevel > 2,
        ["Level == MaybeLevel"] = x => x.Level == x.MaybeLevel,
        ["Levels == MaybeLevel"] = x => x.Levels.Any(level => level == x.MaybeLevel),
        ["Levels > Level"] = x => x.Levels.Any(level => level > x.Level),
        ["Levels >= Floor"] = x => x.Levels.Any(level => level >= x.Floor),

        // C# lifts the operator
        ["(Discount + Refund) > Discount"] = x => x.Discount + x.Refund > x.Discount,
        ["(MaybeCount * Discount) > Discount"] = x => x.MaybeCount * x.Discount > x.Discount,
        ["(Bonus - Bonus) == Total"] = x => x.Bonus - x.Bonus == x.Total,
        ["Discount <= Refund"] = x => x.Discount <= x.Refund,

        // The more specific operator wins
        ["(Label + Crate) > 1"] = x => x.Label + x.Crate > 1,
        ["(Label + BigCrate) > 1"] = x => x.Label + x.BigCrate > 1,
        ["(Label + Text) > 1"] = x => x.Label + x.Text > 1,

        // The operator of a type wins over a less specific one that the other type inherits
        ["(BigCrate - Tape) > 1"] = x => x.BigCrate - x.Tape > 1,
        ["(BigCrate + Tags) > 3"] = x => x.BigCrate + x.Tags > 3,
        ["(Count - BigCrate) > 0"] = x => x.Count - x.BigCrate > 0
    };

    public static TheoryData<string> Filters() => [.. Clauses.Keys];

    [Theory]
    [MemberData(nameof(Filters))]
    public void a_filter_uses_the_operator_that_the_compiler_picks(string filter)
    {
        var expected = Rows.Where(Clauses[filter]).Select(x => x.Id).ToArray();

        Rows.ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
        ManyRows.ApplyQueryKitFilter(filter).Select(x => x.Id).Distinct().Should().BeEquivalentTo(expected);
        Rows.AsQueryable().ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Level == null", 2, 3)]
    [InlineData("Level != null", 1)]
    [InlineData("Level == \"0\"", 2, 3)]
    [InlineData("Level < \"1\"", 2, 3)]
    [InlineData("Level != \"0\"", 1)]
    public void a_value_uses_the_operator_that_takes_a_null(string filter, params int[] expected)
    {
        var config = new QueryKitConfiguration(x => x.Property<Item>(y => y.Level!).HasConversion<string>());

        Rows.ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(expected);
        ManyRows.ApplyQueryKitFilter(filter, config).Select(x => x.Id).Distinct().Should().BeEquivalentTo(expected);
        Rows.AsQueryable().ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(expected);
    }

    [Theory]
    [InlineData("(Price * MaybeCount) > Tax")]
    [InlineData("(Points + Extra) > Goal")]
    [InlineData("Discount > Crate")]
    [InlineData("(Crate * Tags) > 1")]
    public void a_filter_refuses_operands_that_1_18_0_refused(string filter)
    {
        FluentActions.Invoking(() => Rows.ApplyQueryKitFilter(filter).ToList()).Should().Throw<ParsingException>();
        FluentActions.Invoking(() => ManyRows.ApplyQueryKitFilter(filter).ToList()).Should().Throw<ParsingException>();
        FluentActions.Invoking(() => Rows.AsQueryable().ApplyQueryKitFilter(filter).ToList()).Should().Throw<ParsingException>();
    }

    public class Item
    {
        public int Id { get; init; }
        public int Count { get; init; }
        public int? MaybeCount { get; init; }
        public Money Price { get; init; }
        public Money Tax { get; init; }
        public Money? Discount { get; init; }
        public Money? Refund { get; init; }
        public Points Points { get; init; }
        public Points Goal { get; init; }
        public Bonus? Bonus { get; init; }
        public Bonus Extra { get; init; }
        public NeverNullableTotal Total { get; init; }
        public Level? Level { get; init; }
        public Level? MaybeLevel { get; init; }
        public Level Floor { get; init; } = new(0);
        public Level?[] Levels { get; init; } = [];
        public Crate? Crate { get; init; }
        public BigCrate BigCrate { get; init; } = new(2);
        public Label Label { get; init; }
        public Tape Tape { get; } = new();
        public string? Text { get; init; }
        public Size Size { get; init; }
        public int[] Tags { get; init; } = [];
    }

    public enum Size
    {
        Small,
        Large
    }

    public readonly record struct Money(decimal Amount)
    {
        public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);
        public static Money operator *(Money a, int b) => new(a.Amount * b);
        public static Money operator *(int a, Money b) => new(a * b.Amount);
        public static Money operator +(string? a, Money b) => new((a?.Length ?? 0) + b.Amount);
        public static Money operator +(Size a, Money b) => new((int)a + b.Amount);
        public static bool operator >(Money a, Money b) => a.Amount > b.Amount;
        public static bool operator <(Money a, Money b) => a.Amount < b.Amount;
        public static bool operator >=(Money a, Money b) => a.Amount >= b.Amount;
        public static bool operator <=(Money a, Money b) => a.Amount <= b.Amount;
        public static bool operator >(int a, Money b) => a > b.Amount;
        public static bool operator <(int a, Money b) => a < b.Amount;
        public static bool operator >(string? a, Money b) => a?.Length > b.Amount;
        public static bool operator <(string? a, Money b) => a?.Length < b.Amount;
    }

    public readonly record struct Points(int Value)
    {
        public static Points operator +(Points a, Bonus? b) => new(a.Value + (b?.Value ?? 1));
        public static Points operator +(Bonus? a, Points b) => b + a;
        public static bool operator >(Points a, Points b) => a.Value > b.Value;
        public static bool operator <(Points a, Points b) => a.Value < b.Value;
        public static bool operator >(Points a, Bonus? b) => a.Value > (b?.Value ?? 5);
        public static bool operator <(Points a, Bonus? b) => a.Value < (b?.Value ?? 5);
    }

    public readonly record struct Bonus(int Value)
    {
        public static NeverNullableTotal operator -(Bonus a, Bonus b) => new(a.Value - b.Value);
    }

    public readonly record struct NeverNullableTotal(int Value);

    public readonly struct Level(int value)
    {
        public Level(string value) : this(int.Parse(value))
        {
        }

        public int Value => value;

        public override bool Equals(object? obj) => obj is Level other && other.Value == Value;
        public override int GetHashCode() => Value;

        public static bool operator ==(Level? a, Level? b) => (a?.Value ?? 0) == (b?.Value ?? 0);
        public static bool operator !=(Level? a, Level? b) => !(a == b);
        public static bool operator >(Level? a, Level? b) => (a?.Value ?? 0) > (b?.Value ?? 0);
        public static bool operator <(Level? a, Level? b) => (a?.Value ?? 0) < (b?.Value ?? 0);
        public static bool operator >=(Level? a, Level b) => (a?.Value ?? 0) >= b.Value;
        public static bool operator <=(Level? a, Level b) => (a?.Value ?? 0) <= b.Value;
        public static bool operator >(Level a, Level b) => throw new NotSupportedException();
        public static bool operator <(Level a, Level b) => throw new NotSupportedException();
        public static int operator +(Level? a, Level? b) => (a?.Value ?? 0) + (b?.Value ?? 0) + 2;
        public static int operator +(Level a, Level b) => throw new NotSupportedException();
    }

    public class Crate(int size)
    {
        public int Size => size;

        public static int operator +(Crate? a, int[] b) => (a?.Size ?? 0) + b.Length;
        public static bool operator >(Crate? a, int[] b) => a?.Size > b.Length;
        public static bool operator <(Crate? a, int[] b) => a?.Size < b.Length;
        public static int operator +(Crate? a, int? b) => (a?.Size ?? 0) + (b ?? 3);
        public static int operator +(int? a, Crate? b) => (a ?? 5) + (b?.Size ?? 0);
        public static int operator -(Crate? a, object? b) => 0;
        public static int operator -(int a, Crate b) => a - b.Size;
    }

    public class BigCrate(int size) : Crate(size);

    public readonly record struct Label(int Value)
    {
        public static int operator +(Label a, object? b) => 1;
        public static int operator +(Label a, Crate? b) => 2;
        public static int operator +(Label a, BigCrate b) => a.Value;
    }

    public class Tape
    {
        public static int operator -(BigCrate a, Tape b) => a.Size;
    }
}
