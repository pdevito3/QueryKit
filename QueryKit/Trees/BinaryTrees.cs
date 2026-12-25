namespace QueryKit.Trees;

using System.Linq.Expressions;
using Binding;
using Generated;

/// <summary>Joins two operands. Numbers of two types take the wider type, and an operand that cannot be null becomes nullable.</summary>
internal static class BinaryTrees
{
    /// <summary>Compares with the wider type that a comparison takes. An int and a uint give a uint.</summary>
    public static Expression Compare(ExpressionType kind, Expression left, Expression right)
    {
        (left, right) = WithOneType(left, right, NumberTypes.ForComparison);
        return Join(kind, left, right);
    }

    /// <summary>Calculates with the wider type that arithmetic takes. An int and a uint give the type of the left side.</summary>
    public static Expression Calculate(ExpressionType kind, Expression left, Expression right)
    {
        (left, right) = WithArithmeticType(left, right);
        return Join(kind, left, right);
    }

    public static (Expression Left, Expression Right) WithArithmeticType(Expression left, Expression right) => WithOneType(left, right, NumberTypes.ForArithmetic);

    /// <summary>Makes a V nullable when the other operand is a V?.</summary>
    public static (Expression Left, Expression Right) WithSameNull(Expression left, Expression right)
        => WithOneType(left, right, (a, b) => a == b ? a : null);

    /// <summary>Joins two operands as they are.</summary>
    public static Expression Join(ExpressionType kind, Expression left, Expression right)
    {
        if (left.Type.IsPrimitive)
        {
            return Expression.MakeBinary(kind, left, right);
        }

        var isNullCheck = right is ConstantExpression { Value: null };
        return OperatorTemplates.Binary(kind, left, right) ?? UserOperator(kind, left.Type, right.Type, isNullCheck)?.On(left, right) ?? Expression.MakeBinary(kind, left, right);
    }

    /// <summary>Finds the operator that C# picks from the ones that the two types declare or inherit. Null when none of them fits.</summary>
    /// <param name="isNullCheck">An inherited operator can refuse a null, so a check for null looks only at the reference, as in v1.</param>
    public static UserOperator? UserOperator(ExpressionType kind, Type left, Type right, bool isNullCheck = false)
    {
        (left, right) = (NotNullable(left), NotNullable(right));
        if (left == typeof(string) || left.IsPrimitive || right.IsArray)
        {
            return null;
        }

        return Find(left) ?? (left == right ? null : Find(right));

        UserOperator? Find(Type owner)
        {
            UserOperator? best = null;
            foreach (var op in QueryKitMetadata.Of(owner).Operators)
            {
                var isInherited = op.Left != owner && op.Right != owner;
                if (op.Kind == kind && !(isNullCheck && isInherited) && Takes(op.Left, left) && Takes(op.Right, right)
                    && (best is null || Takes(best.Left, op.Left) && Takes(best.Right, op.Right)))
                {
                    best = op;
                }
            }

            return best;
        }

        static bool Takes(Type parameter, Type operand) => parameter == operand || !operand.IsValueType && operand.IsAssignableTo(parameter);
    }

    /// <summary>Converts two numbers to the type that <paramref name="wider"/> picks.</summary>
    public static (Expression Left, Expression Right) WithOneType(Expression left, Expression right, Func<Type, Type, Type?> wider)
    {
        var (leftType, rightType) = (NotNullable(left.Type), NotNullable(right.Type));
        if (wider(leftType, rightType) is not { } type || left.Type == right.Type && type == leftType)
        {
            return (left, right);
        }

        if (leftType != left.Type || rightType != right.Type)
        {
            type = QueryKitMetadata.Of(type).OrNull;
        }

        return (WithType(left, type), WithType(right, type));
    }

    private static Expression WithType(Expression operand, Type type) => operand.Type == type ? operand : ConversionTemplates.Convert(operand, type);

    private static Type NotNullable(Type type) => Nullable.GetUnderlyingType(type) ?? type;
}
