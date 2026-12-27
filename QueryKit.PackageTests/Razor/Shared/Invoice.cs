[assembly: QueryKit.QueryKitType(typeof(Shared.Invoice))]

namespace Shared;

public class Invoice
{
    public int Id { get; set; } = 1;
}
