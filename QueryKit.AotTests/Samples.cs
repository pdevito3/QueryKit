namespace QueryKit.AotTests;

/// <summary>Rows with nulls, with empty collections, and with values near the bounds of their types.</summary>
internal static class Samples
{
    public static readonly Row[] Families =
    [
        new(),
        new() { Kids = [], Tags = [], Scores = [], Email = new("x"), First = new Kid { Age = -1 } },
        new() { Kids = [new Kid { Age = 1, Name = "x", Things = [Nulls(), Others(), new()] }], Tags = ["B", "a"], Scores = [3], Pair = (3, new Money(1)), First = new Kid { Age = 3, Name = "B", Things = [new()] } },
        new() { Kids = [null!, new Kid { Age = 3 }], Tags = [null!, "x"], Email = null!, First = new Kid { Name = "", Things = [Nulls()] } },
        new() { Kids = [new Kid { Age = 3, Name = "b", Things = null! }], Tags = null!, Scores = null!, First = null! },
        new() { Kids = null! }
    ];

    public static Everything<Money> Others() => new()
    {
        Own = new Money(3), MaybeOwn = new Money(3), Truck = new Truck(4), Text = "T/a", MaybeText = "T/a", Bool = true, MaybeBool = true, Char = 'C', MaybeChar = 'C',
        Size = Size.Small, MaybeSize = Size.Small, SByte = -3, MaybeSByte = -3, Byte = 200, MaybeByte = 200, Short = -300, MaybeShort = -300,
        UShort = 60000, MaybeUShort = 60000, Int = -7, MaybeInt = -7, UInt = uint.MaxValue, MaybeUInt = uint.MaxValue, Long = -8, MaybeLong = -8,
        ULong = ulong.MaxValue, MaybeULong = ulong.MaxValue, Int128 = -9, MaybeInt128 = -9, UInt128 = 9, MaybeUInt128 = 9, Half = (Half)2.5,
        MaybeHalf = (Half)2.5, Float = float.NaN, MaybeFloat = float.NaN, Double = -2.5, MaybeDouble = -2.5, Decimal = 2.5m, MaybeDecimal = 2.5m,
        Big = -10, MaybeBig = -10, DateTime = new DateTime(2019, 1, 1), MaybeDateTime = new DateTime(2019, 1, 1),
        DateTimeOffset = new DateTimeOffset(2019, 1, 1, 0, 0, 0, default), MaybeDateTimeOffset = new DateTimeOffset(2019, 1, 1, 0, 0, 0, default),
        DateOnly = new DateOnly(2019, 1, 1), MaybeDateOnly = new DateOnly(2019, 1, 1), TimeOnly = new TimeOnly(1, 0),
        MaybeTimeOnly = new TimeOnly(1, 0), TimeSpan = TimeSpan.FromHours(1), MaybeTimeSpan = TimeSpan.FromHours(1),
        Guid = new Guid(1, 0, 0, new byte[8]), MaybeGuid = new Guid(1, 0, 0, new byte[8])
    };

    /// <summary>Values that a conversion, an operator, or a division refuses.</summary>
    public static Everything<Money> Extremes() => new()
    {
        Own = new Money(decimal.MaxValue), MaybeOwn = new Money(decimal.MaxValue), SByte = sbyte.MinValue, MaybeSByte = sbyte.MinValue, Byte = 0, MaybeByte = 0,
        Short = short.MinValue, MaybeShort = short.MinValue, UShort = 0, MaybeUShort = 0, Int = 0, MaybeInt = 0, UInt = 0, MaybeUInt = 0,
        Long = long.MaxValue, MaybeLong = long.MaxValue, ULong = 0, MaybeULong = 0, Int128 = Int128.MinValue, MaybeInt128 = Int128.MinValue, UInt128 = 0, MaybeUInt128 = 0,
        Half = Half.NaN, MaybeHalf = Half.NaN, Float = float.PositiveInfinity, MaybeFloat = float.PositiveInfinity, Double = double.NaN, MaybeDouble = 1e300,
        Decimal = decimal.MaxValue, MaybeDecimal = 0, Big = 0, MaybeBig = 0, DateTime = DateTime.MaxValue, MaybeDateTime = DateTime.MinValue,
        DateTimeOffset = DateTimeOffset.MaxValue, MaybeDateTimeOffset = DateTimeOffset.MinValue, TimeSpan = TimeSpan.MaxValue, MaybeTimeSpan = TimeSpan.Zero
    };

    public static Everything<Money> Nulls() => new()
    {
        MaybeOwn = null, MaybeText = null, MaybeBool = null, MaybeChar = null, MaybeSize = null, MaybeSByte = null, MaybeByte = null,
        MaybeShort = null, MaybeUShort = null, MaybeInt = null, MaybeUInt = null, MaybeLong = null, MaybeULong = null, MaybeInt128 = null,
        MaybeUInt128 = null, MaybeHalf = null, MaybeFloat = null, MaybeDouble = null, MaybeDecimal = null, MaybeBig = null, MaybeDateTime = null,
        MaybeDateTimeOffset = null, MaybeDateOnly = null, MaybeTimeOnly = null, MaybeTimeSpan = null, MaybeGuid = null
    };
}
