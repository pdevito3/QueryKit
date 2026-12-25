namespace QueryKit.UnitTests;

using FluentAssertions;
using Memory;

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
