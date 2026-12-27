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

    public static (Type Left, Type Right) WithSameNull(Type left, Type right)
        => left == right || NotNullable(left) != NotNullable(right) ? (left, right) : NotNullable(left) == left ? (right, right) : (left, left);

    /// <summary>Joins two operands as they are.</summary>
    public static Expression Join(ExpressionType kind, Expression left, Expression right)
    {
        if (left.Type.IsPrimitive && right.Type.IsPrimitive)
        {
            return Expression.MakeBinary(kind, left, right);
        }

        var isNullCheck = right is ConstantExpression { Value: null };
        return OperatorTemplates.Binary(kind, left, right) ?? UserOperator(kind, left.Type, right.Type, isNullCheck)?.On(left, right) ?? Expression.MakeBinary(kind, left, right);
    }

    /// <summary>Finds the operator that takes the two types as they are, or else the one that C# lifts to two nullable types. Null when none of them fits.</summary>
    /// <param name="isNullCheck">An inherited operator can refuse a null, so a check for null looks only at the reference, as in v1.</param>
    public static UserOperator? UserOperator(ExpressionType kind, Type left, Type right, bool isNullCheck = false)
    {
        var (leftValue, rightValue) = (NotNullable(left), NotNullable(right));
        var ofLeft = OperatorsOf(leftValue);
        var ofRight = leftValue == rightValue ? ofLeft : OperatorsOf(rightValue);
        if (ofLeft.Length == 0 && ofRight.Length == 0)
        {
            return null;
        }

        return Find(left, right) ?? (left != leftValue && right != rightValue && Find(leftValue, rightValue) is { Call.CanLift: true } lifted ? lifted : null);

        // v1 looked at the operators that the left type declares, and then at the ones of the right type. C# also takes the inherited ones.
        UserOperator? Find(Type a, Type b)
        {
            var declared = Best(ofLeft, leftValue, isInherited: false, null, a, b) ?? Best(ofRight, rightValue, isInherited: false, null, a, b);
            return isNullCheck ? declared
                : Best(ofRight, rightValue, isInherited: true, Best(ofLeft, leftValue, isInherited: true, declared, a, b), a, b);
        }

        UserOperator? Best(UserOperator[] operators, Type owner, bool isInherited, UserOperator? best, Type a, Type b)
        {
            foreach (var op in operators)
            {
                if (op.Kind == kind && isInherited == (NotNullable(op.Left) != owner && NotNullable(op.Right) != owner) && Takes(op.Left, a) && Takes(op.Right, b)
                    && (best is null || Takes(best.Left, op.Left) && Takes(best.Right, op.Right)))
                {
                    best = op;
                }
            }

            return best;
        }

        static UserOperator[] OperatorsOf(Type owner)
            => owner.IsPrimitive || owner.IsArray || owner == typeof(string) ? [] : QueryKitMetadata.Of(owner).Operators;

        static bool Takes(Type parameter, Type operand) => parameter == operand || !operand.IsValueType && operand.IsAssignableTo(parameter);
    }

    /// <summary>True for a <c>V</c> whose operator takes two <c>V?</c>, so C# does not lift the operator of the <c>V</c>.</summary>
    public static bool HasNullableOperator(ExpressionType kind, TypeShape shape)
    {
        foreach (var op in shape.Operators)
        {
            if (op.Kind == kind && op.Left != shape.Type && op.Left == shape.OrNull && op.Right == op.Left)
            {
                return true;
            }
        }

        return false;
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
