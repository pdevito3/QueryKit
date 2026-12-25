namespace QueryKit.Memory;

using System.Linq.Expressions;
using System.Numerics;
using Binding;
using Generated;
using Operators;

/// <summary>Calculates with two operands, with no boxed number.</summary>
internal static class Arithmetic
{
    // Every operator of two .NET types that are not one number type. The result of a date minus a date is a TimeSpan.
    private static readonly OperatorCall[] TimeOperators =
    [
        new OperatorCall<DateTime, DateTime, TimeSpan>(ExpressionType.Subtract, static (a, b) => a - b),
        new OperatorCall<DateTime, TimeSpan, DateTime>(ExpressionType.Add, static (a, b) => a + b),
        new OperatorCall<DateTime, TimeSpan, DateTime>(ExpressionType.Subtract, static (a, b) => a - b),
        new OperatorCall<DateTimeOffset, DateTimeOffset, TimeSpan>(ExpressionType.Subtract, static (a, b) => a - b),
        new OperatorCall<DateTimeOffset, TimeSpan, DateTimeOffset>(ExpressionType.Add, static (a, b) => a + b),
        new OperatorCall<DateTimeOffset, TimeSpan, DateTimeOffset>(ExpressionType.Subtract, static (a, b) => a - b),
        new OperatorCall<TimeOnly, TimeOnly, TimeSpan>(ExpressionType.Subtract, static (a, b) => a - b),
        new OperatorCall<TimeSpan, TimeSpan, TimeSpan>(ExpressionType.Add, static (a, b) => a + b),
        new OperatorCall<TimeSpan, TimeSpan, TimeSpan>(ExpressionType.Subtract, static (a, b) => a - b),
        new OperatorCall<TimeSpan, double, TimeSpan>(ExpressionType.Multiply, static (a, b) => a * b),
        new OperatorCall<double, TimeSpan, TimeSpan>(ExpressionType.Multiply, static (a, b) => a * b),
        new OperatorCall<TimeSpan, double, TimeSpan>(ExpressionType.Divide, static (a, b) => a / b),
        new OperatorCall<TimeSpan, TimeSpan, double>(ExpressionType.Divide, static (a, b) => a / b)
    ];

    public static Operand Calculate(ExpressionType kind, Operand left, Operand right)
    {
        (left, right) = Convert(left, right, NumberTypes.ForArithmeticInMemory(left.NotNullType, right.NotNullType));
        return OfNumbers(kind, left, right)
            ?? Array.Find(TimeOperators, op => op.Fits(kind, left, right))?.On(left, right)
            ?? UserOperator(kind, left, right)?.On(left, right)
            ?? throw OperatorErrors.NotDefined(kind, left.Type, right.Type);
    }

    /// <summary>Gives both operands the type that the caller chose. Null leaves them as they are.</summary>
    public static (Operand Left, Operand Right) Convert(Operand left, Operand right, Type? type)
        => type is null ? (left, right) : (Convert(left, type), Convert(right, type));

    /// <summary>BigInteger is the only .NET type that declares its comparisons with another number, a long and a ulong.</summary>
    public static (Operand Left, Operand Right) ToBigInteger(Operand left, Operand right) => (left, right) switch
    {
        _ when left.IsNullable != right.IsNullable => (left, right),
        (Operand<BigInteger>, Operand<long> or Operand<ulong>) => (left, To<BigInteger>(right)),
        (Operand<long> or Operand<ulong>, Operand<BigInteger>) => (To<BigInteger>(left), right),
        _ => (left, right)
    };

    /// <summary>Finds an operator that one of the types declares.</summary>
    public static OperatorCall? UserOperator(ExpressionType kind, Operand left, Operand right)
    {
        var (leftType, rightType) = (left.NotNullType, right.NotNullType);
        return leftType.IsPrimitive || leftType == typeof(string) || rightType.IsArray ? null
            : Find(leftType) ?? (leftType == rightType ? null : Find(rightType));

        OperatorCall? Find(Type declaring) => Array.Find(QueryKitMetadata.Of(declaring).Operators, op => op.Call.Fits(kind, left, right))?.Call;
    }

