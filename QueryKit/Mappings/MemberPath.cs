namespace QueryKit;

using System.Linq.Expressions;

// Reads the path of a mapping lambda such as x => x.Address.City.
internal static class MemberPath
{
    public static string Of(Expression? expression)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));

        switch (expression.NodeType)
        {
            case ExpressionType.Call:
                var call = (MethodCallExpression)expression;
                if (call.Method.DeclaringType == typeof(Enumerable) && call.Method.Name == "Select" ||
                    call.Method.DeclaringType == typeof(Queryable) && call.Method.Name == "Select" ||
                    call.Method.DeclaringType == typeof(Enumerable) && call.Method.Name == "SelectMany" ||
                    call.Method.DeclaringType == typeof(Queryable) && call.Method.Name == "SelectMany")
                {
                    var propertyPath = Of(call.Arguments[1]);
                    var prevPath = Of(call.Arguments[0]);
                    return $"{prevPath}.{propertyPath}";
                }
                else
                {
                    // Handle general method calls
                    var argumentsList = new List<string>();
                    foreach (var arg in call.Arguments)
                    {
                        argumentsList.Add(arg != null ? Of(arg) : "null");
                    }
                    var argumentsString = string.Join(", ", argumentsList);

                    if (call.Object != null)
                    {
                        // Instance method call
                        var callObjectPath = Of(call.Object);
                        return $"{callObjectPath}.{call.Method.Name}({argumentsString})";
                    }
                    else
                    {
                        // Static method call
                        return $"{call.Method.DeclaringType?.Name}.{call.Method.Name}({argumentsString})";
                    }
                }
            case ExpressionType.Lambda:
                var lambda = (LambdaExpression)expression;
                return Of(lambda.Body);
            case ExpressionType.Convert:
                var unary = (UnaryExpression)expression;
                return unary.Operand != null ? Of(unary.Operand) : "null";
            case ExpressionType.MemberAccess:
                var memberExpression = (MemberExpression)expression;
                if (memberExpression?.Expression == null)
                    return memberExpression?.Member?.Name ?? "null";
                return memberExpression.Expression.NodeType == ExpressionType.Parameter
                    ? memberExpression.Member.Name
                    : $"{Of(memberExpression.Expression)}.{memberExpression.Member?.Name}";
            case ExpressionType.Add:
            case ExpressionType.Subtract:
            case ExpressionType.Multiply:
            case ExpressionType.Divide:
            case ExpressionType.Modulo:
            case ExpressionType.And:
            case ExpressionType.Or:
            case ExpressionType.AndAlso:
            case ExpressionType.OrElse:
            case ExpressionType.GreaterThan:
            case ExpressionType.LessThan:
            case ExpressionType.GreaterThanOrEqual:
            case ExpressionType.LessThanOrEqual:
            case ExpressionType.Equal:
            case ExpressionType.NotEqual:
            case ExpressionType.AddChecked:
            case ExpressionType.MultiplyChecked:
            case ExpressionType.SubtractChecked:
                var binary = (BinaryExpression)expression;
                var left = binary.Left != null ? Of(binary.Left) : "null";
                var right = binary.Right != null ? Of(binary.Right) : "null";
                var op = GetOperator(binary.NodeType);
                return $"{left} {op} {right}";
            case ExpressionType.Constant:
                var constant = (ConstantExpression)expression;
                return constant.Value?.ToString() ?? "";
            
            case ExpressionType.Conditional:
                var conditional = (ConditionalExpression)expression;
                var test = conditional.Test != null ? Of(conditional.Test) : "null";
                var ifTrue = conditional.IfTrue != null ? Of(conditional.IfTrue) : "null";
                var ifFalse = conditional.IfFalse != null ? Of(conditional.IfFalse) : "null";
                return $"({test}) ? ({ifTrue}) : ({ifFalse})";
            
            case ExpressionType.New:
                var newExpression = (NewExpression)expression;
                var arguments = newExpression.Arguments.Select(arg => arg != null ? Of(arg) : "null");
                return newExpression.Constructor != null
                    ? $"{newExpression.Constructor.DeclaringType?.Name}({string.Join(", ", arguments)})"
                    : $"new({string.Join(", ", arguments)})";
            
            case ExpressionType.Invoke:
                var invocation = (InvocationExpression)expression;
                var invocationArguments = invocation.Arguments.Select(arg => arg != null ? Of(arg) : "null");
                var invocationExpr = invocation.Expression != null ? Of(invocation.Expression) : "null";
                return $"{invocationExpr}({string.Join(", ", invocationArguments)})";
            
            case ExpressionType.ListInit:
                var listInit = (ListInitExpression)expression;
                var newExpr = Of(listInit.NewExpression);
                var initializers = listInit.Initializers.Select(init => string.Join(", ", init.Arguments.Select(Of)));
                return $"{newExpr} {{ {string.Join(", ", initializers)} }}";
            
            case ExpressionType.MemberInit:
                var memberInit = (MemberInitExpression)expression;
                var newExpressionPath = Of(memberInit.NewExpression);
                var bindings = memberInit.Bindings.Select(binding => $"{binding.Member.Name} = {Of(((MemberAssignment)binding).Expression)}");
                return $"{newExpressionPath} {{ {string.Join(", ", bindings)} }}";


            case ExpressionType.ArrayLength:
                var unaryArrayLength = (UnaryExpression)expression;
                return $"Length({Of(unaryArrayLength.Operand)})";

            case ExpressionType.ArrayIndex:
                var binaryArrayIndex = (BinaryExpression)expression;
                return $"{Of(binaryArrayIndex.Left)}[{Of(binaryArrayIndex.Right)}]";

            case ExpressionType.TypeAs:
            case ExpressionType.TypeIs:
                var typeBinary = (TypeBinaryExpression)expression;
                return $"{Of(typeBinary.Expression)} is {typeBinary.TypeOperand.Name}";

            case ExpressionType.Coalesce:
                var binaryCoalesce = (BinaryExpression)expression;
                return $"{Of(binaryCoalesce.Left)} ?? {Of(binaryCoalesce.Right)}";

            case ExpressionType.Block:
                var block = (BlockExpression)expression;
                var blockExpressions = block.Expressions.Select(Of);
                return $"{{ {string.Join("; ", blockExpressions)} }}";

            case ExpressionType.Throw:
                var unaryThrow = (UnaryExpression)expression;
                return $"throw {Of(unaryThrow.Operand)}";

            case ExpressionType.Try:
                var tryExpression = (TryExpression)expression;
                var body = Of(tryExpression.Body);
                var handlers = string.Join(" ", tryExpression.Handlers.Select(handler => $"catch ({handler.Test.Name}) {{ {Of(handler.Body)} }}"));
                var @finally = tryExpression.Finally != null ? $"finally {{ {Of(tryExpression.Finally)} }}" : "";
                return $"try {{ {body} }} {handlers} {@finally}";

            case ExpressionType.Index:
                var index = (IndexExpression)expression;
                var objectPath = Of(index.Object);
                var argumentsPath = string.Join(", ", index.Arguments.Select(Of));
                return $"{objectPath}[{argumentsPath}]";

            case ExpressionType.NewArrayInit:
                var newArrayInit = (NewArrayExpression)expression;
                var arrayInitElements = newArrayInit.Expressions.Select(Of);
                return $"new {newArrayInit.Type.GetElementType()?.Name}[] {{ {string.Join(", ", arrayInitElements)} }}";

            case ExpressionType.NewArrayBounds:
                var newArrayBounds = (NewArrayExpression)expression;
                var arrayBounds = newArrayBounds.Expressions.Select(Of);
                return $"new {newArrayBounds.Type.GetElementType()?.Name}[{string.Join(", ", arrayBounds)}]";

            default:
                throw new NotSupportedException($"Expression type '{expression.NodeType}' is not supported.");
        }
    }

    private static string GetOperator(ExpressionType nodeType)
    {
        return nodeType switch
        {
            ExpressionType.Add => "+",
            ExpressionType.Subtract => "-",
            ExpressionType.Multiply => "*",
            ExpressionType.Divide => "/",
            ExpressionType.Modulo => "%",
            ExpressionType.And => "&",
            ExpressionType.Or => "|",
            ExpressionType.AndAlso => "&&",
            ExpressionType.OrElse => "||",
            ExpressionType.GreaterThan => ">",
            ExpressionType.LessThan => "<",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThanOrEqual => "<=",
            ExpressionType.Equal => "==",
            ExpressionType.NotEqual => "!=",
            _ => throw new NotSupportedException($"Operator for expression type '{nodeType}' is not supported.")
        };
    }
}
