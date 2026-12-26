namespace Shop.Application;

using Shop.@internal.Models;

public interface IRepository<T> where T : class
{
    int Count(string filter);
}

#if HIDDEN_USE
public class Orders(IServiceProvider services)
{
    public int Count(string filter) => ((IRepository<Order>)services.GetService(typeof(IRepository<Order>))!).Count(filter);
}
#else
public class Orders(IRepository<Order> orders)
{
    public int Count(string filter) => orders.Count(filter);
}
#endif
