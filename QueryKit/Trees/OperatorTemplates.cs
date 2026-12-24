namespace QueryKit.Trees;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Numerics;

/// <summary>
/// Builds the operators that the .NET types declare as methods. <c>Expression.GreaterThan</c> looks such a method up by its name,
/// and the lookup fails after trimming, so each method comes from a lambda that the C# compiler made.
/// </summary>
internal static class OperatorTemplates
{
    private static readonly Dictionary<Type, Lazy<Template[]>> ByLeft = new()
    {
        [typeof(string)] = new(StringOperators),
        [typeof(decimal)] = new(DecimalOperators),
        [typeof(DateTime)] = new(DateTimeOperators),
        [typeof(DateTimeOffset)] = new(DateTimeOffsetOperators),
        [typeof(DateOnly)] = new(DateOnlyOperators),
        [typeof(TimeOnly)] = new(TimeOnlyOperators),
        [typeof(TimeSpan)] = new(TimeSpanOperators),
        [typeof(Guid)] = new(GuidOperators),
        [typeof(Half)] = new(HalfOperators),
        [typeof(Int128)] = new(Int128Operators),
        [typeof(UInt128)] = new(UInt128Operators),
        [typeof(BigInteger)] = new(BigIntegerOperators),
    };

    /// <summary>Every template, for the test that runs them as a Native AOT app.</summary>
    internal static IEnumerable<LambdaExpression> All => ByLeft.Values.SelectMany(templates => templates.Value).Select(template => template.Lambda);

    /// <summary>
    /// Joins two operands of the same type, or of two types that have the operator, such as a date minus a date. Returns null when
    /// no .NET type declares the operator as a method.
    /// </summary>
    public static BinaryExpression? Binary(ExpressionType kind, Expression left, Expression right)
    {
        if (ByLeft.TryGetValue(NotNullable(left.Type), out var templates))
        {
            var rightType = NotNullable(right.Type);
            foreach (var template in templates.Value)
            {
                if (template.Kind == kind && template.Right == rightType)
                {
                    return Expression.MakeBinary(kind, left, right, liftToNull: false, template.Body.Method);
                }
            }
        }

        return null;
    }

