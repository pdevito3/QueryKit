namespace QueryKit.Generator;

using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

/// <summary>
/// Finds the generic types that the signatures of a referenced assembly name, such as <c>IRepository&lt;Order&gt;</c> in the constructor
/// of a service. The source of that assembly is not here, so a use in a method body stays out of sight.
/// </summary>
internal static class SignatureUses
{
    // An edit in the project keeps the symbols of its references, so an assembly is read once.
    private static readonly ConditionalWeakTable<IAssemblySymbol, ILookup<ISymbol, INamedTypeSymbol>> Cache = new();

    /// <summary>The uses of <paramref name="type"/>, each with the assembly that has it. Only an assembly that can name the type is read.</summary>
    public static IEnumerable<(INamedTypeSymbol Use, IAssemblySymbol In)> Of(INamedTypeSymbol type, Compilation compilation, CancellationToken cancellation)
        => from assembly in compilation.SourceModule.ReferencedAssemblySymbols
           where assembly.Is(type.ContainingAssembly) || assembly.Modules.Any(module => module.ReferencedAssemblySymbols.Contains(type.ContainingAssembly, SymbolEqualityComparer.Default))
           from use in Cache.GetValue(assembly, key => Read(key, cancellation))[type.OriginalDefinition]
           select (use, assembly);

    private static ILookup<ISymbol, INamedTypeSymbol> Read(IAssemblySymbol assembly, CancellationToken cancellation)
    {
        var uses = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var type in assembly.GlobalNamespace.Types())
        {
            cancellation.ThrowIfCancellationRequested();
            foreach (var part in Signature(type))
            {
                uses.UnionWith(part.GenericTypes());
            }
        }

        return uses.ToLookup<INamedTypeSymbol, ISymbol>(use => use.OriginalDefinition, SymbolEqualityComparer.Default);
    }

    // A property and an event have methods that name the same type.
    private static IEnumerable<ITypeSymbol> Signature(INamedTypeSymbol type)
        => type.Interfaces.Cast<ITypeSymbol>().Concat(type.BaseType is { } parent ? [parent] : [])
            .Concat(type.TypeParameters.SelectMany(parameter => parameter.ConstraintTypes))
            .Concat(type.GetMembers().SelectMany(member => member switch
            {
                IFieldSymbol field => [field.Type],
                IMethodSymbol method => method.Parameters.Select(parameter => parameter.Type)
                    .Concat(method.TypeParameters.SelectMany(parameter => parameter.ConstraintTypes)).Append(method.ReturnType),
                _ => Enumerable.Empty<ITypeSymbol>()
            }));
}
