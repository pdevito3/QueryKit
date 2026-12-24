namespace QueryKit.Generated;

using System.ComponentModel;

/// <summary>
/// Lists the members of one generated shape for the QueryKit analyzer. The values are texts, so a trimmed app keeps no type for them.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class QueryKitShapeAttribute(string type, string members) : Attribute
{
    public string Type { get; } = type;

    public string Members { get; } = members;
}
