namespace QueryKit.Generator;

using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

/// <summary>Finds each type that declares a public static <c>SoundsLike(string)</c>, for the phonetic operators.</summary>
internal static class SoundsLikeTypes
{
    private const string Method = "SoundsLike";

    private static readonly ConditionalWeakTable<PortableExecutableReference, string[]> Scanned = new();

    /// <summary>The method of each type that the project, a reference, or a <c>QueryKitType</c> attribute names.</summary>
    public static IEnumerable<IMethodSymbol> Of(Compilation compilation, IEnumerable<Root> named, CancellationToken cancellation)
        => InSource(compilation, cancellation)
            .Concat(compilation.References.SelectMany(reference => InReference(compilation, reference)))
            .Concat(named.Select(root => root.Type).OfType<INamedTypeSymbol>())
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .SelectMany(type => type.GetMembers(Method).OfType<IMethodSymbol>())
            .Where(method => method is
            {
                IsStatic: true, DeclaredAccessibility: Accessibility.Public, IsGenericMethod: false, ReturnsVoid: false
            } && method.TakesOneString());

    /// <summary>Why generated code cannot call the method. Null when it can.</summary>
    public static TypeProblem? Problem(IMethodSymbol method, TypeNames names)
        => names.Problem(method.ContainingType) ?? names.Problem(method.ReturnType)
            ?? method.ContainingType.GetMembers(Method).OfType<IMethodSymbol>().Where(other => other.TakesOneArgument())
                .SelectMany(other => other.Parameters.Select(parameter => parameter.Type).Append(other.ReturnType))
                .Concat(method.ContainingType.BaseTypes())
                .Select(needed => TypeProblem.OfUnknown(needed, isPart: true)).FirstOrDefault(problem => problem is not null);

    private static IEnumerable<INamedTypeSymbol> InSource(Compilation compilation, CancellationToken cancellation)
        => compilation.GetSymbolsWithName(Method, SymbolFilter.Member, cancellation).Select(member => member.ContainingType).OfType<INamedTypeSymbol>();

    private static IEnumerable<INamedTypeSymbol> InReference(Compilation compilation, MetadataReference reference)
    {
        if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly || assembly.Name == "QueryKit")
        {
            return [];
        }

        return reference is PortableExecutableReference file
            ? Scanned.GetValue(file, Scan).Select(assembly.GetTypeByMetadataName).OfType<INamedTypeSymbol>()
            : assembly.TypeNames.Count > 0 ? assembly.GlobalNamespace.Types().Where(type => type.MemberNames.Contains(Method)) : [];
    }

    // Reads the table of method names and creates no symbols, so a scan of every reference is cheap.
    private static string[] Scan(PortableExecutableReference reference)
    {
        if (reference.GetMetadata() is not AssemblyMetadata assembly)
        {
            return [];
        }

        var reader = assembly.GetModules()[0].GetMetadataReader();
        return
        [
            .. reader.MethodDefinitions.Select(reader.GetMethodDefinition)
                .Where(method => reader.StringComparer.Equals(method.Name, Method))
                .Select(method => Name(reader, method.GetDeclaringType()))
                .Distinct()
        ];
    }

    private static string Name(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        var outer = type.GetDeclaringType();
        return !outer.IsNil ? Name(reader, outer) + "+" + name
            : type.Namespace.IsNil ? name
            : reader.GetString(type.Namespace) + "." + name;
    }
}
