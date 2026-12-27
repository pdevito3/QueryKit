using Library;
using QueryKit.Generator.Tests;

Order[] rows = [new() { Id = 1, Total = 9 }, new() { Id = 2 }];
Console.WriteLine(rows.Search("Total > 5"));
Probe.Filter(rows, "Total", ">", 5m);

public class Order
{
    public int Id { get; set; }

    public decimal Total { get; set; }
}
