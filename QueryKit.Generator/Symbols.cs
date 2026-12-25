namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;

/// <summary>Questions about types that Roslyn does not answer directly.</summary>
internal static class Symbols
{
    private static readonly SymbolEqualityComparer Same = SymbolEqualityComparer.Default;

    public static bool Is(this ISymbol? symbol, ISymbol? other) => Same.Equals(symbol, other);

    public static bool IsIn(this INamespaceSymbol? symbol, string name)
        => symbol?.ToDisplayString() is { } full && (full == name || full.StartsWith(name + ".", StringComparison.Ordinal));

    /// <summary>A type of .NET itself. Its members have types that a filter seldom needs.</summary>
    public static bool IsFramework(this ITypeSymbol type, Compilation compilation)
        => type is IArrayTypeSymbol
           || type.ContainingNamespace.IsIn("System") && !type.ContainingAssembly.Is(compilation.Assembly);

    /// <summary>The value type of a <c>V?</c>.</summary>
    public static ITypeSymbol? NullableValue(this ITypeSymbol type)
        => type is INamedTypeSymbol { ConstructedFrom.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : null;

    public static ITypeSymbol? CollectionItem(this ITypeSymbol type)
    {
        if (type.SpecialType == SpecialType.System_String)
        {
            return null;
        }

        return type is IArrayTypeSymbol { Rank: 1 } array ? array.ElementType
            : IsEnumerable(type) ? ((INamedTypeSymbol)type).TypeArguments[0]
            : (type.AllInterfaces.FirstOrDefault(IsEnumerable))?.TypeArguments[0];

        static bool IsEnumerable(ITypeSymbol type)
            => type is INamedTypeSymbol { ConstructedFrom.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T };
    }

    /// <summary>The classes that a type inherits. The last one is unknown when the compiler does not know it.</summary>
    public static IEnumerable<ITypeSymbol> BaseTypes(this ITypeSymbol type)
    {
        for (var parent = type.BaseType; parent is not null; parent = parent.BaseType)
        {
            yield return parent;
        }
    }

    /// <summary>How many generic types are inside each other.</summary>
    public static int Depth(this ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => 1 + array.ElementType.Depth(),
        INamedTypeSymbol named => Arguments(named).Select(argument => 1 + argument.Depth()).DefaultIfEmpty(0).Max(),
        _ => 0
    };

    /// <summary>The type arguments of a type and of the types that it is nested in, the outer ones first.</summary>
    public static IEnumerable<ITypeSymbol> Arguments(this INamedTypeSymbol type)
        => type.ContainingType is { } outer ? outer.Arguments().Concat(type.TypeArguments) : type.TypeArguments;

    /// <summary>The type parameters in a type.</summary>
    public static IEnumerable<ITypeParameterSymbol> Variables(this ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol parameter => [parameter],
        IArrayTypeSymbol array => array.ElementType.Variables(),
        INamedTypeSymbol { IsAnonymousType: true } anonymous => anonymous.GetMembers().OfType<IPropertySymbol>().SelectMany(p => p.Type.Variables()),
        INamedTypeSymbol named => named.Arguments().SelectMany(Variables),
        _ => []
    };

    /// <summary>The anonymous types in a type, each before the types that contain it.</summary>
    /// <param name="isDeep">Also looks at the properties of the anonymous types.</param>
    public static IEnumerable<INamedTypeSymbol> AnonymousTypes(this ITypeSymbol type, bool isDeep = true) => type switch
    {
        IArrayTypeSymbol array => array.ElementType.AnonymousTypes(isDeep),
        INamedTypeSymbol { IsAnonymousType: true } anonymous =>
            (isDeep ? anonymous.GetMembers().OfType<IPropertySymbol>().SelectMany(p => p.Type.AnonymousTypes()) : []).Append(anonymous),
        INamedTypeSymbol named => named.Arguments().SelectMany(argument => argument.AnonymousTypes(isDeep)),
        _ => []
    };

    /// <summary>The generic types in a type, and the type itself when it is one.</summary>
    public static IEnumerable<INamedTypeSymbol> GenericTypes(this ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => array.ElementType.GenericTypes(),
        INamedTypeSymbol { IsGenericType: true } named => named.Arguments().SelectMany(GenericTypes).Append(named),
        _ => []
    };

    public static bool TakesOneString(this IMethodSymbol method)
        => method.Parameters.Length == 1 && method.Parameters[0] is { RefKind: RefKind.None, Type.SpecialType: SpecialType.System_String };

    /// <summary>C# reads the types of each such method or constructor to choose one of them, and it stops at a type that it does not know.</summary>
    public static bool TakesOneArgument(this IMethodSymbol method)
        => method.Parameters.Length > 0 && method.Parameters.Skip(1).All(parameter => parameter.IsOptional || parameter.IsParams);

    /// <summary>The first type in a type that the compiler does not know. Null when it knows them all.</summary>
    public static IErrorTypeSymbol? Unknown(this ITypeSymbol type) => type switch
    {
        IErrorTypeSymbol unknown => unknown,
        IArrayTypeSymbol array => array.ElementType.Unknown(),
        INamedTypeSymbol named => named.Arguments().Select(Unknown).FirstOrDefault(unknown => unknown is not null),
        _ => null
    };

    /// <summary>Puts types in the place of type parameters. A type parameter that the map does not have stays.</summary>
    public static ITypeSymbol With(this ITypeSymbol type, Dictionary<ITypeParameterSymbol, ITypeSymbol> map, Compilation compilation)
    {
        switch (type)
        {
            case ITypeParameterSymbol parameter:
                return map.TryGetValue(parameter, out var argument) ? argument : parameter;
            case IArrayTypeSymbol array:
                return compilation.CreateArrayTypeSymbol(array.ElementType.With(map, compilation), array.Rank);
            case INamedTypeSymbol { IsAnonymousType: true } anonymous when anonymous.Variables().Any():
                var properties = anonymous.GetMembers().OfType<IPropertySymbol>().ToArray();
                var types = properties.Select(property => property.Type.With(map, compilation)).ToArray();
                return compilation.CreateAnonymousTypeSymbol([.. types], [.. properties.Select(property => property.Name)],
                    memberNullableAnnotations: [.. types.Select(member => member.NullableAnnotation)]);
            case INamedTypeSymbol { IsAnonymousType: false } named when named.Arguments().Any():
                named = named.TupleUnderlyingType ?? named;
                var definition = named.OriginalDefinition;
                if (named.ContainingType is { } outer && outer.Arguments().Any())
                {
                    var constructed = (INamedTypeSymbol)outer.With(map, compilation);
                    definition = constructed.GetTypeMembers(named.Name, named.Arity).First(nested => nested.OriginalDefinition.Is(named.OriginalDefinition));
                }

                return named.Arity == 0 ? definition : definition.Construct([.. named.TypeArguments.Select(a => a.With(map, compilation))]);
            default:
                return type;
        }
    }

    /// <summary>
    /// Finds what the type parameters of <paramref name="pattern"/> stand for in <paramref name="use"/>. Returns false when the two do not fit.
    /// </summary>
    public static bool Match(ISymbol? pattern, ISymbol? use, Dictionary<ITypeParameterSymbol, ITypeSymbol> map)
    {
        switch (pattern, use)
        {
            case (null, null):
                return true;
            case (ITypeParameterSymbol parameter, ITypeSymbol type):
                if (!map.ContainsKey(parameter))
                {
                    map.Add(parameter, type);
                }

                return true;
            case (IArrayTypeSymbol left, IArrayTypeSymbol right):
                return left.Rank == right.Rank && Match(left.ElementType, right.ElementType, map);
            case (INamedTypeSymbol left, INamedTypeSymbol right):
                left = left.TupleUnderlyingType ?? left;
                right = right.TupleUnderlyingType ?? right;
                return left.OriginalDefinition.Is(right.OriginalDefinition)
                       && Match(left.ContainingType, right.ContainingType, map)
                       && All(left.TypeArguments, right.TypeArguments);
            case (IMethodSymbol left, IMethodSymbol right):
                return left.OriginalDefinition.Is(right.OriginalDefinition)
                       && Match(left.ContainingType, right.ContainingType, map)
                       && All(left.TypeArguments, right.TypeArguments);
            default:
                return pattern.Is(use);
        }

        bool All(IReadOnlyList<ITypeSymbol> left, IReadOnlyList<ITypeSymbol> right)
        {
            for (var i = 0; i < left.Count; i++)
            {
                if (!Match(left[i], right[i], map))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Whether another project can name the symbol.</summary>
    /// <param name="hasFriends">The assembly shows its internal symbols to another one.</param>
    public static bool IsVisibleOutside(this ISymbol? symbol, bool hasFriends)
    {
        for (; symbol is not null and not INamespaceSymbol; symbol = symbol.ContainingSymbol)
        {
            if (symbol.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal)
                && !(hasFriends && symbol.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedAndInternal))
            {
                return false;
            }
        }

        return true;
    }

    public static IEnumerable<INamedTypeSymbol> Types(this INamespaceOrTypeSymbol container)
    {
        foreach (var member in container.GetMembers())
        {
            if (member is INamespaceOrTypeSymbol inner)
            {
                if (inner is INamedTypeSymbol type)
                {
                    yield return type;
                }

                foreach (var nested in inner.Types())
                {
                    yield return nested;
                }
            }
        }
    }
}
