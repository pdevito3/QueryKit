namespace QueryKit;

public class QueryKitCustomOperationMapping<TModel>
{
    private readonly QueryKitPropertyInfo _propertyInfo;

    internal QueryKitCustomOperationMapping(QueryKitPropertyInfo propertyInfo)
    {
        _propertyInfo = propertyInfo;
    }

    public QueryKitCustomOperationMapping<TModel> HasQueryName(string queryName)
    {
        _propertyInfo.QueryName = queryName;
        return this;
    }

    public QueryKitCustomOperationMapping<TModel> PreventFilter()
    {
        _propertyInfo.CanFilter = false;
        return this;
    }
}
