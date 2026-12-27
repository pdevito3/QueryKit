[assembly: QueryKit.QueryKitType(typeof(QueryKit.AotTests.Row))]
[assembly: QueryKit.QueryKitType(typeof(QueryKit.AotTests.Everything<QueryKit.AotTests.Money>))]
[assembly: QueryKit.QueryKitType(typeof(QueryKit.AotTests.Sides))]

namespace QueryKit.AotTests;

using System.Collections.Immutable;
using System.Numerics;

public enum Size
{
    Small,
    Large
}

public readonly record struct Money(decimal Amount)
{
    public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);

    public static bool operator >(Money a, Money b) => a.Amount > b.Amount;

    public static bool operator <(Money a, Money b) => a.Amount < b.Amount;

    public static Money operator *(Money a, decimal b) => new(a.Amount * b);

    public static Money operator *(int a, Money b) => new(a * b.Amount);

    public static Money operator +(Money a, int? b) => new(a.Amount + (b ?? 7));

    public static bool operator >=(Money a, decimal b) => a.Amount >= b;

    public static bool operator <=(Money a, decimal b) => a.Amount <= b;
}

/// <summary>A class with operators, which C# also calls for a null.</summary>
public record Load(int Kilos)
{
    public static Load operator +(Load a, Load b) => new(a.Kilos + b.Kilos);

    public static bool operator >(Load? a, Load? b) => a?.Kilos > b?.Kilos;

    public static bool operator <(Load? a, Load? b) => a?.Kilos < b?.Kilos;
}

/// <summary>Uses the operators of its base class.</summary>
public record Truck(int Kilos) : Load(Kilos);

public class Email(string value)
{
    public string Value { get; } = value;

    public override string ToString() => Value;
}

public class ShopDb
{
    public static string SoundsLike(string text) => text.ToUpperInvariant();
}

public class Kid
{
    public int Age { get; set; }

    public string? Name { get; set; }

    public List<Everything<Money>> Things { get; set; } = [];
}

public class Row
{
    public Kid First { get; set; } = new() { Age = 5, Name = "a" };

    public List<Kid> Kids { get; set; } = [new() { Age = 3, Things = [new()] }, new() { Age = 12, Name = "b" }];

    public string[] Tags { get; set; } = ["x", "y"];

    public ImmutableList<int> Scores { get; set; } = [1, 2];

    public Email Email { get; set; } = new("e");

    public (int Low, Money High) Pair { get; set; } = (1, new Money(2));
}

/// <summary>Two values of every type, so that a filter can compare a null on one side with an error on the other side.</summary>
public class Sides
{
    public Everything<Money>? A { get; set; }

    public Everything<Money>? B { get; set; }

    public List<Everything<Money>?> Items => [A];
}

/// <summary>A member of each value type, and of each nullable value type.</summary>
public class Everything<V> where V : struct
{
    public V Own { get; set; }
    public V? MaybeOwn { get; set; } = default(V);
    public Load Load { get; set; } = new(5);
    public Load? MaybeLoad { get; set; }
    public Truck Truck { get; set; } = new(6);
    public string Text { get; set; } = "t";
    public string? MaybeText { get; set; }
    public bool Bool { get; set; }
    public bool? MaybeBool { get; set; } = false;
    public char Char { get; set; } = 'c';
    public char? MaybeChar { get; set; } = 'c';
    public Size Size { get; set; } = Size.Large;
    public Size? MaybeSize { get; set; } = AotTests.Size.Large;
    public sbyte SByte { get; set; } = 5;
    public sbyte? MaybeSByte { get; set; } = 5;
    public byte Byte { get; set; } = 5;
    public byte? MaybeByte { get; set; } = 5;
    public short Short { get; set; } = 5;
    public short? MaybeShort { get; set; } = 5;
    public ushort UShort { get; set; } = 5;
    public ushort? MaybeUShort { get; set; } = 5;
    public int Int { get; set; } = 5;
    public int? MaybeInt { get; set; } = 5;
    public uint UInt { get; set; } = 5;
    public uint? MaybeUInt { get; set; } = 5;
    public long Long { get; set; } = 5;
    public long? MaybeLong { get; set; } = 5;
    public ulong ULong { get; set; } = 5;
    public ulong? MaybeULong { get; set; } = 5;
    public Int128 Int128 { get; set; } = 5;
    public Int128? MaybeInt128 { get; set; } = 5;
    public UInt128 UInt128 { get; set; } = 5;
    public UInt128? MaybeUInt128 { get; set; } = 5;
    public Half Half { get; set; } = (Half)5;
    public Half? MaybeHalf { get; set; } = (Half)5;
    public float Float { get; set; } = 5;
    public float? MaybeFloat { get; set; } = 5;
    public double Double { get; set; } = 5;
    public double? MaybeDouble { get; set; } = 5;
    public decimal Decimal { get; set; } = 5;
    public decimal? MaybeDecimal { get; set; } = 5;
    public BigInteger Big { get; set; } = 5;
    public BigInteger? MaybeBig { get; set; } = 5;
    public DateTime DateTime { get; set; } = new(2020, 5, 5);
    public DateTime? MaybeDateTime { get; set; } = new DateTime(2020, 5, 5);
    public DateTimeOffset DateTimeOffset { get; set; } = new(2020, 5, 5, 0, 0, 0, default);
    public DateTimeOffset? MaybeDateTimeOffset { get; set; } = new DateTimeOffset(2020, 5, 5, 0, 0, 0, default);
    public DateOnly DateOnly { get; set; } = new(2020, 5, 5);
    public DateOnly? MaybeDateOnly { get; set; } = new DateOnly(2020, 5, 5);
    public TimeOnly TimeOnly { get; set; } = new(5, 0);
    public TimeOnly? MaybeTimeOnly { get; set; } = new TimeOnly(5, 0);
    public TimeSpan TimeSpan { get; set; } = TimeSpan.FromHours(5);
    public TimeSpan? MaybeTimeSpan { get; set; } = TimeSpan.FromHours(5);
    public Guid Guid { get; set; } = new(5, 0, 0, new byte[8]);
    public Guid? MaybeGuid { get; set; } = new Guid(5, 0, 0, new byte[8]);
}
