namespace QueryKit.Generator;

using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>Why generated code cannot name a type, as the end of "it is ...", and what the user can do.</summary>
internal sealed record TypeProblem(string Reason, string Fix = "Make it internal or public.")
{
    /// <summary>The type belongs to another assembly, which does not show it.</summary>
    public bool IsHidden { get; init; }

    /// <summary>The user corrects it in this project, also for a type of another assembly.</summary>
    public bool LacksReference { get; init; }

    /// <summary>No filter can compare such a type, with or without generated code.</summary>
    public bool IsUnfilterable { get; init; }

    /// <summary>Null when the compiler knows each type in <paramref name="type"/>.</summary>
    /// <param name="isPart">The reason is for a type that needs <paramref name="type"/>, such as the type that inherits it.</param>
    public static TypeProblem? OfUnknown(ITypeSymbol type, bool isPart = false) => type.Unknown() is not { } unknown ? null
        : unknown.ContainingAssembly is not { } assembly ? new TypeProblem("unknown")
        : new TypeProblem(
            (isPart ? $"built on '{unknown.Name}' from the assembly '" : "in the assembly '") + assembly.Name + "', which this project does not reference",
            $"Add a reference to '{assembly.Name}'.") { LacksReference = true };
}

/// <summary>Writes the names of types, and says which types generated code cannot name.</summary>
internal sealed class TypeNames(Compilation compilation)
{
    private const string Nested = "nested in a type that is ";
    private const string UseOwnType = "Filter a type of your own that has the members you need.";

    private readonly Dictionary<ISymbol, TypeProblem?> _problems = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// The type as generated code writes it. The type parameter <c>A0</c> takes the place of the first type in <paramref name="anonymous"/>.
    /// </summary>
    public string Of(ITypeSymbol type, IReadOnlyList<INamedTypeSymbol>? anonymous = null) => Write(new StringBuilder(), type, anonymous, true).ToString();

    /// <summary>The type as a text for the attribute that the analyzer reads, such as <c>Shop.Page&lt;Shop.Order&gt;</c>.</summary>
    public string Key(ITypeSymbol type) => Write(new StringBuilder(), type, null, false).ToString();

    /// <summary>A name for the class that generated code writes for the type. It depends on the type alone.</summary>
    public string Id(ITypeSymbol type)
    {
        var key = Key(type);
        var hash = 14695981039346656037UL;
        foreach (var c in key)
        {
            hash = unchecked((hash ^ c) * 1099511628211UL);
        }

        var name = type is IArrayTypeSymbol ? "Array" : type.IsAnonymousType ? "Anonymous" : type.Name;
        return $"{name}_{hash:x16}";
    }

    /// <summary>Why generated code cannot name the type. Null when it can.</summary>
    public TypeProblem? Problem(ITypeSymbol type)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                return Problem(array.ElementType);
            case IDynamicTypeSymbol or ITypeParameterSymbol:
                return null;
            case IPointerTypeSymbol or IFunctionPointerTypeSymbol:
                return new TypeProblem("a pointer", UseOwnType) { IsUnfilterable = true };
            case INamedTypeSymbol { IsRefLikeType: true }:
                return new TypeProblem("a ref struct", UseOwnType) { IsUnfilterable = true };
            case INamedTypeSymbol { IsAnonymousType: true } anonymous:
                return anonymous.GetMembers().OfType<IPropertySymbol>().Select(property => Problem(property.Type)).FirstOrDefault(problem => problem is not null);
            case INamedTypeSymbol named and not IErrorTypeSymbol:
                if (!_problems.TryGetValue(named.OriginalDefinition, out var problem))
                {
                    _problems.Add(named.OriginalDefinition, problem = OfDefinition(named.OriginalDefinition));
                }

