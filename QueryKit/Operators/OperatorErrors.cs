namespace QueryKit.Operators;

using System.Linq.Expressions;
using Exceptions;

/// <summary>The errors of an operator that does not accept its left or right side.</summary>
internal static class OperatorErrors
{
    public static QueryKitParsingException RefusesNull(ComparisonOperator op)
        => new($"The '{op.Operator()}' operator does not accept a null value. Use '==' or '!=' to compare with null.", QueryKitParsingReason.RefusesNull, op.Operator());

    public static QueryKitParsingException NeedsList(ComparisonOperator op)
        => new($"The {op.Operator()} operator needs a list value, for example [\"a\", \"b\"].", QueryKitParsingReason.NeedsList, op.Operator());

    public static QueryKitParsingException NeedsCollection(ComparisonOperator op)
        => new($"{(op.Value == OperatorValue.Has ? "HasType" : "DoesNotHaveType")} is only supported for collections", QueryKitParsingReason.NeedsCollection, op.Operator());

    public static QueryKitParsingException CountNeedsCollection() => new("Left expression should be of type IEnumerable<T>");

    public static QueryKitParsingException CountNeedsNumber() => new("The right expression should be of type int");

    public static QueryKitDbContextTypeException NeedsDbContext(ComparisonOperator op)
        => new($"DbContext type must be provided to use the {(op.Value == OperatorValue.SoundsLike ? "SoundsLike" : "DoesNotSoundsLike")} operator.");

    public static InvalidOperationException NotDefined(ExpressionType kind, Type left, Type right)
        => new($"The binary operator {kind} is not defined for the types '{left}' and '{right}'.");

    public static InvalidOperationException NeedsTexts(ComparisonOperator op, Type left, Type right)
        => new($"The {op.Operator()} operator cannot compare '{left}' with '{right}'.");

    public static InvalidOperationException CannotChangeCaseOfItems(ComparisonOperator op)
        => new($"The {op.Operator()} operator cannot change the case of the items of a property.");
}
