namespace QueryKit.Generator;

using System.Globalization;
using Microsoft.CodeAnalysis;

/// <summary>
/// Says that a use of <paramref name="Trigger"/> filters <paramref name="Pattern"/>. The type parameters of the pattern get their
/// types from the use. For <c>Page&lt;T&gt; Search&lt;T&gt;(...)</c>, a trigger is the method <c>Search&lt;T&gt;</c>.
/// </summary>
/// <param name="Names">The names that a use of the trigger has in the source.</param>
internal sealed record Carrier(ISymbol Trigger, ITypeSymbol Pattern, IReadOnlyList<string> Names);

/// <summary>Finds the methods and types whose type parameters reach a QueryKit call.</summary>
internal sealed class Carriers(Compilation compilation)
{
    private const string AttributeName = "QueryKit.Generated.QueryKitCarrierAttribute";

    /// <summary>Every use that gives a type to the type parameters of <paramref name="pattern"/>.</summary>
    public IEnumerable<Carrier> Of(ITypeSymbol pattern)
    {
        var owners = Owners(pattern);
        return owners.Where(owner => !owners.Any(other => IsInside(other, owner))).SelectMany(owner => owner switch
        {
            INamedTypeSymbol { IsExtension: true } block => OfBlock(block, pattern),
            INamedTypeSymbol type => OfType(type, pattern),
            IMethodSymbol method => OfMethod(method, pattern),
            _ => []
        });
    }

    private static ISymbol[] Owners(ITypeSymbol pattern)
        => [.. pattern.Variables().Select(variable => variable.ContainingSymbol).Distinct<ISymbol>(SymbolEqualityComparer.Default)];

    private static bool IsInside(ISymbol symbol, ISymbol container)
    {
        for (var outer = symbol.ContainingSymbol; outer is not null; outer = outer.ContainingSymbol)
        {
            if (outer.Is(container))
            {
                return true;
            }
        }

        return false;
    }

    // A caller can name the type itself, or a base type or an interface that the type gives its type parameter to. For
    // Handler<T> : IHandler<ListQuery<T>, Page<T>>, a caller often names ListQuery<Order> only.
    private IEnumerable<Carrier> OfType(INamedTypeSymbol type, ITypeSymbol pattern)
    {
        yield return Named(type, pattern);
        for (var parent = type.BaseType; parent is not null; parent = parent.BaseType)
        {
            foreach (var carrier in Mentions(parent))
            {
                yield return carrier;
            }
        }

        foreach (var carrier in type.AllInterfaces.SelectMany(Mentions))
        {
            yield return carrier;
        }

        IEnumerable<Carrier> Mentions(ITypeSymbol mention)
        {
            if (mention is not INamedTypeSymbol { IsGenericType: true } generic)
            {
                return [];
            }

            var inner = generic.TypeArguments.SelectMany(Mentions);
            return !generic.IsFramework(compilation) && generic.Variables().Any(variable => pattern.Variables().Contains(variable, SymbolEqualityComparer.Default))
                ? inner.Prepend(Named(generic, pattern))
                : inner;
        }
    }

    private IEnumerable<Carrier> OfMethod(IMethodSymbol method, ITypeSymbol pattern)
    {
        yield return Named(method, pattern);
        for (var parent = method.OverriddenMethod; parent is not null && !IsFramework(parent); parent = parent.OverriddenMethod)
        {
            yield return Named(parent.Construct([.. method.TypeParameters]), pattern);
        }

        var type = method.ContainingType;
        foreach (var member in type.AllInterfaces.SelectMany(i => i.GetMembers()).OfType<IMethodSymbol>())
        {
            if (member.Arity == method.Arity && !IsFramework(member) && method.Is(type.FindImplementationForInterfaceMember(member)))
            {
                yield return Named(member.Construct([.. method.TypeParameters]), pattern);
            }
        }

        if (type.IsExtension)
        {
            if (method.AssociatedExtensionImplementation is { } implementation)
            {
                yield return ToStaticForm(type, method, implementation.OriginalDefinition, pattern);
            }

            yield break;
        }

        // A referenced library exports the static form of an extension method. A use of it names the member of the block.
        foreach (var block in type.GetTypeMembers().Where(member => member.IsExtension))
        {
            foreach (var (member, body) in Bodies(block))
            {
                if (method.Is(body.AssociatedExtensionImplementation?.OriginalDefinition))
                {
                    var parameters = block.TypeParameters.Concat(body.TypeParameters);
                    var inBlock = Rename(pattern, method.TypeParameters, parameters);
                    ISymbol trigger = Owners(inBlock).Any(owner => owner.Is(body)) ? body : block;
                    yield return new Carrier(trigger, inBlock, [member.Name]);
                }
            }
        }
    }

    private bool IsFramework(IMethodSymbol method) => method.ContainingType.IsFramework(compilation);

    // C# 14: a use names a member of the block, and a use of the static form names the method that the compiler makes from it.
    private IEnumerable<Carrier> OfBlock(INamedTypeSymbol block, ITypeSymbol pattern)
    {
        var bodies = Bodies(block).ToArray();
        yield return new Carrier(block, pattern, [.. bodies.Select(body => body.Member.Name).Distinct()]);
        foreach (var (_, body) in bodies)
        {
            if (body.AssociatedExtensionImplementation is { } implementation)
            {
                yield return ToStaticForm(block, body, implementation.OriginalDefinition, pattern);
            }
        }
    }

    private Carrier ToStaticForm(INamedTypeSymbol block, IMethodSymbol body, IMethodSymbol implementation, ITypeSymbol pattern)
        => Named(implementation, Rename(pattern, block.TypeParameters.Concat(body.TypeParameters), implementation.TypeParameters));

