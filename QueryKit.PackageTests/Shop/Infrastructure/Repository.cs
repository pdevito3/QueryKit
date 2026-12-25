namespace Shop.Infrastructure;

using Application;
using QueryKit;

public class Repository<T> : IRepository<T> where T : class, new()
{
    public int Count(string filter) => new[] { new T() }.ApplyQueryKitFilter(filter).Count();
}
