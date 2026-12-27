namespace QueryKit.IntegrationTests.Tests;

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

public class InheritedOperatorTests : TestBase
{
    [Theory]
    [InlineData("Bill == Ship", 1, 3)]
    [InlineData("Bill != Ship", 2)]
    [InlineData("Buyer == Payer", 1, 3)]
    [InlineData("Buyer != Payer", 2)]
    public async Task an_operator_of_a_base_class_gives_the_rows_of_postgres(string filter, params int[] expected)
    {
        await using var orders = await OrderContext.Create();

        (await orders.Orders.ApplyQueryKitFilter(filter).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync()).Should().Equal(expected);
        orders.Orders.AsNoTracking().Include(x => x.Buyer).Include(x => x.Payer).AsEnumerable().ApplyQueryKitFilter(filter).Select(x => x.Id).Should().BeEquivalentTo(expected);
    }

    private sealed class OrderContext(DbContextOptions options) : DbContext(options)
    {
        public DbSet<Order> Orders => Set<Order>();

        public static async Task<OrderContext> Create()
        {
            var shared = new TestingServiceScope().DbContext().Database.GetConnectionString();
            var own = new NpgsqlConnectionStringBuilder(shared) { Database = $"inherited_operators_{Guid.NewGuid():N}" }.ConnectionString;
            var context = new OrderContext(new DbContextOptionsBuilder().UseNpgsql(own).Options);
            await context.Database.EnsureCreatedAsync();
            var (ann, bob) = (new Person { Id = 1 }, new Person { Id = 2 });
            context.AddRange(
                new Order { Id = 1, Bill = new("Oslo"), Ship = new("Oslo"), Buyer = ann, Payer = ann },
                new Order { Id = 2, Bill = new("Oslo"), Ship = new("Rome"), Buyer = ann, Payer = bob },
                new Order { Id = 3 });
            await context.SaveChangesAsync();
            return context;
        }

        protected override void OnModelCreating(ModelBuilder model)
        {
            model.Entity<Order>().Property(x => x.Bill).HasConversion(x => x!.City, x => new Address(x));
            model.Entity<Order>().Property(x => x.Ship).HasConversion(x => x!.City, x => new Address(x));
        }

        public override async ValueTask DisposeAsync()
        {
            await Database.EnsureDeletedAsync();
            await base.DisposeAsync();
        }
    }

    public class Order
    {
        public int Id { get; set; }
        public Address? Bill { get; set; }
        public Address? Ship { get; set; }
        public Person? Buyer { get; set; }
        public Person? Payer { get; set; }
    }

#pragma warning disable CS0660, CS0661 // No filter calls Equals or GetHashCode
    public abstract class Place(string city)
    {
        public string City => city;

        public static bool operator ==(Place? left, Place? right) => left?.City == right?.City;
        public static bool operator !=(Place? left, Place? right) => !(left == right);
    }

    public class Address(string city) : Place(city);

    public abstract class Entity
    {
        public int Id { get; set; }

        public static bool operator ==(Entity? left, Entity? right) => left?.Id == right?.Id;
        public static bool operator !=(Entity? left, Entity? right) => !(left == right);
    }
#pragma warning restore CS0660, CS0661

    public class Person : Entity;
}
