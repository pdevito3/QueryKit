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
    private static readonly Dictionary<Type, Lazy<LambdaExpression[]>> ByLeft = new()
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
    internal static IEnumerable<LambdaExpression> All => ByLeft.Values.SelectMany(templates => templates.Value);

    /// <summary>Joins two operands of the same type, or of two types that have the operator, such as a date minus a date.</summary>
    public static BinaryExpression Binary(ExpressionType kind, Expression left, Expression right)
        => Find(kind, NotNullable(left.Type), NotNullable(right.Type)) is { } template
            ? Expression.MakeBinary(kind, left, right, liftToNull: false, template.Method)
            : Expression.MakeBinary(kind, left, right);

    private static BinaryExpression? Find(ExpressionType kind, Type left, Type right)
    {
        if (ByLeft.TryGetValue(left, out var templates))
        {
            foreach (var template in templates.Value)
            {
                if (template.Body is BinaryExpression body && body.NodeType == kind && template.Parameters[1].Type == right)
                {
                    return body;
                }
            }
        }

        return null;
    }

    private static Type NotNullable(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    private static LambdaExpression Of<TLeft, TRight, TResult>(Expression<Func<TLeft, TRight, TResult>> template) => template;

    // The C# compiler names no method for these two. Expression.NotEqual then compares references when the trimmer has removed it.
    [DynamicDependency("op_Equality", typeof(string))]
    [DynamicDependency("op_Inequality", typeof(string))]
    private static LambdaExpression[] StringOperators() =>
    [
        Of<string, string, bool>((a, b) => a == b),
        Of<string, string, bool>((a, b) => a != b)
    ];

    // The trimmer removes some operators of decimal that a template names, and the publish gives no warning.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]
    private static LambdaExpression[] DecimalOperators() =>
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

    private static LambdaExpression[] DateTimeOperators() =>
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

    private static LambdaExpression[] DateTimeOffsetOperators() =>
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

    private static LambdaExpression[] DateOnlyOperators() =>
    [
        Of<DateOnly, DateOnly, bool>((a, b) => a == b),
        Of<DateOnly, DateOnly, bool>((a, b) => a != b),
        Of<DateOnly, DateOnly, bool>((a, b) => a > b),
        Of<DateOnly, DateOnly, bool>((a, b) => a >= b),
        Of<DateOnly, DateOnly, bool>((a, b) => a < b),
        Of<DateOnly, DateOnly, bool>((a, b) => a <= b)
    ];

    private static LambdaExpression[] TimeOnlyOperators() =>
    [
        Of<TimeOnly, TimeOnly, bool>((a, b) => a == b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a != b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a > b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a >= b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a < b),
        Of<TimeOnly, TimeOnly, bool>((a, b) => a <= b),
        Of<TimeOnly, TimeOnly, TimeSpan>((a, b) => a - b)
    ];

    private static LambdaExpression[] TimeSpanOperators() =>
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

    private static LambdaExpression[] GuidOperators() =>
    [
        Of<Guid, Guid, bool>((a, b) => a == b),
        Of<Guid, Guid, bool>((a, b) => a != b),
        Of<Guid, Guid, bool>((a, b) => a > b),
        Of<Guid, Guid, bool>((a, b) => a >= b),
        Of<Guid, Guid, bool>((a, b) => a < b),
        Of<Guid, Guid, bool>((a, b) => a <= b)
    ];

    private static LambdaExpression[] HalfOperators() =>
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

    private static LambdaExpression[] Int128Operators() =>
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

    private static LambdaExpression[] UInt128Operators() =>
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

    private static LambdaExpression[] BigIntegerOperators() =>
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
}
