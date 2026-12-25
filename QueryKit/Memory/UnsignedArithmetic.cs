namespace QueryKit.Memory;

using System.Linq.Expressions;

/// <summary>Arithmetic with a ulong. A decimal holds a negative result and a fraction, and a result above the largest decimal becomes that decimal.</summary>
internal static class UnsignedArithmetic
{
    // Below the largest decimal, because the estimate is not exact
    private const double Largest = 7.9e28;

    public static decimal Calculate(ExpressionType kind, decimal a, decimal b) => kind switch
    {
        ExpressionType.Add => Add(a, b),
        ExpressionType.Subtract => Subtract(a, b),
        ExpressionType.Multiply => Multiply(a, b),
        ExpressionType.Divide => Divide(a, b),
        _ => Modulo(a, b)
    };

    public static BinaryExpression Join(ExpressionType kind, Expression left, Expression right)
    {
        Expression<Func<decimal, decimal, decimal>> template = kind switch
        {
            ExpressionType.Add => (a, b) => Add(a, b),
            ExpressionType.Subtract => (a, b) => Subtract(a, b),
            ExpressionType.Multiply => (a, b) => Multiply(a, b),
            ExpressionType.Divide => (a, b) => Divide(a, b),
            _ => (a, b) => Modulo(a, b)
        };
        return Expression.MakeBinary(kind, left, right, liftToNull: false, ((MethodCallExpression)template.Body).Method);
    }

    /// <summary>Converts a float or a double that arithmetic with a ulong gave. NaN throws, as it does for each double.</summary>
    public static UnaryExpression ToDecimal(Expression number, Type type)
    {
        LambdaExpression template = number.Type == typeof(float) || number.Type == typeof(float?)
            ? (Expression<Func<float, decimal>>)(a => ToDecimal(a))
            : (Expression<Func<double, decimal>>)(a => ToDecimal(a));
        return Expression.Convert(number, type, ((MethodCallExpression)template.Body).Method);
    }

    /// <summary>Gives the decimal that replaces a number that is too large. Null when the number is not too large.</summary>
    public static decimal? Limit(double estimate) => estimate >= Largest ? decimal.MaxValue : estimate <= -Largest ? decimal.MinValue : null;

    private static decimal ToDecimal(float number) => Limit(number) ?? (decimal)number;

    private static decimal ToDecimal(double number) => Limit(number) ?? (decimal)number;

    private static decimal Add(decimal a, decimal b) => Limit((double)a + (double)b) ?? a + b;

    private static decimal Subtract(decimal a, decimal b) => Limit((double)a - (double)b) ?? a - b;

    private static decimal Multiply(decimal a, decimal b) => Limit((double)a * (double)b) ?? a * b;

    // A division by zero throws, as it does for a ulong
    private static decimal Divide(decimal a, decimal b) => b == 0 ? a / b : Limit((double)a / (double)b) ?? a / b;

    private static decimal Modulo(decimal a, decimal b) => a % b;
}