    private static IEnumerable<(ISymbol Member, IMethodSymbol Body)> Bodies(INamedTypeSymbol block)
        => block.GetMembers().OfType<IMethodSymbol>().Select(method => (method.AssociatedSymbol ?? method, method));

    private ITypeSymbol Rename(ITypeSymbol pattern, IEnumerable<ITypeParameterSymbol> from, IEnumerable<ITypeParameterSymbol> to)
    {
        var map = new Dictionary<ITypeParameterSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var (old, renamed) in from.Zip(to, (old, renamed) => (old, renamed)))
        {
            map.Add(old, renamed);
        }

        return pattern.With(map, compilation);
    }

    // An attribute drops the end of its type's name.
    private static Carrier Named(ISymbol trigger, ITypeSymbol pattern)
        => new(trigger, pattern, trigger is INamedTypeSymbol && trigger.Name.EndsWith("Attribute", StringComparison.Ordinal)
            ? [trigger.Name, trigger.Name.Substring(0, trigger.Name.Length - "Attribute".Length)]
            : [trigger.Name]);

    /// <summary>The types that referenced assemblies filter for their callers.</summary>
    public IEnumerable<ITypeSymbol> Imported()
    {
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            if (assembly.Name == "QueryKit" || !UsesQueryKit(assembly))
            {
                continue;
            }

            var ids = Ids(assembly).ToArray();
            foreach (var pattern in ids.Length == 0 ? PublicTypeParameters(assembly) : ids.Select(Read).OfType<ITypeSymbol>())
            {
                yield return pattern;
            }
        }
    }

    /// <summary>The carriers that an assembly exports. One that the generator ran on has at least an empty id.</summary>
    public static IEnumerable<string> Ids(IAssemblySymbol assembly)
        => assembly.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == AttributeName && attribute.ConstructorArguments.Length == 1)
            .Select(attribute => attribute.ConstructorArguments[0].Value as string ?? "");

    private static bool UsesQueryKit(IAssemblySymbol assembly)
        => assembly.Modules.Any(module => module.ReferencedAssemblies.Any(reference => reference.Name == "QueryKit"));

    // The generator did not run on this assembly, so any of its type parameters can reach a filter.
    private static IEnumerable<ITypeSymbol> PublicTypeParameters(IAssemblySymbol assembly)
        => assembly.GlobalNamespace.Types().Where(type => type.IsPublic() && !type.IsExtension).SelectMany(type =>
            type.TypeParameters.Concat(type.GetMembers().OfType<IMethodSymbol>().Where(IsPublicMethod).SelectMany(method => method.TypeParameters)));

    private static bool IsPublicMethod(IMethodSymbol method) => method is { MethodKind: MethodKind.Ordinary } && method.IsPublic();

    // "M:Lib.Ext.Search``1(...)#0" is a type parameter. Without the "#0", the id names a type that can contain type parameters.
    private ITypeSymbol? Read(string id)
    {
        var end = id.LastIndexOf('#');
        if (end < 0 || !int.TryParse(id.Substring(end + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var position))
        {
            return id.Length == 0 ? null : DocumentationCommentId.GetFirstSymbolForReferenceId(id, compilation) as ITypeSymbol;
        }

        var parameters = DocumentationCommentId.GetFirstSymbolForDeclarationId(id.Substring(0, end), compilation) switch
        {
            IMethodSymbol method => method.TypeParameters,
            INamedTypeSymbol type => type.TypeParameters,
            _ => []
        };
        return position < parameters.Length ? parameters[position] : null;
    }

    /// <summary>The id that tells a project that references this one about a carrier. Null when the carrier is of no use to it.</summary>
    public string? Export(Carrier carrier)
    {
        var trigger = carrier.Trigger.OriginalDefinition;
        if (!Owners(carrier.Pattern).All(owner => owner.ContainingAssembly.Is(compilation.Assembly))
            || !trigger.IsPublic()
            || trigger is INamedTypeSymbol { IsExtension: true } or { ContainingType.IsExtension: true }
            || trigger.GetDocumentationCommentId() is not { } declaration)
        {
            return null;
        }

        // The caller knows the type parameters of the trigger only, so each one must stand for a single type parameter of the pattern.
        var arguments = Arguments(carrier.Trigger);
        var parameters = Arguments(trigger).Cast<ITypeParameterSymbol>().ToArray();
        if (arguments.OfType<ITypeParameterSymbol>().Distinct<ISymbol>(SymbolEqualityComparer.Default).Count() != parameters.Length
            || !carrier.Pattern.Variables().All(variable => arguments.Contains(variable, SymbolEqualityComparer.Default)))
        {
            return null;
        }

        var pattern = Rename(carrier.Pattern, arguments.Cast<ITypeParameterSymbol>(), parameters);
        return pattern is ITypeParameterSymbol parameter && parameter.ContainingSymbol.Is(trigger)
            ? declaration + "#" + parameter.Ordinal.ToString(CultureInfo.InvariantCulture)
            : IsPublicType(pattern) ? DocumentationCommentId.CreateReferenceId(pattern) : null;
    }

    private static ITypeSymbol[] Arguments(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { ContainingType: { } type } method => [.. type.Arguments(), .. method.TypeArguments],
        INamedTypeSymbol type => [.. type.Arguments()],
        _ => []
    };

    private static bool IsPublicType(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => IsPublicType(array.ElementType),
        INamedTypeSymbol named => named.IsPublic() && named.Arguments().All(IsPublicType),
        _ => false
    };
}
