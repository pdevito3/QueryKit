namespace QueryKit.UnitTests;

using FluentAssertions;
using Memory;
using System.Numerics;

// The integration tests compare the same filters with PostgreSQL
public class UnsignedNumberTests
{
    [Theory]
    [InlineData("Short < UInt", true)]
    [InlineData("MaybeInt < UInt", true)]
    [InlineData("Int == UInt", false)]
    [InlineData("SByte < Byte", true)]
    [InlineData("Short < UShort", true)]
    [InlineData("Long < ULong", true)]
    [InlineData("ULong > Int", true)]
    [InlineData("(Short + 0) < UInt", true)]
    [InlineData("(UInt - MaybeUInt) < 0", true)]
    [InlineData("(UShort - OtherUShort) < UShort", true)]
    [InlineData("(ULong - OtherULong) < 0", true)]
    [InlineData("(UInt + Short) > 1", false)]
    [InlineData("(ULong / 2) > 1", true)]
    public void a_negative_number_is_below_an_unsigned_one(string filter, bool matches)
    {
        Reading[] rows = [new()];

        rows.ApplyQueryKitFilter(filter).Any().Should().Be(matches);
        rows.Any(RowFilter.Create<Reading>(filter, null, compile: true)).Should().Be(matches);
    }

    // QueryKit 1.18.0 gives rows for each of these filters. Row 1 has NaN, and the products of rows 3 and 4 do not fit in a decimal.
    [Theory]
    [InlineData("(Hits + 1) > Rate", 2, 4)]
    [InlineData("(Hits - 1) <= Rate", 3)]
    [InlineData("(Rate * 1) < (Hits + 1)", 2, 4)]
    [InlineData("(Hits - 5) < Size", 3)]
    [InlineData("(MaybeHits - 5) > Rate", 2, 4)]
    [InlineData("((Hits + 1) * Rate) > 5", 2, 3)]
    [InlineData("(Hits * Hits) > 5", 1, 2, 3, 4)]
    [InlineData("(Hits * Hits * Hits * Hits) > Hits", 1, 2, 3, 4)]
    [InlineData("(Hits * Hits * -1 * Hits) < 0", 1, 2, 3, 4)]
    [InlineData("(Hits * Hits * Price) > 5", 1, 2, 3, 4)]
    [InlineData("(Hits * Hits * 2.5) > 5", 1, 2, 3, 4)]
    [InlineData("(Hits * Hits + 0.5) > Price", 1, 2, 3, 4)]
    [InlineData("(Balance + Hits) > Balance", 1, 2, 3, 4)]
    [InlineData("(Hits - 11) < Big", 1, 2)]
    [InlineData("(Hits - 11) > Other", 3, 4)]
    public void arithmetic_with_a_ulong_never_throws(string filter, params int[] expected)
    {
        Counter[] rows =
        [
            new() { Id = 1, Hits = 10, Rate = double.NaN, Size = float.NaN },
            new() { Id = 2, Hits = 10, Rate = 3, Size = 3 },
            new() { Id = 3, Hits = 10_000_000_000_000_000_000, Rate = 1e30, Size = 1e30f },
            new() { Id = 4, Hits = ulong.MaxValue, Rate = -3, Size = -3 }
        ];

        rows.ApplyQueryKitFilter(filter).Select(x => x.Id).Should().Equal(expected);
        rows.Where(RowFilter.Create<Counter>(filter, null, compile: true)).Select(x => x.Id).Should().Equal(expected);
    }

    [Theory]
    [InlineData("(Hits + -20) < -5", 1)]
    [InlineData("(Hits + -20) < Rate", 1)]
    [InlineData("(Hits - (1 - 5)) > 13", 1)]
    [InlineData("(Hits + Rate) > -5", 1)]
    [InlineData("(Hits + -3) > Big", 1)]
    [InlineData("(Hits * (2 - 3)) < Rate", 1)]
    public void a_negative_number_beside_a_ulong_and_a_double_never_throws(string filter, int count)
    {
        Counter[] rows = [new() { Hits = 10, Rate = 1e30 }];

        rows.ApplyQueryKitFilter(filter).Should().HaveCount(count);
        rows.Where(RowFilter.Create<Counter>(filter, null, compile: true)).Should().HaveCount(count);
        rows.AsQueryable().ApplyQueryKitFilter(filter).Should().HaveCount(count);
    }

    [Fact]
    public void arithmetic_with_a_ulong_divides_by_zero_with_an_error()
    {
        Counter[] rows = [new() { Hits = 0 }];

        FluentActions.Invoking(() => rows.ApplyQueryKitFilter("(1 / Hits) > 0").ToList()).Should().Throw<DivideByZeroException>();
        FluentActions.Invoking(() => rows.Where(RowFilter.Create<Counter>("(1 / Hits) > 0", null, compile: true)).ToList()).Should().Throw<DivideByZeroException>();
    }

    public class Counter
    {
        public int Id { get; set; }
        public ulong Hits { get; set; }
        public ulong? MaybeHits => Hits;
        public long Balance => -1;
        public double Rate { get; set; }
        public float Size { get; set; }
        public decimal Price => 100;
        public BigInteger Big => 3;
        public BigInteger Other => 3;
    }

    public class Reading
    {
        public sbyte SByte { get; } = -1;
        public short Short { get; } = -1;
        public int Int { get; } = -1;
        public int? MaybeInt { get; } = -1;
        public long Long { get; } = -1;
        public byte Byte { get; } = 255;
        public ushort UShort { get; } = 2;
        public ushort OtherUShort { get; } = 3;
        public uint UInt { get; } = 2;
        public uint? MaybeUInt { get; } = 3;
        public ulong ULong { get; } = 3;
        public ulong OtherULong { get; } = 4;
    }
}
