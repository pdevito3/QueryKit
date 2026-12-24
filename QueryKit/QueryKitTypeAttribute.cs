namespace QueryKit;

/// <summary>
/// Asks the QueryKit source generator for the metadata of a type that no QueryKit call in the project's own source names.
/// </summary>
/// <example><c>[assembly: QueryKitType(typeof(Order))]</c></example>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class QueryKitTypeAttribute(Type type) : Attribute
{
    public Type Type { get; } = type;
}
