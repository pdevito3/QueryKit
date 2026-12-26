namespace QueryKit.Generated;

using System.ComponentModel;

/// <summary>
/// Names a type parameter that reaches a QueryKit call, so that a project that references this one gets metadata for its own types.
/// </summary>
/// <param name="id">
/// The documentation id of a method or a type, then "#" and the position of the type parameter. A documentation id without "#"
/// is a type that contains the type parameter, for example "Lib.Page{M:Lib.Ext.Search``1:``0}". An empty id marks an assembly that
/// the generator ran on.
/// </param>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class QueryKitCarrierAttribute(string id) : Attribute
{
    public string Id { get; } = id;
}
