namespace QueryKit.Binding;

using Exceptions;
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

    /// <summary>The type of the side when an operator compares the texts of its Guids.</summary>
    public OperandType WithText(bool asText) => asText ? this with { Shape = QueryKitMetadata.Of<string>() } : this;

    /// <summary>The items of a collection of collections. A type that is not a collection gives itself.</summary>
    /// <exception cref="QueryKitParsingException">The type is a collection of itself, as a JToken of Newtonsoft.Json is.</exception>
    public static TypeShape LastItem(TypeShape shape)
    {
        const int maxCollections = 100;
        var last = shape;
        for (var i = 0; last.Item is { } item; i++)
        {
            last = i < maxCollections ? item
                : throw new QueryKitParsingException($"The type '{shape.Type}' is a collection of itself, so QueryKit cannot read a member of its items.");
        }

        return last;
    }
}
