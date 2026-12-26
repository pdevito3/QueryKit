using System.Collections;
using System.Collections.Immutable;

namespace QueryKit.Generator
{
    // The generator compares these records between two runs, and an equal record keeps its output. They hold no Roslyn symbol.

    /// <summary>Everything that the generator writes for one project.</summary>
    internal sealed record Plan(
        string Assembly,
        EquatableArray<TypeModel> Types,
        EquatableArray<string> Carriers,
        EquatableArray<SoundsLikeModel> SoundsLike,
        EquatableArray<string> Sources);

    internal enum ShapeKind
    {
        Object,
        Value,
        Nullable,
        Collection
    }

    /// <param name="Id">The name of the generated class.</param>
    /// <param name="Key">The type as a text, for the analyzer.</param>
    /// <param name="Name">The type as generated code writes it.</param>
    /// <param name="Item">The item type of a collection, or the value type of a <c>V?</c>.</param>
    /// <param name="Kind">The value kind, when the type is a value.</param>
    /// <param name="Comparisons">The comparison operators that a struct declares. They make the type's own value kind.</param>
    /// <param name="Anonymous">The anonymous types in <paramref name="Name"/> and in the members. <c>A0</c> stands for the first one.</param>
    internal sealed record TypeModel(
        string Id,
        string Key,
        string Name,
        ShapeKind Shape,
        bool IsStruct,
        bool IsEnum,
        bool IsAnonymous,
        string? Item,
        string? Kind,
        bool HasTextConstructor,
        EquatableArray<MemberModel> Members,
        EquatableArray<OperatorModel> Operators,
        EquatableArray<string> Comparisons,
        EquatableArray<AnonymousModel> Anonymous);

    internal enum MemberKind
    {
        Value,
        Nullable,
        Text,
        Object,
        Collection
    }

    /// <param name="Owner">The base type that declares the member, when it is inherited.</param>
    /// <param name="Value">The value type, without the question mark.</param>
    /// <param name="IsOptional">The type of the member comes from another assembly than the project, and can be missing at run time.</param>
    internal sealed record MemberModel(
        string Name,
        string? Owner,
        MemberKind Member,
        string Type,
        string? Value,
        string? Kind,
        string? Item,
        bool AllowsNull,
        bool IsField,
        bool IsOptional);

    internal sealed record OperatorModel(string Expression, string Symbol, string Left, string Right, string Result);

    internal sealed record SoundsLikeModel(string Context, string Result);

    internal sealed record AnonymousModel(EquatableArray<AnonymousProperty> Properties);

    /// <param name="Uses">The positions of the anonymous types in <paramref name="Type"/>.</param>
    internal sealed record AnonymousProperty(string Name, string Type, EquatableArray<int> Uses);

    /// <summary>An array that compares its items.</summary>
    internal readonly struct EquatableArray<T>(IEnumerable<T> items) : IEquatable<EquatableArray<T>>, IEnumerable<T>
        where T : IEquatable<T>
    {
        private readonly ImmutableArray<T> _items = [.. items];

        public ImmutableArray<T> Items => _items.IsDefault ? [] : _items;

        public int Count => Items.Length;

        public bool Equals(EquatableArray<T> other) => Items.SequenceEqual(other.Items);

        public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

        public override int GetHashCode()
        {
            var hash = 17;
            foreach (var item in Items)
            {
                hash = unchecked(hash * 31 + item.GetHashCode());
            }

            return hash;
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)Items).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}

namespace System.Runtime.CompilerServices
{
    // The compiler needs this type for records, and netstandard2.0 does not have it.
    internal static class IsExternalInit;
}
