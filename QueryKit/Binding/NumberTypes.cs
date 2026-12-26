namespace QueryKit.Binding;

using System.Numerics;

/// <summary>Finds the one type that two numbers of different types convert to.</summary>
internal static class NumberTypes
{
    /// <summary>For a comparison with a value. An int and a uint give a uint. Null when a type is not a number.</summary>
    public static Type? ForComparison(Type left, Type right) => Wider(left, right, ComparisonOrder);

    /// <summary>For arithmetic, and for a comparison of two properties. An int and a uint give the left type. Null when a type is not a number.</summary>
    public static Type? ForArithmetic(Type left, Type right) => Wider(left, right, ArithmeticRank);

    /// <summary>
    /// For arithmetic in memory. A negative number does not fit in an unsigned type, so the type is the one of the column in a database.
    /// The tree for a database keeps <see cref="ForArithmetic"/>, because another type adds a cast to its SQL.
    /// </summary>
    public static Type? ForArithmeticInMemory(Type left, Type right)
    {
        var type = ForArithmetic(left, right);
        var other = type == left ? right : left;
        return type is null or { IsEnum: true } ? type : Type.GetTypeCode(type) switch
        {
            TypeCode.UInt16 => typeof(int),
            TypeCode.Int16 when other == typeof(ushort) => typeof(int),
            TypeCode.UInt32 => typeof(long),
            TypeCode.Int32 when other == typeof(uint) => typeof(long),
            TypeCode.UInt64 => typeof(decimal),
            TypeCode.Int64 when other == typeof(ulong) => typeof(decimal),
            _ => type
        };
    }

    /// <summary>For a comparison of two properties of different types in memory. The type holds each value of both sides.</summary>
    public static Type? ForComparisonInMemory(Type left, Type right) => (Type.GetTypeCode(left), Type.GetTypeCode(right)) switch
    {
        _ when left.IsEnum || right.IsEnum => null,
        (TypeCode.SByte, TypeCode.Byte) or (TypeCode.Byte, TypeCode.SByte) => typeof(short),
        _ => ForArithmeticInMemory(left, right)
    };

    /// <summary>
    /// The type of a negative number in the tree of <paramref name="terms"/>. A tree converts an int to the type of an unsigned member,
    /// and -1 is then 4294967295. Null when no member is unsigned, so the number stays an int. A decimal cannot hold each double, so it is
    /// a double when the terms have one. No operator compares a decimal with a BigInteger, so an int beside the two stays an int, as in v1.
    /// </summary>
    public static Type? ForNegative(List<BoundTerm> terms)
    {
        Type? type = null;
        var (hasReal, hasBigInteger) = (false, false);
        foreach (var term in terms)
        {
            var termType = term.Path?.Type.Shape.NotNull.Type ?? term.Number?.GetType();
            var code = Type.GetTypeCode(termType);
            hasBigInteger |= termType == typeof(BigInteger);
            hasReal |= code is TypeCode.Single or TypeCode.Double;
            type = code switch
            {
                TypeCode.UInt64 => typeof(decimal),
                TypeCode.UInt16 or TypeCode.UInt32 => type ?? typeof(long),
                _ => type
            };
        }

        return type != typeof(decimal) ? type : hasBigInteger ? null : hasReal ? typeof(double) : type;
    }

    private static Type? Wider(Type left, Type right, Func<Type, int> order)
    {
        if (left == right)
        {
            return left;
        }

        var (leftOrder, rightOrder) = (order(left), order(right));
        return leftOrder < 0 || rightOrder < 0 ? null : leftOrder >= rightOrder ? left : right;
    }

    private static int ComparisonOrder(Type type) => IsNumber(type)
        ? Type.GetTypeCode(type) switch
        {
            TypeCode.Byte => 0,
            TypeCode.SByte => 1,
            var code => (int)code
        }
        : -1;

    private static int ArithmeticRank(Type type) => IsNumber(type)
        ? Type.GetTypeCode(type) switch
        {
            TypeCode.SByte or TypeCode.Byte => 1,
            TypeCode.Int16 or TypeCode.UInt16 => 2,
            TypeCode.Int32 or TypeCode.UInt32 => 3,
            TypeCode.Int64 or TypeCode.UInt64 => 4,
            var code => (int)code
        }
        : -1;

    // Type.GetTypeCode gives the code of the underlying number for an enum
    private static bool IsNumber(Type type) => !type.IsEnum && Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.Decimal;
}
