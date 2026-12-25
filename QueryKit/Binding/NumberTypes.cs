namespace QueryKit.Binding;

/// <summary>Finds the one type that two numbers of different types convert to.</summary>
internal static class NumberTypes
{
    /// <summary>For a comparison with a value. An int and a uint give a uint. Null when a type is not a number.</summary>
    public static Type? ForComparison(Type left, Type right) => Wider(left, right, ComparisonOrder);

    /// <summary>For arithmetic, and for a comparison of two properties. An int and a uint give the left type. Null when a type is not a number.</summary>
    public static Type? ForArithmetic(Type left, Type right) => Wider(left, right, ArithmeticRank);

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
