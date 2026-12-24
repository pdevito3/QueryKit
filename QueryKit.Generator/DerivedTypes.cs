namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Reads the type that a derived property returns. The property is an <c>Expression&lt;Func&lt;T, object&gt;&gt;</c>, so its real type is
/// only in the body of the lambda.
/// </summary>
internal sealed class DerivedTypes(Compilation compilation, CancellationToken cancellation)
{
    private const int MaxVariables = 3;

    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];

    public SemanticModel Model(SyntaxTree tree)
    {
        if (!_models.TryGetValue(tree, out var model))
        {
            _models.Add(tree, model = compilation.GetSemanticModel(tree));
        }

        return model;
    }

    /// <summary>The types that the lambdas in a call return. <paramref name="site"/> is the name of the method or of the new type.</summary>
    public IEnumerable<ITypeSymbol> OfCall(SyntaxNode site)
        => Arguments(site).SelectMany(argument => OfExpression(argument.Expression, MaxVariables));

    /// <summary>The type of the property that a chain such as <c>Property(x => x.Email).HasQueryName("e").HasConversion()</c> maps.</summary>
    public IEnumerable<ITypeSymbol> OfMapping(SimpleNameSyntax conversion)
    {
        var call = (conversion.Parent as MemberAccessExpressionSyntax)?.Expression as InvocationExpressionSyntax;
        while (call?.Expression is MemberAccessExpressionSyntax access)
        {
            if (access.Name.Identifier.ValueText is "Property" or "DerivedProperty")
            {
                return OfCall(access.Name);
            }

            call = access.Expression as InvocationExpressionSyntax;
        }

        return [];
    }

    private static IEnumerable<ArgumentSyntax> Arguments(SyntaxNode site)
    {
        var expression = site.Parent is MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or QualifiedNameSyntax ? site.Parent : site;
        return expression.Parent switch
        {
            InvocationExpressionSyntax call when call.Expression == expression => call.ArgumentList.Arguments,
            ObjectCreationExpressionSyntax { ArgumentList: { } list } => list.Arguments,
            _ => []
        };
    }

    private IEnumerable<ITypeSymbol> OfExpression(ExpressionSyntax expression, int variables)
    {
        var model = Model(expression.SyntaxTree);
        if (expression is LambdaExpressionSyntax lambda)
        {
            return lambda.ExpressionBody is { } body && ReturnsObject(model.GetTypeInfo(lambda, cancellation).ConvertedType)
                && model.GetTypeInfo(WithoutCast(body, model), cancellation).Type is { } type
                ? [type]
                : [];
        }

        if (variables == 0 || model.GetSymbolInfo(expression, cancellation).Symbol is not { } symbol
            || symbol is not (ILocalSymbol or IFieldSymbol or IPropertySymbol))
        {
            return [];
        }

        return symbol.DeclaringSyntaxReferences.Select(reference => Value(reference.GetSyntax(cancellation))).OfType<ExpressionSyntax>()
            .SelectMany(value => OfExpression(value, variables - 1));
    }

    private static ExpressionSyntax? Value(SyntaxNode declaration) => declaration switch
    {
        VariableDeclaratorSyntax variable => variable.Initializer?.Value,
        PropertyDeclarationSyntax property => property.ExpressionBody?.Expression ?? property.Initializer?.Value,
        _ => null
    };

    private static bool ReturnsObject(ITypeSymbol? type)
        => type is INamedTypeSymbol { Name: "Expression", TypeArguments.Length: 1 } expression
           && expression.TypeArguments[0] is INamedTypeSymbol { DelegateInvokeMethod.ReturnType.SpecialType: SpecialType.System_Object };

    private ExpressionSyntax WithoutCast(ExpressionSyntax body, SemanticModel model)
    {
        while (true)
        {
            switch (body)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    body = parenthesized.Expression;
                    break;
                case CastExpressionSyntax cast when model.GetTypeInfo(cast, cancellation).Type?.SpecialType == SpecialType.System_Object:
                    body = cast.Expression;
                    break;
                default:
                    return body;
            }
        }
    }
}
