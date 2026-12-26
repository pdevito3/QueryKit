namespace QueryKit.Harvest;

using System.Numerics;

/// <summary>One side of a pair of properties. The other side is null, or its owner is null and to read it throws, or it does not convert.</summary>
public class Side
{
    public int? Int { get; set; }
    public double? Double { get; set; }
    public decimal? Decimal { get; set; }
    public BigInteger? Big { get; set; }
    public DateTime? DateTime { get; set; }
    public DateTimeOffset? DateTimeOffset { get; set; }
    public DateOnly? DateOnly { get; set; }
    public TimeOnly? TimeOnly { get; set; }
    public TimeSpan? TimeSpan { get; set; }
    public Guid? Guid { get; set; }
    public Amount? Amount { get; set; }
    public string? Text { get; set; }

    public static readonly string[] Members = [nameof(Int), nameof(Double), nameof(Decimal), nameof(Big), nameof(DateTime), nameof(DateTimeOffset), nameof(DateOnly), nameof(TimeOnly), nameof(TimeSpan), nameof(Guid), nameof(Amount), nameof(Text)];

    public static Side Full(double number) => new()
    {
        Int = 2, Double = number, Decimal = 3, Big = 4, DateTime = new(2024, 1, 2), DateTimeOffset = new(2024, 1, 2, 0, 0, 0, System.TimeSpan.Zero), DateOnly = new(2024, 1, 2),
        TimeOnly = new(1, 2), TimeSpan = System.TimeSpan.FromHours(2), Guid = new("6d623e92-d2cf-4496-a2df-f49fa77328ee"), Amount = new(5), Text = "a"
    };
}

public class Pair
{
    public Side? A { get; set; }
    public Side? B { get; set; }
    public Side?[] Items => [A];

    /// <summary>Each kind of left side with each kind of right side. The tests run one row at a time, because a filter stops at the first error.</summary>
    public static readonly Pair[] Rows =
    [
        .. from a in new[] { new(), Side.Full(1), Side.Full(double.NaN), null }
           from b in new[] { new(), Side.Full(1), Side.Full(double.NaN), null }
           select new Pair { A = a, B = b }
    ];
}

public readonly record struct Amount(decimal Value)
{
    public static Amount operator +(Amount a, Amount b) => new(a.Value + b.Value);
    public static bool operator >(Amount a, Amount b) => a.Value > b.Value;
    public static bool operator <(Amount a, Amount b) => a.Value < b.Value;
}
