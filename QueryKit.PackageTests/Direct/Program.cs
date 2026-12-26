using QueryKit;
using QueryKit.Generator.Tests;

Order[] rows = [new() { Id = 1, Total = 9 }, new() { Id = 2 }];
Console.WriteLine(rows.ApplyQueryKitFilter("Total > 5").Count());
Probe.Filter(rows, "Total", ">", 5m);

public class Order
{
    public int Id { get; set; }

    public decimal Total { get; set; }
}
