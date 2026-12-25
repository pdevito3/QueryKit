using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using QueryKit;
using QueryKit.Configuration;
using Shop.Application;
using Shop.@internal.Models;
using Shop.Infrastructure;

#if REPAIRED
[assembly: QueryKitType(typeof(Order))]
#endif

// This project does not name the type of the rows. Only the constructor of Orders in Application does.
var orders = new ServiceCollection().AddSingleton(typeof(IRepository<>), typeof(Repository<>)).AddSingleton<Orders>()
    .BuildServiceProvider().GetRequiredService<Orders>();
foreach (var filter in (string[])["Total > 5", "Version == 3", "Status == Paid", "Site.HostNameType == Dns"])
{
    Console.WriteLine($"{filter} -> {orders.Count(filter)}");
}

var config = new QueryKitConfiguration(settings =>
{
    settings.Property<Invoice>(x => x.Email).HasConversion<string>();
    settings.DerivedProperty(Rules.Level()!).HasQueryName("level");
});
Invoice[] invoices = [new()];
foreach (var filter in (string[])["Email == \"a@shop.example\"", "level == High"])
{
    Console.WriteLine($"{filter} -> {invoices.ApplyQueryKitFilter(filter, config).Count()}");
}

public enum Level { Low, High }

public static class Rules
{
    public static Expression<Func<Invoice, object>> Level()
    {
        return x => x.Total > 5 ? global::Level.High : global::Level.Low;
    }
}