    private static Type NotNullable(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    private static Template Of<TLeft, TRight, TResult>(Expression<Func<TLeft, TRight, TResult>> template)
        => new(template.Body.NodeType, typeof(TRight), (BinaryExpression)template.Body, template);

    // The C# compiler names no method for these two. Expression.NotEqual then compares references when the trimmer has removed it.
    [DynamicDependency("op_Equality", typeof(string))]
    [DynamicDependency("op_Inequality", typeof(string))]
    private static Template[] StringOperators() =>
    [
        Of<string, string, bool>((a, b) => a == b),
        Of<string, string, bool>((a, b) => a != b)
    ];

    // The trimmer removes some operators of decimal that a template names, and the publish gives no warning.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]
    private static Template[] DecimalOperators() =>
    [
        Of<decimal, decimal, bool>((a, b) => a == b),
        Of<decimal, decimal, bool>((a, b) => a != b),
        Of<decimal, decimal, bool>((a, b) => a > b),
        Of<decimal, decimal, bool>((a, b) => a >= b),
        Of<decimal, decimal, bool>((a, b) => a < b),
        Of<decimal, decimal, bool>((a, b) => a <= b),
        Of<decimal, decimal, decimal>((a, b) => a + b),
        Of<decimal, decimal, decimal>((a, b) => a - b),
        Of<decimal, decimal, decimal>((a, b) => a * b),
        Of<decimal, decimal, decimal>((a, b) => a / b),
        Of<decimal, decimal, decimal>((a, b) => a % b)
    ];

    private static Template[] DateTimeOperators() =>
    [
        Of<DateTime, DateTime, bool>((a, b) => a == b),
        Of<DateTime, DateTime, bool>((a, b) => a != b),
        Of<DateTime, DateTime, bool>((a, b) => a > b),
        Of<DateTime, DateTime, bool>((a, b) => a >= b),
        Of<DateTime, DateTime, bool>((a, b) => a < b),
        Of<DateTime, DateTime, bool>((a, b) => a <= b),
        Of<DateTime, DateTime, TimeSpan>((a, b) => a - b),
        Of<DateTime, TimeSpan, DateTime>((a, b) => a + b),
        Of<DateTime, TimeSpan, DateTime>((a, b) => a - b)
    ];

    private static Template[] DateTimeOffsetOperators() =>
    [
        Of<DateTimeOffset, DateTimeOffset, bool>((a, b) => a == b),
        Of<DateTimeOffset, DateTimeOffset, bool>((a, b) => a != b),
        Of<DateTimeOffset, DateTimeOffset, bool>((a, b) => a > b),
        Of<DateTimeOffset, DateTimeOffset, bool>((a, b) => a >= b),
        Of<DateTimeOffset, DateTimeOffset, bool>((a, b) => a < b),
        Of<DateTimeOffset, DateTimeOffset, bool>((a, b) => a <= b),
        Of<DateTimeOffset, DateTimeOffset, TimeSpan>((a, b) => a - b),
        Of<DateTimeOffset, TimeSpan, DateTimeOffset>((a, b) => a + b),
        Of<DateTimeOffset, TimeSpan, DateTimeOffset>((a, b) => a - b)
    ];

    private static Template[] DateOnlyOperators() =>
    [
        Of<DateOnly, DateOnly, bool>((a, b) => a == b),
        Of<DateOnly, DateOnly, bool>((a, b) => a != b),
        Of<DateOnly, DateOnly, bool>((a, b) => a > b),
        Of<DateOnly, DateOnly, bool>((a, b) => a >= b),
        Of<DateOnly, DateOnly, bool>((a, b) => a < b),
        Of<DateOnly, DateOnly, bool>((a, b) => a <= b)
    ];

    private static Template[] TimeOnlyOperators() =>
    [
        Of<TimeOnly, TimeOnly, bool>((a, b) => a == b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a != b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a > b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a >= b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a < b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a <= b),
        Of<TimeOnly, TimeOnly, TimeSpan>((a, b) => a - b)
    ];

    private static Template[] TimeSpanOperators() =>
    [
        Of<TimeSpan, TimeSpan, bool>((a, b) => a == b),
        Of<TimeSpan, TimeSpan, bool>((a, b) => a != b),
        Of<TimeSpan, TimeSpan, bool>((a, b) => a > b),
        Of<TimeSpan, TimeSpan, bool>((a, b) => a >= b),
        Of<TimeSpan, TimeSpan, bool>((a, b) => a < b),
        Of<TimeSpan, TimeSpan, bool>((a, b) => a <= b),
        Of<TimeSpan, TimeSpan, TimeSpan>((a, b) => a + b),
        Of<TimeSpan, TimeSpan, TimeSpan>((a, b) => a - b),
        Of<TimeSpan, double, TimeSpan>((a, b) => a * b),
        Of<TimeSpan, double, TimeSpan>((a, b) => a / b),
        Of<TimeSpan, TimeSpan, double>((a, b) => a / b)
    ];

    private static Template[] GuidOperators() =>
    [
        Of<Guid, Guid, bool>((a, b) => a == b),
        Of<Guid, Guid, bool>((a, b) => a != b),
        Of<Guid, Guid, bool>((a, b) => a > b),
        Of<Guid, Guid, bool>((a, b) => a >= b),
        Of<Guid, Guid, bool>((a, b) => a < b),
        Of<Guid, Guid, bool>((a, b) => a <= b)
    ];

    private static Template[] HalfOperators() =>
    [
        Of<Half, Half, bool>((a, b) => a == b),
        Of<Half, Half, bool>((a, b) => a != b),
        Of<Half, Half, bool>((a, b) => a > b),
        Of<Half, Half, bool>((a, b) => a >= b),
        Of<Half, Half, bool>((a, b) => a < b),
        Of<Half, Half, bool>((a, b) => a <= b),
        Of<Half, Half, Half>((a, b) => a + b),
        Of<Half, Half, Half>((a, b) => a - b),
        Of<Half, Half, Half>((a, b) => a * b),
        Of<Half, Half, Half>((a, b) => a / b),
        Of<Half, Half, Half>((a, b) => a % b)
    ];

    private static Template[] Int128Operators() =>
    [
        Of<Int128, Int128, bool>((a, b) => a == b),
        Of<Int128, Int128, bool>((a, b) => a != b),
        Of<Int128, Int128, bool>((a, b) => a > b),
        Of<Int128, Int128, bool>((a, b) => a >= b),
        Of<Int128, Int128, bool>((a, b) => a < b),
        Of<Int128, Int128, bool>((a, b) => a <= b),
        Of<Int128, Int128, Int128>((a, b) => a + b),
        Of<Int128, Int128, Int128>((a, b) => a - b),
        Of<Int128, Int128, Int128>((a, b) => a * b),
        Of<Int128, Int128, Int128>((a, b) => a / b),
        Of<Int128, Int128, Int128>((a, b) => a % b)
    ];

    private static Template[] UInt128Operators() =>
    [
        Of<UInt128, UInt128, bool>((a, b) => a == b),
        Of<UInt128, UInt128, bool>((a, b) => a != b),
        Of<UInt128, UInt128, bool>((a, b) => a > b),
        Of<UInt128, UInt128, bool>((a, b) => a >= b),
        Of<UInt128, UInt128, bool>((a, b) => a < b),
        Of<UInt128, UInt128, bool>((a, b) => a <= b),
        Of<UInt128, UInt128, UInt128>((a, b) => a + b),
        Of<UInt128, UInt128, UInt128>((a, b) => a - b),
        Of<UInt128, UInt128, UInt128>((a, b) => a * b),
        Of<UInt128, UInt128, UInt128>((a, b) => a / b),
        Of<UInt128, UInt128, UInt128>((a, b) => a % b)
    ];

    private static Template[] BigIntegerOperators() =>
    [
        Of<BigInteger, BigInteger, bool>((a, b) => a == b),
        Of<BigInteger, BigInteger, bool>((a, b) => a != b),
        Of<BigInteger, BigInteger, bool>((a, b) => a > b),
        Of<BigInteger, BigInteger, bool>((a, b) => a >= b),
        Of<BigInteger, BigInteger, bool>((a, b) => a < b),
        Of<BigInteger, BigInteger, bool>((a, b) => a <= b),
        Of<BigInteger, BigInteger, BigInteger>((a, b) => a + b),
        Of<BigInteger, BigInteger, BigInteger>((a, b) => a - b),
        Of<BigInteger, BigInteger, BigInteger>((a, b) => a * b),
        Of<BigInteger, BigInteger, BigInteger>((a, b) => a / b),
        Of<BigInteger, BigInteger, BigInteger>((a, b) => a % b)
    ];

    private readonly record struct Template(ExpressionType Kind, Type Right, BinaryExpression Body, LambdaExpression Lambda);
}
