namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;

/// <summary>A type that a path can reach from a root.</summary>
internal sealed record Described(ITypeSymbol Type, Root Root, TypeModel Model);

/// <summary>A member that has no place in the shape, with the reason. For a base type, it stands for each inherited member.</summary>
/// <param name="Fix">What the user can do. Null when no filter can use such a member, or when the member is not public.</param>
internal sealed record SkippedMember(ISymbol Member, ITypeSymbol Of, Root Root, string Reason, string? Fix);

/// <summary>Walks from the roots to every type that a path can reach, and describes each one.</summary>
internal sealed class TypeDescriber
{
    private const int MaxExtraDepth = 5;

    // C# also gives a long tuple an Item8, which is not a field but Rest.Item1.
    private static readonly string[] TupleFields = ["Item1", "Item2", "Item3", "Item4", "Item5", "Item6", "Item7", "Rest"];

    private static readonly TypeProblem NoTextConstructor = new(
        "no constructor fits", "Give it a public constructor that takes one string and sets each required member.");

    private readonly Compilation _compilation;
    private readonly CancellationToken _cancellation;
    private readonly TypeNames _names;
    private readonly ValueKindFinder _kinds;
    private readonly Queue<(ITypeSymbol Type, int MaxDepth, Root Root)> _work = new();
    private readonly Queue<(ITypeSymbol Type, int MaxDepth, Root Root)> _operatorResults = new();
    private readonly Dictionary<string, int> _depths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Described> _described = new(StringComparer.Ordinal);

    private TypeDescriber(Compilation compilation, CancellationToken cancellation)
    {
        _compilation = compilation;
        _cancellation = cancellation;
        _names = new TypeNames(compilation);
        _kinds = new ValueKindFinder(compilation, _names);
    }

    public IEnumerable<Described> Types => _described.Values;

    public List<SkippedMember> Skipped { get; } = [];

    /// <summary>The types that nest too deep, with the root of each.</summary>
    public List<(ITypeSymbol Type, Root Root)> TooDeep { get; } = [];

    public static TypeDescriber Run(Compilation compilation, IEnumerable<Root> roots, CancellationToken cancellation)
    {
        var describer = new TypeDescriber(compilation, cancellation);
        foreach (var root in roots)
        {
            describer.Add(root.Type, root.Type.Depth() + MaxExtraDepth, root);
        }

        // The first root of a type decides its reports, and a path gives stronger ones than an operator. So the paths go first.
        while (describer._work.Count + describer._operatorResults.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            if (describer._work.Count == 0)
            {
                var result = describer._operatorResults.Dequeue();
                describer.Add(result.Type, result.MaxDepth, result.Root);
                continue;
            }

            var (type, maxDepth, root) = describer._work.Dequeue();
            describer.Describe(type, maxDepth, root);
        }

        describer.TooDeep.RemoveAll(cut => describer._described.ContainsKey(describer._names.Key(cut.Type)));
        return describer;
    }

    /// <summary>False when the library has the shape, or when the type cannot have one.</summary>
    public static bool NeedsShape(ITypeSymbol type)
        => (type.NullableValue() ?? type) is { TypeKind: TypeKind.Class or TypeKind.Interface or TypeKind.Struct or TypeKind.Enum or TypeKind.Array, IsStatic: false } value
           && !ValueKindFinder.IsBuiltIn(value);

    private void Add(ITypeSymbol type, int maxDepth, Root root)
    {
        if (!NeedsShape(type) || _names.Problem(type) is not null)
        {
            return;
        }

        if (type.Depth() > maxDepth)
        {
            TooDeep.Add((type, root));
            return;
        }

        // A root that allows more depth walks the type again, because it can reach more types.
        var key = _names.Key(type);
        if (!_depths.TryGetValue(key, out var known) || known < maxDepth)
        {
            _depths[key] = maxDepth;
            _work.Enqueue((type, maxDepth, root));
        }
    }

