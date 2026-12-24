namespace QueryKit.Generated;

using System.ComponentModel;

/// <summary>
/// Names a generic method or type whose type parameter reaches a QueryKit call, so that a project that references this one
/// gets metadata for its own types. An empty id marks an assembly that the generator ran on.
/// </summary>
/// <param name="id">
/// The documentation id of the method or type. With no <paramref name="shape"/>, "#" and the position of the type parameter follow.
/// </param>
/// <param name="shape">
/// The filtered type, when it is not the type parameter itself, for example "Lib.Page`1[!!0]". "!0" is a type parameter of the
/// type and "!!0" is a type parameter of the method.
/// </param>
[EditorBrowsable(EditorBrowsableState.Never)]
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class QueryKitCarrierAttribute(string id, string? shape = null) : Attribute
{
    public string Id { get; } = id;

    public string? Shape { get; } = shape;
}
