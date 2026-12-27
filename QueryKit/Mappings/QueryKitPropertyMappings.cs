namespace QueryKit;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Configuration;
using Generated;
using Operators;

public class QueryKitPropertyMappings
{
    private readonly Dictionary<string, QueryKitPropertyInfo> _propertyMappings = new();
    private readonly Dictionary<string, QueryKitPropertyInfo> _derivedPropertyMappings = new();
    private readonly Dictionary<string, QueryKitPropertyInfo> _customOperationMappings = new();

    // The concrete type, because a foreach over the interface allocates
    internal Dictionary<string, QueryKitPropertyInfo> PropertyMappings => _propertyMappings;
    internal Dictionary<string, QueryKitPropertyInfo> DerivedPropertyMappings => _derivedPropertyMappings;
    internal Dictionary<string, QueryKitPropertyInfo> CustomOperationMappings => _customOperationMappings;

    public QueryKitPropertyMapping<TModel> Property<TModel>(Expression<Func<TModel, object>>? propertySelector)
    {
        var fullPath = MemberPath.Of(propertySelector);
        var propertyInfo = new QueryKitPropertyInfo
        {
            Name = fullPath,
            CanFilter = true,
            CanSort = true,
            QueryName = fullPath
        };

        _propertyMappings[fullPath] = propertyInfo;

        return new QueryKitPropertyMapping<TModel>(propertyInfo);
    }

    // The trimmer removes the operators of decimal that only a lambda uses. The lambda then throws, with or without QueryKit.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]
    public QueryKitPropertyMapping<TModel> DerivedProperty<TModel>(Expression<Func<TModel, object>>? propertySelector)
    {
        var fullPath = MemberPath.Of(propertySelector);
        
        if (propertySelector == null)
            throw new ArgumentNullException(nameof(propertySelector));
        if(propertySelector.NodeType != ExpressionType.Lambda)
            throw new ArgumentException("Property selector must be a lambda expression", nameof(propertySelector));
        
        var body = propertySelector.Body;
        
        var propertyInfo = new QueryKitPropertyInfo
        {
            Name = fullPath,
            CanFilter = true,
            CanSort = true,
            QueryName = fullPath,
            // The selector gives an object, so a number, a date, or a bool arrives inside a conversion
            DerivedExpression = body is UnaryExpression { NodeType: ExpressionType.Convert } boxed && boxed.Type == typeof(object) ? boxed.Operand : body,
            DerivedParameter = propertySelector.Parameters[0]
        };

        _derivedPropertyMappings[fullPath] = propertyInfo;

        return new QueryKitPropertyMapping<TModel>(propertyInfo);
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]
    public QueryKitCustomOperationMapping<TModel> CustomOperation<TModel>(Expression<Func<TModel, ComparisonOperator, object, bool>> operationExpression)
    {
        if (operationExpression == null)
            throw new ArgumentNullException(nameof(operationExpression));
        if (operationExpression.NodeType != ExpressionType.Lambda)
            throw new ArgumentException("Operation expression must be a lambda expression", nameof(operationExpression));

        // Create a unique name for this custom operation (will be replaced by HasQueryName)
        var operationName = $"CustomOperation_{Guid.NewGuid():N}";
        
        var propertyInfo = new QueryKitPropertyInfo
        {
            Name = operationName,
            CanFilter = true,
            CanSort = false, // Custom operations are typically not sortable
            QueryName = operationName,
            CustomOperation = ConvertToObjectExpression(operationExpression),
            CustomOperationEntityType = typeof(TModel)
        };

        _customOperationMappings[operationName] = propertyInfo;

        return new QueryKitCustomOperationMapping<TModel>(propertyInfo);
    }