    // A byte, an sbyte, and a char have no arithmetic of their own
    private static Operand? OfNumbers(ExpressionType kind, Operand left, Operand right)
        => Of<short>(kind, left, right) ?? Of<ushort>(kind, left, right)
            ?? Of<int>(kind, left, right) ?? Of<uint>(kind, left, right)
            ?? Of<long>(kind, left, right) ?? Of<ulong>(kind, left, right)
            ?? Of<float>(kind, left, right) ?? Of<double>(kind, left, right) ?? Of<decimal>(kind, left, right)
            ?? Of<Half>(kind, left, right) ?? Of<Int128>(kind, left, right) ?? Of<UInt128>(kind, left, right)
            ?? Of<BigInteger>(kind, left, right);

    private static Operand? Of<V>(ExpressionType kind, Operand left, Operand right) where V : struct, INumber<V>
        => left is Operand<V> a && right is Operand<V> b ? new CalculatedOperand<V>(kind, a, b) : null;

    private static Operand Convert(Operand from, Type type)
        => from.NotNullType == type ? from : Type.GetTypeCode(type) switch
        {
            TypeCode.SByte => To<sbyte>(from),
            TypeCode.Byte => To<byte>(from),
            TypeCode.Int16 => To<short>(from),
            TypeCode.UInt16 => To<ushort>(from),
            TypeCode.Int32 => To<int>(from),
            TypeCode.UInt32 => To<uint>(from),
            TypeCode.Int64 => To<long>(from),
            TypeCode.UInt64 => To<ulong>(from),
            TypeCode.Single => To<float>(from),
            TypeCode.Double => To<double>(from),
            _ => To<decimal>(from)
        };

    private static Operand To<V>(Operand from) where V : struct, INumber<V> => from switch
    {
        Operand<sbyte> number => new ConvertedOperand<sbyte, V>(number),
        Operand<byte> number => new ConvertedOperand<byte, V>(number),
        Operand<short> number => new ConvertedOperand<short, V>(number),
        Operand<ushort> number => new ConvertedOperand<ushort, V>(number),
        Operand<int> number => new ConvertedOperand<int, V>(number),
        Operand<uint> number => new ConvertedOperand<uint, V>(number),
        Operand<long> number => new ConvertedOperand<long, V>(number),
        Operand<ulong> number => new ConvertedOperand<ulong, V>(number),
        Operand<float> number => new ConvertedOperand<float, V>(number),
        _ => new ConvertedOperand<double, V>((Operand<double>)from)
    };
}

/// <summary>Arithmetic on two numbers of one type. It is null when a side is null.</summary>
internal sealed class CalculatedOperand<V>(ExpressionType kind, Operand<V> left, Operand<V> right) : Operand<V>(left.IsNullable ? left.Type : right.Type)
    where V : struct, INumber<V>
{
    public override bool TryRead(object? row, out V value)
    {
        value = default;
        var hasLeft = left.TryRead(row, out var a);
        if (LiftedCall.SkipsRight<V>() && !hasLeft)
        {
            return false;
        }

        if (!right.TryRead(row, out var b) | !hasLeft)
        {
            return false;
        }

        value = kind switch
        {
            ExpressionType.Add => a + b,
            ExpressionType.Subtract => a - b,
            ExpressionType.Multiply => a * b,
            ExpressionType.Divide => a / b,
            _ => a % b
        };
        return true;
    }
}

/// <summary>Converts a number to a wider type.</summary>
internal sealed class ConvertedOperand<TFrom, V>(Operand<TFrom> from) : Operand<V>(from.IsNullable ? typeof(V?) : typeof(V))
    where TFrom : struct, INumber<TFrom> where V : struct, INumber<V>
{
    public override bool TryRead(object? row, out V value)
    {
        var hasValue = from.TryRead(row, out var number);

        // A C# conversion from a double to a decimal throws OverflowException, and CreateTruncating does not
        value = typeof(V) == typeof(decimal) ? V.CreateChecked(number) : V.CreateTruncating(number);
        return hasValue;
    }
}
