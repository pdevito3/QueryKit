namespace QueryKit.Generated;

using System.ComponentModel;

// A generated struct implements one of these for each member. A static method on a struct type argument is a direct call,
// and the row is an object because the runtime shares one slower body between all reference type arguments.

[EditorBrowsable(EditorBrowsableState.Never)]
public interface IValueGet<V> where V : struct
{
    static abstract V Get(object row);
}

[EditorBrowsable(EditorBrowsableState.Never)]
public interface INullableGet<V> where V : struct
{
    static abstract V? Get(object row);
}

[EditorBrowsable(EditorBrowsableState.Never)]
public interface IObjectGet
{
    static abstract object? Get(object row);
}

/// <summary>Reads a member of a struct by reference, so the struct is not boxed. <typeparamref name="TOwner"/> can be a <c>Nullable</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IInnerGet<TOwner, V>
{
    static abstract V Get(in TOwner owner);
}