                return problem ?? named.Arguments().Select(Problem).FirstOrDefault(inner => inner is not null)
                    ?? Needed(named).Select(needed => TypeProblem.OfUnknown(needed, isPart: true)).FirstOrDefault(missing => missing is not null);
            default:
                return TypeProblem.OfUnknown(type);
        }
    }

    // C# must know these types to check a type argument. The generated shape is generic, and it has a constraint for a collection.
    private static IEnumerable<ITypeSymbol> Needed(INamedTypeSymbol type)
    {
        var parents = type.TypeKind == TypeKind.Interface || type.CollectionItem() is not null ? Parents(type) : [];
        var constraints = type.TypeParameters.Zip(type.TypeArguments, (parameter, argument) => parameter.ConstraintTypes
            .Concat(parameter.ConstraintTypes.Any(constraint => constraint.TypeKind != TypeKind.Class) ? Parents(argument) : []));
        return parents.Concat(constraints.SelectMany(types => types)).Concat(type.ContainingType is { } outer ? Needed(outer) : []);
    }

    private static IEnumerable<ITypeSymbol> Parents(ITypeSymbol type) => type.BaseTypes().Concat(type.AllInterfaces);

    private TypeProblem? OfDefinition(INamedTypeSymbol type)
    {
        if (type.ContainingType is { } outer && OfDefinition(outer.OriginalDefinition) is { } problem)
        {
            return problem.Reason.StartsWith(Nested, StringComparison.Ordinal) ? problem : problem with { Reason = Nested + problem.Reason };
        }

        if (type.IsFileLocal)
        {
            return new TypeProblem("a file type");
        }

        if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
        {
            var reason = type.DeclaredAccessibility switch
            {
                Accessibility.Private => "private",
                Accessibility.Protected or Accessibility.ProtectedAndInternal => "protected",
                _ => "internal to another assembly"
            };
            return type.ContainingAssembly.Is(compilation.Assembly)
                ? new TypeProblem(reason)
                : new TypeProblem(reason, "Make it public, or make it internal and use InternalsVisibleTo.") { IsHidden = true };
        }

        // Generated code must not name a reflection type, and no filter compares one.
        if (type.ContainingNamespace.IsIn("System.Reflection"))
        {
            return new TypeProblem("a reflection type", UseOwnType);
        }

        if (type.TypeKind == TypeKind.Interface && HasStaticAbstractMember(type))
        {
            return new TypeProblem("an interface with a static abstract member, and C# allows no such type argument", UseOwnType);
        }

        // The first lookup is fast, and it finds nothing when two assemblies have the name.
        var twin = type.ContainingAssembly.Is(compilation.Assembly) || compilation.GetTypeByMetadataName(MetadataName(type)).Is(type) ? null
            : compilation.GetTypesByMetadataName(MetadataName(type)).FirstOrDefault(other => !other.Is(type) && HidesName(other));

        // Generated code starts each name with global::
        if (!IsInGlobal(type))
        {
            return twin is null
                ? new TypeProblem("in an assembly that has only an extern alias", $"Add the alias 'global' to the reference: Aliases=\"global,{string.Join(",", Aliases(type.ContainingAssembly))}\".")
                : new TypeProblem("in an assembly that has only an extern alias, and another assembly has a type with this name", "Give one of the two another name.");
        }

        return twin is null ? null
            : twin.ContainingAssembly.Is(compilation.Assembly) ? new TypeProblem("also declared in this project", "Remove it from this project, or give one of the two another name.")
            : new TypeProblem("in more than one referenced assembly", "Give the reference to the other assembly an extern alias.");
    }

    // MSBuild gives each alias a reference of its own, and the compiler gives back only one of them for an assembly.
    private bool IsInGlobal(INamedTypeSymbol type)
    {
        var outer = type;
        while (outer.ContainingType is { } container)
        {
            outer = container;
        }

        return compilation.GetCompilationNamespace(outer.ContainingNamespace)?.GetTypeMembers(outer.Name, outer.Arity).Any(other => other.Is(outer.OriginalDefinition)) == true;
    }

    private IEnumerable<string> Aliases(IAssemblySymbol assembly)
        => compilation.GetMetadataReference(assembly) is not PortableExecutableReference known ? []
            : compilation.References.OfType<PortableExecutableReference>()
                .Where(reference => reference.GetMetadataId() == known.GetMetadataId() || (known.FilePath is { } path && reference.FilePath == path))
                .SelectMany(reference => reference.Properties.Aliases).Distinct();

    private bool HidesName(INamedTypeSymbol other)
        => compilation.IsSymbolAccessibleWithin(other, compilation.Assembly) && IsInGlobal(other);

    private static bool HasStaticAbstractMember(INamedTypeSymbol type)
    {
        var members = type.AllInterfaces.Add(type).SelectMany(level => level.GetMembers()).Where(member => member.IsStatic).ToArray();
        return members.Any(member => member.IsAbstract && !members.Any(other => IsBodyOf(other, member)));
    }

    private static bool IsBodyOf(ISymbol other, ISymbol member) => other switch
    {
        IMethodSymbol method => method.ExplicitInterfaceImplementations.Any(method => method.Is(member)),
        IPropertySymbol property => property.ExplicitInterfaceImplementations.Any(property => property.Is(member)),
        _ => false
    };

    private static string MetadataName(INamedTypeSymbol type)
        => type.ContainingType is { } outer ? MetadataName(outer) + "+" + type.MetadataName
            : WriteNamespace(new StringBuilder(), type.ContainingNamespace, isCode: false).Append(type.MetadataName).ToString();

    private static StringBuilder Write(StringBuilder text, ITypeSymbol type, IReadOnlyList<INamedTypeSymbol>? anonymous, bool isCode)
    {
        switch (type)
        {
            case IDynamicTypeSymbol:
                return text.Append("object");
            case IArrayTypeSymbol:
                // C# writes the outer rank first: int[][,] is an array of int[,].
                var ranks = new StringBuilder();
                var element = type;
                for (; element is IArrayTypeSymbol array; element = array.ElementType)
                {
                    ranks.Append('[').Append(',', array.Rank - 1).Append(']');
                }

                return Write(text, element, anonymous, isCode).Append(ranks);
            case INamedTypeSymbol { IsAnonymousType: true } shape when anonymous is not null:
                return text.Append('A').Append(anonymous.TakeWhile(other => !other.Is(shape)).Count());
            case INamedTypeSymbol { IsAnonymousType: true } shape:
                text.Append("new { ");
                foreach (var property in shape.GetMembers().OfType<IPropertySymbol>())
                {
                    Write(text, property.Type, anonymous, isCode).Append(' ').Append(property.Name).Append("; ");
                }

                return text.Append('}');
            case { SpecialType: not SpecialType.None } when Keyword(type) is { } keyword:
                return text.Append(keyword);
        }

        var named = ((INamedTypeSymbol)type).TupleUnderlyingType ?? (INamedTypeSymbol)type;
        if (named.ContainingType is { } outer)
        {
            Write(text, outer, anonymous, isCode).Append('.');
        }
        else
        {
            text.Append(isCode ? "global::" : "");
            WriteNamespace(text, named.ContainingNamespace, isCode);
        }

        text.Append(isCode ? Escape(named.Name) : named.Name);
        for (var i = 0; i < named.TypeArguments.Length; i++)
        {
            text.Append(i == 0 ? "<" : ", ");
            Write(text, named.TypeArguments[i], anonymous, isCode);
        }

        return named.TypeArguments.Length == 0 ? text : text.Append('>');
    }

    private static StringBuilder WriteNamespace(StringBuilder text, INamespaceSymbol? space, bool isCode)
        => space is { IsGlobalNamespace: false }
            ? WriteNamespace(text, space.ContainingNamespace, isCode).Append(isCode ? Escape(space.Name) : space.Name).Append('.')
            : text;

    private static string? Keyword(ITypeSymbol type)
        => type.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) is var name && SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? name : null;

    public static string Escape(string name)
        => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
}
