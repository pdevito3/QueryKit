namespace QueryKit;

using System.Linq.Expressions;
using Configuration;
using Operators;

public class QueryKitPropertyInfo
{
    public string? Name { get; set; }
    public bool CanFilter { get; set; }
    public bool CanSort { get; set; }
    public string? QueryName { get; set; }
    internal Expression? DerivedExpression { get; set; }
    internal ParameterExpression? DerivedParameter { get; set; }
    internal Expression<Func<object, ComparisonOperator, object, bool>>? CustomOperation { get; set; }
    internal Type? CustomOperationEntityType { get; set; }
    internal bool UsesConversion { get; set; }
    internal Type? ConversionTargetType { get; set; }
    internal int? MaxDepth { get; set; }
    public CaseInsensitiveMode? CaseInsensitiveComparison { get; set; }
}
