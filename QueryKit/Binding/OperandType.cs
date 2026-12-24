namespace QueryKit.Binding;

using Generated;

/// <summary>The type of one side of a comparison. For a collection, <paramref name="Shape"/> is the shape of its items.</summary>
internal readonly record struct OperandType(TypeShape Shape, bool IsCollection)
{
    public static OperandType Of(TypeShape shape) => shape.Item is { } item ? new(item, true) : new(shape, false);

    public static OperandType Of(Type type)
    {
        // The type of a Select in a lambda. The generator serves the items, but not always this type itself.
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>)
            ? new(QueryKitMetadata.Of(type.GetGenericArguments()[0]), true)
            : Of(QueryKitMetadata.Of(type));
    }
}
