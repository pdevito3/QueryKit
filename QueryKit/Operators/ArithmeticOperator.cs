namespace QueryKit.Operators;

using System.Linq.Expressions;
using Trees;

/// <summary>An operator of the arithmetic in a filter, such as <c>+</c>.</summary>
public sealed class ArithmeticOperator
{
    private readonly ExpressionType _kind;

    private ArithmeticOperator(string symbol, int precedence, ExpressionType kind)
    {
        Symbol = symbol;
        Precedence = precedence;
        _kind = kind;
    }

    public string Symbol { get; }

    public int Precedence { get; }

    public static ArithmeticOperator Add { get; } = new("+", 1, ExpressionType.Add);
    public static ArithmeticOperator Subtract { get; } = new("-", 1, ExpressionType.Subtract);
    public static ArithmeticOperator Multiply { get; } = new("*", 2, ExpressionType.Multiply);
    public static ArithmeticOperator Divide { get; } = new("/", 2, ExpressionType.Divide);
    public static ArithmeticOperator Modulo { get; } = new("%", 2, ExpressionType.Modulo);

    [Obsolete("QueryKit does not use FromSymbol. The next major version removes it.")]
    public static ArithmeticOperator? FromSymbol(string symbol) => symbol switch
    {
        "+" => Add,
        "-" => Subtract,
        "*" => Multiply,
        "/" => Divide,
        "%" => Modulo,
        _ => null
    };

    public Expression GetExpression(Expression left, Expression right) => BinaryTrees.Calculate(_kind, left, right);
}
