using Library;
using QueryKit.Generator.Tests;

Console.WriteLine(InternalSearches.Find([new Order { Total = 9 }], "Total > 5"));
Console.WriteLine(new InternalList<Invoice> { new() { Total = 9 } }.Search("Total > 5"));
Probe.Filter([new Order { Total = 9 }], "Total", ">", 5m);
Probe.Filter([new Invoice { Total = 9 }], "Total", ">", 5m);

public class Order
{
    public decimal Total { get; set; }
}

public class Invoice
{
    public decimal Total { get; set; }
}
