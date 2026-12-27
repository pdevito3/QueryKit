namespace QueryKit.IntegrationTests.Tests;

using Configuration;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

public class UnsignedNumberTests : TestBase
{
    private static readonly string[] Unsigned = ["Byte", "UShort", "UInt", "ULong"];
    private static readonly string[] Members = ["SByte", "Short", "Int", "Long", "MaybeInt", "MaybeUInt", .. Unsigned];

    private static readonly Reading[] Rows =
    [
        new() { Id = 1, SByte = -1, Short = -1, Int = -1, Long = -1, MaybeInt = -1, Double = 1e30, Byte = 1, UShort = 1, UInt = 1, ULong = 1, MaybeUInt = 1 },
        new() { Id = 2, SByte = 3, Short = -300, Int = -70_000, Long = -5_000_000_000, MaybeInt = null, Double = -2.5, Byte = 200, UShort = 2, UInt = 0, ULong = 3, MaybeUInt = 5 },
        new() { Id = 3, SByte = -5, Short = 7, Int = 2, Long = 7, MaybeInt = 0, Double = 3, Byte = 0, UShort = 7, UInt = 9, ULong = 0, MaybeUInt = null },
        new() { Id = 4 }
    ];

    [Fact]
    public async Task signed_and_unsigned_numbers_compare_by_value_as_in_postgres()
    {
        await using var readings = await ReadingContext.Create();
        foreach (var left in Members)
        {
            foreach (var right in Unsigned.Append("MaybeUInt"))
            {
                await readings.Matches($"{left} < {right}");
                await readings.Matches($"{right} <= {left}");
                await readings.Matches($"{left} != {right}");
            }
        }
    }

    [Fact]
    public async Task arithmetic_on_unsigned_numbers_can_be_negative_as_in_postgres()
    {
        await using var readings = await ReadingContext.Create();
        foreach (var left in Members.Where(name => name is not ("SByte" or "Byte")))
        {
            foreach (var right in Unsigned)
            {
                await readings.Matches($"({left} - {right}) > 0");
                await readings.Matches($"({right} - {left}) < Int");
                await readings.Matches($"({left} * 3 / 2) > {right}");
            }
        }
    }

    [Fact]
    public async Task arithmetic_on_unsigned_numbers_compares_with_a_double_as_in_postgres()
    {
        await using var readings = await ReadingContext.Create();
        foreach (var member in Unsigned.Where(name => name != "Byte"))
        {
            await readings.Matches($"({member} - 3) > Double");
            await readings.Matches($"({member} + -3) > Double");
            await readings.Matches($"({member} * {member}) < Double");
            await readings.Matches($"({member} + Double) > -2");
        }
    }

    [Theory]
    [InlineData("(ULong - (1 - 5)) >= 1", 1, 2, 3, 4)]
    [InlineData("(UInt + (1 - 5)) >= 1", 3)]
    [InlineData("(ULong * (2 - 3)) < 0", 1, 2)]
    [InlineData("(ULong + (1 - 5) + (5 - 1)) == ULong", 1, 2, 3, 4)]
    [InlineData("(UShort + -1) > 0", 2, 3)]
    [InlineData("(UInt + -1) > 0", 3)]
    [InlineData("(ULong + -1) > 0", 2)]
    [InlineData("(MaybeUInt + -1) > 0", 2)]
    [InlineData("(UInt * -1) < 0", 1, 3)]
    [InlineData("(UInt + 0) < -1")]
    [InlineData("(UInt - 5) > 0", 3)]
    public async Task a_negative_number_beside_an_unsigned_member_stays_negative(string filter, params int[] expected)
    {
        await using var readings = await ReadingContext.Create();

        (await readings.Matches(filter)).Should().Equal(expected);
        (await readings.Matches(filter, new QueryKitConfiguration(config => config.ParameterizeFilterValues = true))).Should().Equal(expected);
    }

    private sealed class ReadingContext(DbContextOptions options) : DbContext(options)
    {
        private static readonly SemaphoreSlim Lock = new(1);

        public DbSet<Reading> Readings => Set<Reading>();

        public static async Task<ReadingContext> Create()
        {
            var shared = new TestingServiceScope().DbContext().Database.GetConnectionString();
            var own = new NpgsqlConnectionStringBuilder(shared) { Database = "unsigned_numbers" }.ConnectionString;
            var context = new ReadingContext(new DbContextOptionsBuilder().UseNpgsql(own).Options);
            await Lock.WaitAsync();
            try
            {
                if (await context.Database.EnsureCreatedAsync())
                {
                    context.AddRange(Rows.AsEnumerable());
                    await context.SaveChangesAsync();
                }
            }
            finally
            {
                Lock.Release();
            }

            return context;
        }

        public async Task<int[]> Matches(string filter, IQueryKitConfiguration? config = null)
        {
            var ids = await Readings.ApplyQueryKitFilter(filter, config).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
            Rows.ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(ids, filter);
            var largeList = Enumerable.Repeat(Rows, 5_000).SelectMany(rows => rows).ToList();
            largeList.ApplyQueryKitFilter(filter, config).Take(ids.Length).Select(x => x.Id).Should().Equal(ids, filter);
            return ids;
        }
    }

    public class Reading
    {
        public int Id { get; set; }
        public sbyte SByte { get; set; }
        public short Short { get; set; }
        public int Int { get; set; }
        public long Long { get; set; }
        public int? MaybeInt { get; set; }
        public double Double { get; set; }
        public byte Byte { get; set; }
        public ushort UShort { get; set; }
        public uint UInt { get; set; }
        public ulong ULong { get; set; }
        public uint? MaybeUInt { get; set; }
    }
}