    private void Describe(ITypeSymbol type, int maxDepth, Root root)
    {
        var key = _names.Key(type);
        var isNew = !_described.ContainsKey(key);
        var anonymous = type.AnonymousTypes().Concat(Properties(type).SelectMany(property => property.Type.AnonymousTypes()))
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default).OrderBy(other => other.Is(type) ? 0 : 1).ToArray();
        var item = type.CollectionItem() is { } one && _names.Problem(one) is null ? one : null;
        var value = type.NullableValue();
        var members = new List<MemberModel>();
        if (value is not null)
        {
            Add(value, maxDepth, root);
        }
        else
        {
            var isFramework = type.IsFramework(_compilation);
            foreach (var member in type.TypeKind == TypeKind.Enum ? [] : Members(type, isNew ? root : null))
            {
                var isShaped = !isFramework || IsEnum(Type(member));
                members.Add(Describe(type, member, isShaped, maxDepth, anonymous));
                if (isShaped)
                {
                    Add(Type(member), maxDepth, root);
                }
            }

            foreach (var inner in type is INamedTypeSymbol named && isFramework ? named.Arguments() : [])
            {
                Add(inner, maxDepth, root);
            }

            if (item is not null)
            {
                Add(item, maxDepth, root);
            }
        }

        if (!isNew)
        {
            return;
        }

        var owner = value is null && anonymous.Length == 0 ? type as INamedTypeSymbol : null;
        var operators = owner is null ? [] : _kinds.Operators(owner);
        foreach (var result in owner is null ? [] : _kinds.OperatorResults(owner))
        {
            _operatorResults.Enqueue((result, maxDepth, root with { Kind = RootKind.Mention }));
        }

