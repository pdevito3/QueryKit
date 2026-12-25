namespace QueryKit.Generator;

using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>Why generated code cannot name a type, as the end of "it is ...", and what the user can do.</summary>
internal sealed record TypeProblem(string Reason, string Fix = "Make it internal or public.")
{
    /// <summary>The type belongs to another assembly, which does not show it.</summary>
    public bool IsHidden { get; init; }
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
                return new TypeProblem("a pointer", UseOwnType);
            case INamedTypeSymbol { IsRefLikeType: true }:
                return new TypeProblem("a ref struct", UseOwnType);
            case INamedTypeSymbol { IsAnonymousType: true } anonymous:
                return anonymous.GetMembers().OfType<IPropertySymbol>().Select(property => Problem(property.Type)).FirstOrDefault(problem => problem is not null);
            case INamedTypeSymbol named and not IErrorTypeSymbol:
                if (!_problems.TryGetValue(named.OriginalDefinition, out var problem))
                {
                    _problems.Add(named.OriginalDefinition, problem = OfDefinition(named.OriginalDefinition));
                }

                return problem ?? named.Arguments().Select(Problem).FirstOrDefault(inner => inner is not null);
            default:
                return new TypeProblem("unknown", UseOwnType);
        }
    }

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

        // Generated code starts each name with global::
        if (compilation.GetMetadataReference(type.ContainingAssembly)?.Properties.Aliases is { IsEmpty: false } aliases && !aliases.Contains("global"))
        {
            return new TypeProblem("in an assembly that has only an extern alias", $"Add the alias 'global' to the reference: Aliases=\"global,{string.Join(",", aliases)}\".");
        }

        return type.ContainingAssembly.Is(compilation.Assembly) || compilation.GetTypeByMetadataName(MetadataName(type)).Is(type)
            ? null
            : new TypeProblem("in more than one referenced assembly", UseOwnType);
    }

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
            : type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() + "." + type.MetadataName
            : type.MetadataName;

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

    private static void WriteNamespace(StringBuilder text, INamespaceSymbol? space, bool isCode)
    {
        if (space is { IsGlobalNamespace: false })
        {
            WriteNamespace(text, space.ContainingNamespace, isCode);
            text.Append(isCode ? Escape(space.Name) : space.Name).Append('.');
        }
    }

    private static string? Keyword(ITypeSymbol type)
        => type.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) is var name && SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? name : null;

    public static string Escape(string name)
        => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
}
