namespace Shop.@internal.Models;

using Kernel;

public enum Status { New, Paid }

public class Order : Entity
{
    public decimal Total { get; set; } = 9;

    public Status Status { get; set; } = Status.Paid;

    public Uri Site { get; set; } = new("https://shop.example/orders");
}

public class Invoice
{
    public decimal Total { get; set; } = 9;

    public Email Email { get; set; } = new("a@shop.example");
}

public record Email(string Value)
{
    public Email(Entity entity) : this($"{entity.Version}@shop.example")
    {
    }
}
