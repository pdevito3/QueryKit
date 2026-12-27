namespace QueryKit.Binding;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Configuration;
using Exceptions;
using Generated;

internal enum PropertyKind : byte
{
    Member,
    Derived,
    CustomOperation,
    Unknown
}

/// <summary>A name of a filter or a sort, resolved against the type of the row and the configuration.</summary>
internal readonly struct BoundProperty(BoundPath? path = null)
{
    public required PropertyKind Kind { get; init; }

    /// <summary>Set for a member and for a derived property.</summary>
    public BoundPath Path { get; } = path!;

    /// <summary>The names of the members joined with '.'. Null when there is no configuration that needs it.</summary>
    public string? MemberPath { get; init; }

    public QueryKitPropertyInfo? Mapping { get; init; }

    /// <summary>For a member with no mapping of its own, the nearest mapping on the path to it. It decides only if the member is prevented.</summary>
    public QueryKitPropertyInfo? NearestMapping { get; init; }

    /// <summary>A derived property with the name of this member. The name finds the member, so the derived property can only close it.</summary>
    public QueryKitPropertyInfo? SameNameDerived { get; init; }

    /// <summary>When the name is not a member, the first part of it that is not one, as the caller wrote it.</summary>
    public string? UnknownSegment { get; init; }

    public bool CanFilter => (Mapping ?? NearestMapping) is not { CanFilter: false } && SameNameDerived is not { CanFilter: false };

    public bool CanSort => (Mapping ?? NearestMapping) is not { CanSort: false } && SameNameDerived is not { CanSort: false };
}

/// <summary>Resolves every name of a filter or a sort in the same way.</summary>
internal readonly struct PathBinder(TypeShape row, IQueryKitConfiguration? config)
{
    private readonly QueryKitPropertyMappings? _mappings = config?.PropertyMappings;

    private bool UsesAllowList => config is IQueryKitAllowList { UseAllowList: true };

    /// <summary>Resolves a name where a query name is valid.</summary>
    public BoundProperty Resolve(ReadOnlySpan<char> name)
        => config is null
            ? ResolveMember(name)
            : Resolve(name, _mappings is null ? null : QueryKitPropertyMappings.FindByQueryName(_mappings.PropertyMappings, name)?.Name);

    /// <summary>Resolves a name on the right side of a comparison, where the query name of a property is not valid.</summary>
    public BoundProperty ResolveOnRight(ReadOnlySpan<char> name) => Resolve(name, null);

    /// <summary>Finds a property of the row itself. A sort and one word on the right side do not read a field.</summary>
    public bool IsProperty(ReadOnlySpan<char> name) => row.Find(name) is { IsField: false };

    /// <summary>The mapping that decides how text operators change the case.</summary>
    public CaseInsensitiveMode CaseMode(string? memberPath)
    {
        var info = memberPath is null || _mappings is null
            ? null
            : _mappings.GetPropertyInfo(memberPath) ?? _mappings.GetPropertyInfoByQueryName(memberPath);
        return info?.CaseInsensitiveComparison ?? config?.CaseInsensitiveComparison ?? CaseInsensitiveMode.Lower;
    }

    /// <summary>
    /// A member of a type with <c>HasConversion</c> is not in the database, so a clause on it compares the property with the conversion.
    /// </summary>
    public BoundProperty InsideConversion(in BoundProperty property)
    {
        if (_mappings is null || property.MemberPath is not { } path || property.Path.ReadsItems
            || property.Mapping?.UsesConversion == true
            || path.LastIndexOf('.') is var end && end < 0
            || _mappings.GetPropertyInfo(path[..end]) is not { UsesConversion: true } mapping)
        {
            return property;
        }

        return new BoundProperty(property.Path.Parent) { Kind = property.Kind, MemberPath = path[..end], Mapping = mapping };
    }

    private BoundProperty ResolveMember(ReadOnlySpan<char> name)
        => TryResolveMembers(name, out var members, out var unknownSegment)
            ? new BoundProperty(members) { Kind = PropertyKind.Member }
            : new BoundProperty { Kind = PropertyKind.Unknown, UnknownSegment = unknownSegment };

    private BoundProperty Resolve(ReadOnlySpan<char> name, string? mappedPath)
    {
        var path = mappedPath ?? name;
        if (config is not null && path.Contains('.'))
        {
            config.ValidatePropertyDepth(path.ToString());
        }

        if (TryResolveMembers(path, out var members, out var unknownSegment))
        {
            var memberPath = _mappings is null && !UsesAllowList ? null : members.ToString();
            var mapping = _mappings?.GetPropertyInfo(memberPath);
            if (mapping is not null || !UsesAllowList)
            {
                return new BoundProperty(members)
                {
                    Kind = PropertyKind.Member,
                    MemberPath = memberPath,
                    Mapping = mapping,
                    NearestMapping = mapping is null ? _mappings?.FindNearest(members.Parents) : null,
                    SameNameDerived = _mappings is null ? null : QueryKitPropertyMappings.FindByQueryName(_mappings.DerivedPropertyMappings, name)
                };
            }

            unknownSegment = name.ToString();
        }

        if (_mappings is not null)
        {
            if (QueryKitPropertyMappings.FindByQueryName(_mappings.CustomOperationMappings, name) is { CustomOperation: not null } operation)
            {
                return new BoundProperty { Kind = PropertyKind.CustomOperation, Mapping = operation, UnknownSegment = unknownSegment };
            }

            if (QueryKitPropertyMappings.FindByQueryName(_mappings.DerivedPropertyMappings, name) is { DerivedExpression: { } body } derived)
            {
                return new BoundProperty(new BoundPath(body, derived.DerivedParameter!))
                {
                    Kind = PropertyKind.Derived,
                    MemberPath = body is MemberExpression ? derived.Name : null,
                    Mapping = derived,
                    UnknownSegment = unknownSegment
                };
            }
        }

        return new BoundProperty { Kind = PropertyKind.Unknown, UnknownSegment = unknownSegment };
    }

    // The name of a member of a collection is a name of its items.
    private bool TryResolveMembers(ReadOnlySpan<char> path, [NotNullWhen(true)] out BoundPath? members, out string? unknownSegment)
    {
        members = null;
        unknownSegment = null;
        MemberShape[]? parents = null;
        var shape = row;
        for (var depth = 0; ; depth++)
        {
            var isNested = shape.Item?.Item is not null;
            shape = OperandType.LastItem(shape);
            var end = path.IndexOf('.');
            var segment = end < 0 ? path : path[..end];
            if (shape.Find(segment) is not { } member)
            {
                unknownSegment = segment.ToString();
                return false;
            }

            if (isNested)
            {
                throw new ParsingException(new InvalidOperationException($"QueryKit cannot read '{member.Name}' in a collection of collections."));
            }

            if (end < 0)
            {
                members = parents is null ? member.Path : new BoundPath(parents, member);
                return true;
            }

            parents ??= new MemberShape[path.Count('.')];
            parents[depth] = member;
            shape = member.Shape;
            path = path[(end + 1)..];
        }
    }
}