    private static Expression<Func<object, ComparisonOperator, object, bool>> ConvertToObjectExpression<TModel>(
        Expression<Func<TModel, ComparisonOperator, object, bool>> typedExpression)
    {
        // Convert the typed expression to use object parameters for storage
        var entityParam = Expression.Parameter(typeof(object), "entity");
        var operatorParam = Expression.Parameter(typeof(ComparisonOperator), "op");
        var valueParam = Expression.Parameter(typeof(object), "value");

        // Cast the entity parameter to the correct type
        var castEntity = Expression.Convert(entityParam, typeof(TModel));

        // Replace parameters in the original expression body
        var visitor = new ParameterReplacerVisitor(typedExpression.Parameters[0], castEntity);
        var newBody = visitor.Visit(typedExpression.Body);

        // Replace the operator and value parameters
        visitor = new ParameterReplacerVisitor(typedExpression.Parameters[1], operatorParam);
        newBody = visitor.Visit(newBody);

        visitor = new ParameterReplacerVisitor(typedExpression.Parameters[2], valueParam);
        newBody = visitor.Visit(newBody);

        return Expression.Lambda<Func<object, ComparisonOperator, object, bool>>(
            newBody, entityParam, operatorParam, valueParam);
    }

    private class ParameterReplacerVisitor : ExpressionVisitor
    {
        private readonly ParameterExpression _oldParameter;
        private readonly Expression _newExpression;

        public ParameterReplacerVisitor(ParameterExpression oldParameter, Expression newExpression)
        {
            _oldParameter = oldParameter;
            _newExpression = newExpression;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            return node == _oldParameter ? _newExpression : base.VisitParameter(node);
        }
    }

    public QueryKitPropertyInfo? GetPropertyInfo(string? propertyName)
        => propertyName != null && _propertyMappings.TryGetValue(propertyName, out var info) ? info : null;

    /// <summary>The mapping of the longest path that these members start with.</summary>
    internal QueryKitPropertyInfo? FindNearest(ReadOnlySpan<MemberShape> members)
    {
        QueryKitPropertyInfo? nearest = null;
        var length = 0;
        foreach (var (path, info) in _propertyMappings)
        {
            if (path.Length > length && StartsWith(members, path))
            {
                nearest = info;
                length = path.Length;
            }
        }

        return nearest;
    }

    private static bool StartsWith(ReadOnlySpan<MemberShape> members, ReadOnlySpan<char> path)
    {
        foreach (var member in members)
        {
            if (!path.StartsWith(member.Name, StringComparison.Ordinal))
            {
                return false;
            }

            path = path[member.Name.Length..];
            if (path.IsEmpty)
            {
                return true;
            }

            if (path[0] != '.')
            {
                return false;
            }

            path = path[1..];
        }

        return false;
    }

    public QueryKitPropertyInfo? GetPropertyInfoByQueryName(string? queryName)
        => queryName is null ? null : FindByQueryName(_propertyMappings, queryName);

    public QueryKitPropertyInfo? GetDerivedPropertyInfoByQueryName(string? queryName)
        => queryName is null ? null : FindByQueryName(_derivedPropertyMappings, queryName);

    public QueryKitPropertyInfo? GetCustomOperationInfoByQueryName(string? queryName)
        => queryName is null ? null : FindByQueryName(_customOperationMappings, queryName);

    internal static QueryKitPropertyInfo? FindByQueryName(Dictionary<string, QueryKitPropertyInfo> mappings, ReadOnlySpan<char> queryName)
    {
        foreach (var info in mappings.Values)
        {
            if (info.QueryName is not null && queryName.Equals(info.QueryName, StringComparison.InvariantCultureIgnoreCase))
            {
                return info;
            }
        }

        return null;
    }

    public string? GetPropertyPathByQueryName(string? queryName)
        => GetPropertyInfoByQueryName(queryName)?.Name ?? null;

    public int? GetMaxDepthForProperty(string? propertyPath)
    {
        if (string.IsNullOrEmpty(propertyPath))
            return null;

        // Check if the property path is, or is under, any configured property that has MaxDepth
        foreach (var mapping in _propertyMappings.Values)
        {
            if (mapping.MaxDepth.HasValue && !string.IsNullOrEmpty(mapping.Name) &&
                (propertyPath.Equals(mapping.Name, StringComparison.OrdinalIgnoreCase) ||
                 propertyPath.StartsWith(mapping.Name + ".", StringComparison.OrdinalIgnoreCase)))
            {
                return mapping.MaxDepth;
            }
        }

        return null;
    }
}
