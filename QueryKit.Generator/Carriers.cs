namespace QueryKit.Generator;

using System.Globalization;
using Microsoft.CodeAnalysis;

/// <summary>
/// Says that a use of <paramref name="Trigger"/> filters <paramref name="Pattern"/>. The type parameters of the pattern get their
/// types from the use. For <c>Page&lt;T&gt; Search&lt;T&gt;(...)</c>, a trigger is the method <c>Search&lt;T&gt;</c>.
/// </summary>
/// <param name="Names">The names that a use of the trigger has in the source.</param>
internal sealed record Carrier(ISymbol Trigger, ITypeSymbol Pattern, IReadOnlyList<string> Names)
{
    /// <summary>The pattern that the trigger was found for. The pattern of an extension method has the type parameters of its other form.</summary>
    public ITypeSymbol Source { get; init; } = Pattern;

    /// <summary>The trigger is only a part of a base type or an interface, so its type can go to another place than the filter.</summary>
    public bool IsMention { get; init; }
}

/// <summary>Finds the methods and types whose type parameters reach a QueryKit call.</summary>
internal sealed class Carriers(Compilation compilation)
{
    private const string AttributeName = "QueryKit.Generated.QueryKitCarrierAttribute";

    private readonly bool _hasFriends = compilation.Assembly.GetAttributes()
        .Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.Runtime.CompilerServices.InternalsVisibleToAttribute");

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
        }).Select(carrier => carrier with { Source = pattern });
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

            var inner = generic.TypeArguments.SelectMany(Mentions).Select(carrier => carrier with { IsMention = true });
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

    private static Carrier Named(ISymbol trigger, ITypeSymbol pattern) => new(trigger, pattern, [.. Names(trigger)]);

    private static IEnumerable<string> Names(ISymbol trigger)
    {
        yield return trigger.Name;
        if (trigger is not INamedTypeSymbol type)
        {
            yield break;
        }

        // An attribute drops the end of its type's name.
        if (type.Name.EndsWith("Attribute", StringComparison.Ordinal))
        {
            yield return type.Name.Substring(0, type.Name.Length - "Attribute".Length);
        }

        // A class such as PersonMap : Map<Person> calls a method of Map<T> with the lambda of a derived property, and does not name Map<T> there.
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            if (method.MethodKind == MethodKind.Ordinary && method.Parameters.Any(parameter => DerivedTypes.RowOf(parameter.Type) is not null))
            {
                yield return method.Name;
            }
        }
    }

    /// <summary>The types that referenced assemblies filter for their callers, each with the assembly that filters it.</summary>
    public IEnumerable<(ITypeSymbol Pattern, IAssemblySymbol Filter)> Imported()
    {
        // An id has no extern alias, so a search in the project itself does not find a library that has only aliases.
        var named = !compilation.References.Any(HasOnlyAliases) ? compilation
            : compilation.WithReferences(compilation.References.Select(reference => HasOnlyAliases(reference) ? reference.WithAliases([]) : reference));
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols.Where(UsesQueryKit))
        {
            foreach (var pattern in LacksGenerator(assembly) ? VisibleTypeParameters(assembly) : Ids(assembly).Select(id => Read(id, assembly, named)).OfType<ITypeSymbol>())
            {
                yield return (pattern, assembly);
            }
        }
    }

    /// <summary>The carriers that an assembly exports. One that the generator ran on has at least an empty id.</summary>
    public static IEnumerable<string> Ids(IAssemblySymbol assembly)
        => assembly.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == AttributeName && attribute.ConstructorArguments.Length == 1)
            .Select(attribute => attribute.ConstructorArguments[0].Value as string ?? "");

    /// <summary>The assembly uses QueryKit, and the generator did not run on it.</summary>
    public static bool LacksGenerator(IAssemblySymbol assembly) => UsesQueryKit(assembly) && !Ids(assembly).Any();

    private static bool UsesQueryKit(IAssemblySymbol assembly)
        => assembly.Name != "QueryKit" && assembly.Modules.Any(module => module.ReferencedAssemblies.Any(reference => reference.Name == "QueryKit"));

    // The generator did not run on this assembly, so any of its type parameters can reach a filter.
    private IEnumerable<ITypeSymbol> VisibleTypeParameters(IAssemblySymbol assembly)
    {
        var hasFriends = assembly.GivesAccessTo(compilation.Assembly);
        return assembly.GlobalNamespace.Types().Where(type => type.IsVisibleOutside(hasFriends) && !type.IsExtension).SelectMany(type =>
            type.TypeParameters.Concat(type.GetMembers().OfType<IMethodSymbol>()
                .Where(method => method.MethodKind == MethodKind.Ordinary && method.IsVisibleOutside(hasFriends)).SelectMany(method => method.TypeParameters)));
    }

    private static bool HasOnlyAliases(MetadataReference reference) => reference.Properties.Aliases is { IsEmpty: false } aliases && !aliases.Contains("global");

    // "M:Lib.Ext.Search``1(...)#0" is a type parameter. Without the "#0", the id names a type that can contain type parameters.
    private static ITypeSymbol? Read(string id, IAssemblySymbol assembly, Compilation named)
    {
        var end = id.LastIndexOf('#');
        if (end < 0 || !int.TryParse(id.Substring(end + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var position))
        {
            return id.Length == 0 ? null : DocumentationCommentId.GetSymbolsForReferenceId(id, named).OfType<ITypeSymbol>()
                .FirstOrDefault(type => type.Variables().All(variable => variable.ContainingAssembly.Is(assembly)));
        }

        var parameters = DocumentationCommentId.GetSymbolsForDeclarationId(id.Substring(0, end), named).FirstOrDefault(symbol => symbol.ContainingAssembly.Is(assembly)) switch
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
        if (!IsForCallers(carrier) || carrier.Pattern.AnonymousTypes().Any())
        {
            return null;
        }

        // The caller knows the type parameters of the trigger only, so each one must stand for a single type parameter of the pattern.
        var trigger = carrier.Trigger.OriginalDefinition;
        var arguments = Arguments(carrier.Trigger);
        var parameters = Arguments(trigger).Cast<ITypeParameterSymbol>().ToArray();
        return arguments.OfType<ITypeParameterSymbol>().Distinct<ISymbol>(SymbolEqualityComparer.Default).Count() == parameters.Length
               && carrier.Pattern.Variables().All(variable => arguments.Contains(variable, SymbolEqualityComparer.Default))
            ? Id(Rename(carrier.Pattern, arguments.Cast<ITypeParameterSymbol>(), parameters))
            : Id(carrier.Source);
    }

    /// <summary>A project that references this one can use the carrier.</summary>
    public bool IsForCallers(Carrier carrier)
        => Owners(carrier.Pattern).All(owner => owner.ContainingAssembly.Is(compilation.Assembly))
           && carrier.Trigger.OriginalDefinition is var trigger && trigger.IsVisibleOutside(_hasFriends)
           && trigger is not (INamedTypeSymbol { IsExtension: true } or { ContainingType.IsExtension: true });

    private static string Id(ITypeSymbol pattern)
        => pattern is ITypeParameterSymbol parameter && parameter.ContainingSymbol.GetDocumentationCommentId() is { } declaration
            ? declaration + "#" + parameter.Ordinal.ToString(CultureInfo.InvariantCulture)
            : DocumentationCommentId.CreateReferenceId(pattern);

    private static ITypeSymbol[] Arguments(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { ContainingType: { } type } method => [.. type.Arguments(), .. method.TypeArguments],
        INamedTypeSymbol type => [.. type.Arguments()],
        _ => []
    };
}
