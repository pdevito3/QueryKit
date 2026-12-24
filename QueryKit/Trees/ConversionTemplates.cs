namespace QueryKit.Trees;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

/// <summary>Converts a number to decimal, the only conversion of the arithmetic that is a method and not an instruction.</summary>
internal static class ConversionTemplates
{
    private static readonly Lazy<LambdaExpression[]> Templates = new(ToDecimals);

    internal static IEnumerable<LambdaExpression> All => Templates.Value;

    /// <summary>Converts to <paramref name="type"/>, which is a decimal or a decimal? when the operand is another number.</summary>
    public static UnaryExpression Convert(Expression operand, Type type)
    {
        var from = Nullable.GetUnderlyingType(operand.Type) ?? operand.Type;
        if ((Nullable.GetUnderlyingType(type) ?? type) == typeof(decimal))
        {
            foreach (var template in Templates.Value)
            {
                if (template.Parameters[0].Type == from)
                {
                    return Expression.Convert(operand, type, ((UnaryExpression)template.Body).Method);
                }
            }
        }

        return Expression.Convert(operand, type);
    }

    private static LambdaExpression Of<TFrom>(Expression<Func<TFrom, decimal>> template) => template;

    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]
    private static LambdaExpression[] ToDecimals() =>
    [
        Of<byte>(a => a),
        Of<sbyte>(a => a),
        Of<short>(a => a),
        Of<ushort>(a => a),
        Of<int>(a => a),
        Of<uint>(a => a),
        Of<long>(a => a),
        Of<ulong>(a => a),
        Of<float>(a => (decimal)a),
        Of<double>(a => (decimal)a)
    ];
}
