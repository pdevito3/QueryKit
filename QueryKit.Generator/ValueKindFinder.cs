namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;

/// <summary>Picks the comparison operators of a value type, and finds the operators that a type declares.</summary>
internal sealed class ValueKindFinder(TypeNames names)
{
    private static readonly Dictionary<string, (string Expression, string Symbol)> Binary = new(StringComparer.Ordinal)
    {
        ["op_Equality"] = ("Equal", "=="),
        ["op_Inequality"] = ("NotEqual", "!="),
        ["op_GreaterThan"] = ("GreaterThan", ">"),
        ["op_LessThan"] = ("LessThan", "<"),
        ["op_GreaterThanOrEqual"] = ("GreaterThanOrEqual", ">="),
        ["op_LessThanOrEqual"] = ("LessThanOrEqual", "<="),
        ["op_Addition"] = ("Add", "+"),
        ["op_Subtraction"] = ("Subtract", "-"),
        ["op_Multiply"] = ("Multiply", "*"),
        ["op_Division"] = ("Divide", "/"),
        ["op_Modulus"] = ("Modulo", "%")
    };

    // In the order of ComparisonOperator.Value.
    private static readonly string[] Comparisons = ["==", "!=", ">", "<", ">=", "<="];

    /// <summary>The types that the library has a shape for.</summary>
    public static bool IsBuiltIn(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_Object or SpecialType.System_String || BuiltInKind(type) is not null;

    // The reference assembly has these types in the System namespace, next to a few that no filter can read.
    private static string? BuiltInKind(ITypeSymbol type)
    {
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
                return "EqualOnly";
            case SpecialType.System_DateTime:
                return "Ordered";
            case >= SpecialType.System_Char and <= SpecialType.System_Double:
                return "Numbers";
        }

        return type.ContainingType is null && type.ContainingNamespace is { } space && (space.IsIn("System"), space.Name, type.Name) is (true, var spaceName, var name)
            ? (spaceName, name) switch
            {
                ("System", "Half" or "Int128" or "UInt128") or ("Numerics", "BigInteger") => "Numbers",
                ("System", "DateTimeOffset" or "DateOnly" or "TimeOnly" or "TimeSpan" or "Guid") => "Ordered",
                ("System", "DayOfWeek" or "DateTimeKind") => "EqualOnly",
                _ => null
            }
            : null;
    }

    /// <param name="type">A value type, without the question mark.</param>
    /// <param name="isShaped">The project has a shape of the type, so generated code can use its own operators.</param>
    public string Of(ITypeSymbol type, bool isShaped)
    {
        var name = names.Of(type, [.. type.AnonymousTypes()]);
        return BuiltInKind(type) is { } kind ? $"{kind}<{name}>"
            : type.TypeKind == TypeKind.Enum || IsNative(type) ? $"EqualOnly<{name}>"
            : isShaped && OwnComparisons(type).Any() ? names.Id(type) + ".Kind"
            : $"NoOperators<{name}>";
    }

    /// <summary>The comparison operators that a struct declares for two of its own values.</summary>
    public IEnumerable<string> OwnComparisons(ITypeSymbol type)
        => type is INamedTypeSymbol { TypeKind: TypeKind.Struct } named && !IsBuiltIn(type) && !type.AnonymousTypes().Any()
            ? Operators(named)
                .Where(op => op.Left == names.Of(type) && op.Right == op.Left && op.Result == "bool" && Comparisons.Contains(op.Symbol))
                .Select(op => op.Symbol)
                .OrderBy(symbol => Array.IndexOf(Comparisons, symbol))
            : [];

    /// <summary>The operators that a type declares, and then the ones of its base types, which C# also uses for the type.</summary>
    public IEnumerable<OperatorModel> Operators(INamedTypeSymbol type)
        => Methods(type).Select(method => new OperatorModel(
            Binary[method.Name].Expression, Binary[method.Name].Symbol, names.Of(method.Parameters[0].Type), names.Of(method.Parameters[1].Type), names.Of(method.ReturnType)));

    public IEnumerable<ITypeSymbol> OperatorResults(INamedTypeSymbol type) => Methods(type).Select(method => method.ReturnType);

    private IEnumerable<IMethodSymbol> Methods(INamedTypeSymbol type)
        => type.GetMembers().OfType<IMethodSymbol>()
            .Where(method => !IsNative(type) && method is { MethodKind: MethodKind.UserDefinedOperator, IsAbstract: false, IsVirtual: false, DeclaredAccessibility: Accessibility.Public, Parameters.Length: 2 }
                             && Binary.ContainsKey(method.Name)
                             && method.Parameters.All(parameter => parameter.RefKind == RefKind.None && names.Problem(parameter.Type) is null)
                             && names.Problem(method.ReturnType) is null
                             && !IsAmbiguous(type, method)
                             && method.Parameters.All(parameter => IsFound(method, parameter.Type)))
            .Concat(type.BaseType is { } parent ? Methods(parent) : []);

    // C# has operators of its own for nint and nuint, and no filter has a value of these types to compare or add.
    private static bool IsNative(ITypeSymbol type) => type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr;

    // C# refuses "a + b" when both types declare the same operator.
    private static bool IsAmbiguous(INamedTypeSymbol type, IMethodSymbol method)
    {
        var other = method.Parameters.Select(parameter => parameter.Type).FirstOrDefault(parameter => !parameter.Is(type));
        return other is not null && other.GetMembers(method.Name).OfType<IMethodSymbol>().Any(twin =>
            twin.Parameters.Length == 2 && twin.Parameters[0].Type.Is(method.Parameters[0].Type) && twin.Parameters[1].Type.Is(method.Parameters[1].Type));
    }

    // To choose an operator, C# reads the base types of an operand, unless the operand declares this one alone and the other operand has none.
    // It also reads the base types of each type that another overload takes, or that the operand converts to.
    private static bool IsFound(IMethodSymbol method, ITypeSymbol operand)
        => operand.GetMembers(method.Name) is { Length: 1 } own && own[0].Is(method)
           && method.Parameters.Select(parameter => parameter.Type).Where(other => !other.Is(operand))
               .All(other => other.BaseTypes().Prepend(other).All(type => type.GetMembers(method.Name).IsEmpty))
           || operand.BaseTypes().Prepend(operand)
               .SelectMany(type => type.GetMembers().OfType<IMethodSymbol>())
               .Where(other => other.MethodKind == MethodKind.Conversion || other.Name == method.Name)
               .SelectMany(other => other.Parameters.Select(parameter => parameter.Type).Concat(other.MethodKind == MethodKind.Conversion ? [other.ReturnType] : []))
               .Prepend(operand)
               .All(type => type.BaseTypes().All(parent => parent.Unknown() is null));

    /// <summary>The positions of <see cref="Comparisons"/>.</summary>
    public static int ValueOf(string comparison) => Array.IndexOf(Comparisons, comparison);
}
