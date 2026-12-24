namespace QueryKit.Trees;

using System.Linq.Expressions;
using Configuration;
using Operators;

/// <summary>Calls the methods of string and of Guid that a filter needs.</summary>
internal static class TextTrees
{
    public static readonly ConstantExpression Null = Expression.Constant(null, typeof(string));

    private static readonly MethodCallExpression ContainsCall = Template<string, bool>(text => text.Contains(""));
    private static readonly MethodCallExpression StartsWithCall = Template<string, bool>(text => text.StartsWith(""));
    private static readonly MethodCallExpression EndsWithCall = Template<string, bool>(text => text.EndsWith(""));
    private static readonly MethodCallExpression ToLowerCall = Template<string, string>(text => text.ToLower());
    private static readonly MethodCallExpression ToUpperCall = Template<string, string>(text => text.ToUpper());
    private static readonly MethodCallExpression GuidTextCall = Template<Guid, string>(guid => guid.ToString());
    private static readonly MemberExpression HasValue = Member<bool>(guid => guid.HasValue);
    private static readonly MemberExpression Value = Member<Guid>(guid => guid!.Value);

    /// <summary>Compares two texts with a text operator, and does not look at null or at a negative operator.</summary>
    public static Expression Match(ComparisonOperator op, Expression text, Expression value)
    {
        var template = op.Value switch
        {
            OperatorValue.Contains or OperatorValue.NotContains => ContainsCall,
            OperatorValue.StartsWith or OperatorValue.NotStartsWith => StartsWithCall,
            _ => EndsWithCall
        };
        return Expression.Call(text, template.Method, value);
    }

    public static Expression WithCase(Expression text, CaseInsensitiveMode mode)
        => Expression.Call(text, (mode == CaseInsensitiveMode.Upper ? ToUpperCall : ToLowerCall).Method);

    /// <summary>The text of a Guid, or null for a <c>Guid?</c> that is null.</summary>
    public static Expression OfGuid(Expression guid)
        => guid.Type == typeof(Guid)
            ? Expression.Call(guid, GuidTextCall.Method)
            : Expression.Condition(HasValue.Update(guid), Expression.Call(Value.Update(guid), GuidTextCall.Method), Null);

    /// <summary>The texts of a collection of Guids.</summary>
    public static Expression OfGuids(Expression guids, Type type)
    {
        var guid = Expression.Parameter(type, "g");
        return type == typeof(Guid)
            ? MemberCalls<Guid, string>.Select(guids, OfGuid(guid), guid)
            : MemberCalls<Guid?, string>.Select(guids, OfGuid(guid), guid);
    }

    private static MethodCallExpression Template<T, TResult>(Expression<Func<T, TResult>> template) => (MethodCallExpression)template.Body;

    private static MemberExpression Member<TResult>(Expression<Func<Guid?, TResult>> template) => (MemberExpression)template.Body;
}