        var kind = (value ?? type) is { IsValueType: true } compared ? _kinds.Of(compared, isShaped: true) : null;
        _described.Add(key, new Described(type, root, new TypeModel(
            _names.Id(type),
            key,
            _names.Of(type, anonymous),
            value is not null ? ShapeKind.Nullable : item is not null ? ShapeKind.Collection : type.IsValueType ? ShapeKind.Value : ShapeKind.Object,
            type.IsValueType,
            type.TypeKind == TypeKind.Enum,
            type.IsAnonymousType,
            (value ?? item) is { } other ? _names.Of(other, anonymous) : null,
            kind,
            TextProblem(type) is null,
            new(members),
            new(operators),
            new(type.IsValueType && value is null && anonymous.Length == 0 ? _kinds.OwnComparisons(type) : []),
            new(anonymous.Select(shape => Describe(shape, anonymous))))));
    }

    /// <param name="report">The root for the members that are left out. Null when a run before this one has them.</param>
    private IEnumerable<ISymbol> Members(ITypeSymbol type, Root? report)
    {
        type = (type as INamedTypeSymbol)?.TupleUnderlyingType ?? type;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var levels = new List<ITypeSymbol>();
        for (var level = type; level is not null && level.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType); level = level.BaseType)
        {
            levels.Add(level);
            if (report is not null && level.BaseType is IErrorTypeSymbol parent && TypeProblem.OfUnknown(parent) is { } unknown)
            {
                Skipped.Add(new SkippedMember(level, type, report, $"its base type '{parent.Name}' is {unknown.Reason}", unknown.Fix));
            }
        }

        foreach (var member in levels.SelectMany(level => level.GetMembers().OfType<IPropertySymbol>())
                     .Concat<ISymbol>(levels.SelectMany(level => level.GetMembers().OfType<IFieldSymbol>())))
        {
            if (member.IsStatic || member.DeclaredAccessibility != Accessibility.Public
                || member is IPropertySymbol { IsIndexer: true } or IPropertySymbol { GetMethod: null } or IFieldSymbol { IsFixedSizeBuffer: true }
                || type.IsTupleType && !TupleFields.Contains(member.Name))
            {
                continue;
            }

            if (Problem(member) is not { } problem)
            {
                if (seen.Add(member.Name))
                {
                    yield return member;
                }
            }
            else if (report is not null && !member.ContainingType.IsFramework(_compilation))
            {
                Skipped.Add(new SkippedMember(member, type, report, problem.Reason, problem.Fix));
            }
        }
    }

    private (string Reason, string? Fix)? Problem(ISymbol member)
        => member is IPropertySymbol { RefKind: not RefKind.None } or IFieldSymbol { RefKind: not RefKind.None } ? ("it returns a reference", null)
            : member is IPropertySymbol { GetMethod.DeclaredAccessibility: not Accessibility.Public } ? ("its getter is not public", null)
            : _names.Problem(Type(member)) is { } problem ? ($"its type is {problem.Reason}", problem.IsUnfilterable ? null : problem.Fix)
            : Type(member).CollectionItem() is { } item && _names.Problem(item) is { } hidden ? ($"its item type is {hidden.Reason}", hidden.Fix)
            : _names.Problem(member.ContainingType) is { } inherited ? ($"it comes from a base type that is {inherited.Reason}", inherited.Fix)
            : null;

    private MemberModel Describe(ITypeSymbol owner, ISymbol member, bool isShaped, int maxDepth, INamedTypeSymbol[] anonymous)
    {
        var type = Type(member);
        var value = type.NullableValue();
        var item = value is null ? type.CollectionItem() : null;
        var kind = value is not null ? MemberKind.Nullable
            : type.SpecialType == SpecialType.System_String ? MemberKind.Text
            : item is not null ? MemberKind.Collection
            : type.IsValueType ? MemberKind.Value
            : MemberKind.Object;
        return new MemberModel(
            member.Name,
            member.ContainingType.Is((owner as INamedTypeSymbol)?.TupleUnderlyingType ?? owner) ? null : _names.Of(member.ContainingType, anonymous),
            kind,
            _names.Of(type, anonymous),
            value is null ? null : _names.Of(value, anonymous),
            kind is MemberKind.Value or MemberKind.Nullable ? _kinds.Of(value ?? type, isShaped && (value ?? type).Depth() <= maxDepth) : null,
            item is null ? null : _names.Of(item, anonymous),
            type.IsReferenceType && type.NullableAnnotation != NullableAnnotation.NotAnnotated,
            member is IFieldSymbol,
            !owner.IsFramework(_compilation) && !owner.ContainingAssembly.Is(_compilation.Assembly) && NeedsShape(type));
    }

    private AnonymousModel Describe(INamedTypeSymbol shape, INamedTypeSymbol[] anonymous)
        => new(new(Properties(shape).Select(property => new AnonymousProperty(
            property.Name,
            _names.Of(property.Type, anonymous),
            new(property.Type.AnonymousTypes(isDeep: false).Select(inner => Array.FindIndex(anonymous, other => other.Is(inner))).Distinct())))));

    private static IEnumerable<IPropertySymbol> Properties(ITypeSymbol type)
        => type.IsAnonymousType ? type.GetMembers().OfType<IPropertySymbol>() : [];

    private static bool IsEnum(ITypeSymbol type) => (type.NullableValue() ?? type).TypeKind == TypeKind.Enum;

    private static ITypeSymbol Type(ISymbol member) => member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type;

    /// <summary>Null when generated code can make the type from a text. Else the reason, and what the user can do.</summary>
    public static TypeProblem? TextProblem(ITypeSymbol type)
    {
        if (type is not INamedTypeSymbol { IsAbstract: false, IsAnonymousType: false } named
            || named.InstanceConstructors.FirstOrDefault(constructor => constructor.DeclaredAccessibility == Accessibility.Public && constructor.TakesOneString()) is not { } text)
        {
            return NoTextConstructor;
        }

        // An object initializer cannot be in the template, so a constructor that leaves a required member unset is of no use.
        if (HasRequiredMember(named) && !text.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == "SetsRequiredMembersAttribute"))
        {
            return NoTextConstructor;
        }

        return named.InstanceConstructors
            .Where(constructor => constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal && constructor.TakesOneArgument())
            .SelectMany(constructor => constructor.Parameters).Select(parameter => TypeProblem.OfUnknown(parameter.Type)).OfType<TypeProblem>()
            .Select(problem => problem with { Reason = "another constructor has a parameter whose type is " + problem.Reason }).FirstOrDefault();
    }

    private static bool HasRequiredMember(INamedTypeSymbol type)
    {
        for (var level = type; level is not null; level = level.BaseType)
        {
            if (level.GetMembers().Any(member => member is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }))
            {
                return true;
            }
        }

        return false;
    }
}
