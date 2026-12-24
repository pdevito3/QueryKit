namespace QueryKit.Trees;

using System.Linq.Expressions;
using Generated;

/// <summary>Joins two operands. Numbers of two types take the wider type, and an operand that cannot be null becomes nullable.</summary>
internal static class BinaryTrees
{
    /// <summary>Compares with the wider type that a comparison takes. An int and a uint give a uint.</summary>
    public static Expression Compare(ExpressionType kind, Expression left, Expression right)
    {
        (left, right) = WithOneType(left, right, ComparisonOrder);
        return Join(kind, left, right);
    }

    /// <summary>Calculates with the wider type that arithmetic takes. An int and a uint give the type of the left side.</summary>
    public static Expression Calculate(ExpressionType kind, Expression left, Expression right)
    {
        (left, right) = WithArithmeticType(left, right);
        return Join(kind, left, right);
    }

    public static (Expression Left, Expression Right) WithArithmeticType(Expression left, Expression right) => WithOneType(left, right, ArithmeticRank);

    /// <summary>Joins two operands as they are.</summary>
    public static Expression Join(ExpressionType kind, Expression left, Expression right)
    {
        if (left.Type.IsPrimitive)
        {
            return Expression.MakeBinary(kind, left, right);
        }

        return OperatorTemplates.Binary(kind, left, right) ?? UserOperator(kind, left.Type, right.Type)?.On(left, right) ?? Expression.MakeBinary(kind, left, right);
    }

    private static UserOperator? UserOperator(ExpressionType kind, Type left, Type right)
    {
        (left, right) = (NotNullable(left), NotNullable(right));
        if (left == typeof(string) || left.IsPrimitive || right.IsArray)
        {
            return null;
        }

        return Find(left) ?? (left == right ? null : Find(right));

        UserOperator? Find(Type declaring)
        {
            foreach (var op in QueryKitMetadata.Of(declaring).Operators)
            {
                if (op.Kind == kind && op.Left == left && op.Right == right)
                {
                    return op;
                }
            }

            return null;
        }
    }

    private static (Expression Left, Expression Right) WithOneType(Expression left, Expression right, Func<Type, int> order)
    {
        if (left.Type == right.Type)
        {
            return (left, right);
        }

        var (leftType, rightType) = (NotNullable(left.Type), NotNullable(right.Type));
        var type = leftType;
        if (leftType != rightType)
        {
            var (leftOrder, rightOrder) = (order(leftType), order(rightType));
            if (leftOrder < 0 || rightOrder < 0)
            {
                return (left, right);
            }

            type = leftOrder >= rightOrder ? leftType : rightType;
        }

        if (leftType != left.Type || rightType != right.Type)
        {
            type = QueryKitMetadata.Of(type).OrNull;
        }

        return (WithType(left, type), WithType(right, type));
    }

    private static Expression WithType(Expression operand, Type type) => operand.Type == type ? operand : ConversionTemplates.Convert(operand, type);

    private static Type NotNullable(Type type) => Nullable.GetUnderlyingType(type) ?? type;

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
