namespace QueryKit;

using Configuration;

public class QueryKitPropertyMapping<TModel>
{
    private readonly QueryKitPropertyInfo _propertyInfo;

    public QueryKitPropertyMapping(QueryKitPropertyInfo propertyInfo)
    {
        _propertyInfo = propertyInfo;
    }

    public QueryKitPropertyMapping<TModel> PreventFilter()
    {
        _propertyInfo.CanFilter = false;
        return this;
    }

    public QueryKitPropertyMapping<TModel> PreventSort()
    {
        _propertyInfo.CanSort = false;
        return this;
    }

    public QueryKitPropertyMapping<TModel> HasQueryName(string queryName)
    {
        _propertyInfo.QueryName = queryName;
        return this;
    }

    public QueryKitPropertyMapping<TModel> HasConversion<TTarget>()
    {
        _propertyInfo.UsesConversion = true;
        _propertyInfo.ConversionTargetType = typeof(TTarget);
        return this;
    }

    public QueryKitPropertyMapping<TModel> HasMaxDepth(int maxDepth)
    {
        _propertyInfo.MaxDepth = maxDepth;
        return this;
    }

    public QueryKitPropertyMapping<TModel> HasCaseInsensitiveMode(CaseInsensitiveMode mode)
    {
        _propertyInfo.CaseInsensitiveComparison = mode;
        return this;
    }
}
