namespace QueryKit.Binding;

using System.Linq.Expressions;
using Configuration;
using Exceptions;
using Generated;
using Syntax;

/// <summary>One property of a sort: the members on the way to it, or the lambda of a derived property.</summary>
internal readonly struct BoundSort
{
    public required bool IsAscending { get; init; }

    public MemberShape[]? Members { get; init; }

    public QueryKitPropertyInfo? Derived { get; init; }

    public TypeShape Shape => Members is [.., var last] ? last.Shape : QueryKitMetadata.Of(Derived!.DerivedExpression!.Type);
}

/// <summary>Reads a sort and resolves its names.</summary>
internal static class SortBinder
{
    /// <exception cref="QueryKitException">The sort is not valid for the type of the row.</exception>
    public static List<BoundSort> Bind(ReadOnlySpan<char> text, TypeShape row, IQueryKitConfiguration? config)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            var sorts = new List<BoundSort>();
            var paths = new PathBinder(row, config);
            for (var i = SortReader.Read(text, ref nodes); i >= 0; i = nodes[i].Next)
            {
                if (Bind(nodes[i].Text.In(text), (nodes[i].Flags & NodeFlags.Descending) == 0, paths, row, config) is { } sort)
                {
                    sorts.Add(sort);
                }
            }

            return sorts;
        }
        finally
        {
            nodes.Dispose();
        }
    }

    // Returns null for a property that cannot be sorted
    private static BoundSort? Bind(ReadOnlySpan<char> name, bool isAscending, in PathBinder paths, TypeShape row, IQueryKitConfiguration? config)
    {
        var property = paths.Resolve(name);

        // A sort finds a member such as Tags.Count with its own lookup, so only the allow list refuses an unknown name. A custom
        // operation has no order, and the lookup would sort an unlisted member with the same name.
        if (config is IQueryKitAllowList { UseAllowList: true } && property.Kind is PropertyKind.Unknown or PropertyKind.CustomOperation)
        {
            throw new SortParsingException(name.ToString());
        }

        if (property.Kind != PropertyKind.CustomOperation && !property.CanSort)
        {
            return Ignore(name, config);
        }

        var sort = config?.PropertyMappings is { } mappings
            && QueryKitPropertyMappings.FindByQueryName(mappings.DerivedPropertyMappings, name) is { DerivedExpression: not null } derived
                ? new BoundSort { IsAscending = isAscending, Derived = derived }
                : new BoundSort { IsAscending = isAscending, Members = Find(name, property, row, config) };

        // The path binder does not know a member such as Tags.Count, so it found no mapping for it
        if (property.Kind is PropertyKind.Unknown or PropertyKind.CustomOperation
            && config?.PropertyMappings?.FindNearest(sort.Members) is { CanSort: false })
        {
            return Ignore(name, config);
        }

        // A byte[] is one binary value, for example a SQL Server rowversion, so a database can sort it
        return sort.Shape is { Item: not null } shape && shape.Type != typeof(byte[])
            ? throw SortParsingException.ForCollection(name.ToString())
            : sort;
    }

    private static BoundSort? Ignore(ReadOnlySpan<char> name, IQueryKitConfiguration? config)
        => config is IQueryKitFilterBehavior { IgnoredClauseBehavior: IgnoredClauseBehavior.Throw }
            ? throw PreventedPropertyException.ForSort(name.ToString())
            : null;

    private static MemberShape[] Find(ReadOnlySpan<char> name, in BoundProperty property, TypeShape row, IQueryKitConfiguration? config)
    {
        ReadOnlySpan<char> path = property.Kind == PropertyKind.Member ? property.MemberPath : null;
        if (path.IsEmpty)
        {
            path = config?.GetPropertyPathByQueryName(name.ToString()) ?? name;
        }

        if (config is not null && path.Contains('.'))
        {
            config.ValidatePropertyDepth(path.ToString());
        }

        var members = new MemberShape[path.Count('.') + 1];
        var count = 0;
        foreach (var range in path.Split('.'))
        {
            var member = row.Find(path[range]);
            if (member is null or { IsField: true })
            {
                throw new SortParsingException(name.ToString());
            }

            members[count++] = member;
            row = member.Shape;
        }

        return members;
    }
}
