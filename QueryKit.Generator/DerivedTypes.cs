namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Reads the type that a derived property returns. The property is an <c>Expression&lt;Func&lt;T, object&gt;&gt;</c>, so its real type is
/// only in the body of the lambda.
/// </summary>
internal sealed class DerivedTypes(Compilation compilation, CancellationToken cancellation)
{
    private const int MaxVariables = 3;

    private readonly Dictionary<SyntaxTree, SemanticModel> _models = [];
    private readonly Dictionary<ITypeSymbol, ITypeSymbol[]?> _searches = new(SymbolEqualityComparer.Default);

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
        => Arguments(site).SelectMany(argument => OfExpression(argument.Expression, MaxVariables) ?? []);

    /// <summary>As <see cref="OfCall"/>. When the call gets its lambda in a way that is hard to follow, each lambda of the project counts.</summary>
    /// <param name="isComplete">False when the lambda is in no source of the project.</param>
    public List<ITypeSymbol> OfDerivedProperty(SyntaxNode site, out bool isComplete)
    {
        var types = new List<ITypeSymbol>();
        isComplete = true;
        foreach (var argument in Arguments(site).Select(argument => argument.Expression))
        {
            var found = OfExpression(argument, MaxVariables)?.ToArray();
            if (found is null && RowOf(Model(argument.SyntaxTree).GetTypeInfo(argument, cancellation).ConvertedType) is { } row)
            {
                found = IsInReference(argument) ? null : Search(row);
                isComplete &= found is not null;
            }

            types.AddRange(found ?? []);
        }

        return types;
    }

    /// <summary>The types that the lambdas of the project return for a row. Null when the project has no such lambda.</summary>
    private ITypeSymbol[]? Search(ITypeSymbol row)
    {
        if (_searches.TryGetValue(row, out var known))
        {
            return known;
        }

        var members = row.Variables().Any() ? null : new HashSet<string>(StringComparer.Ordinal);
        for (var level = row; level is not null; level = level.BaseType)
        {
            members?.UnionWith(level.GetMembers().Concat(level.AllInterfaces.SelectMany(type => type.GetMembers())).Select(member => member.Name));
        }

        var lambdas = (from tree in compilation.SyntaxTrees
                       from lambda in NameIndex.Of(tree).Lambdas
                       where members is null || lambda.Reads.All(members.Contains)
                       select (lambda.IsMember, Node: lambda.Find(tree))).ToArray();
        var types = lambdas.Where(lambda => !lambda.IsMember && IsFor(lambda.Node)).SelectMany(lambda => OfLambda(lambda.Node)).ToArray();

        // The walk from the row finds the type of each member, so one such lambda is enough to know that the project has the lambda.
        var isFound = types.Length > 0 || lambdas.Any(lambda => lambda.IsMember && IsFor(lambda.Node));
        return _searches[row] = isFound ? types : null;

        bool IsFor(LambdaExpressionSyntax lambda)
            => RowOf(Model(lambda.SyntaxTree).GetTypeInfo(lambda, cancellation).ConvertedType) is { } type && IsRow(type, row);
    }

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

    /// <summary>The type of the first argument of a call. Null when it is dynamic.</summary>
    public ITypeSymbol? RowsOf(SyntaxNode site)
        => Arguments(site).FirstOrDefault() is { } rows && Model(site.SyntaxTree).GetTypeInfo(rows.Expression, cancellation).Type is { TypeKind: not TypeKind.Dynamic } type ? type : null;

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

    /// <summary>Null when the expression is not a lambda, and not a variable that always has one lambda.</summary>
    private IEnumerable<ITypeSymbol>? OfExpression(ExpressionSyntax expression, int variables)
    {
        if (expression is LambdaExpressionSyntax lambda)
        {
            return OfLambda(lambda);
        }

        return variables > 0
               && Model(expression.SyntaxTree).GetSymbolInfo(expression, cancellation).Symbol is { Kind: SymbolKind.Local or SymbolKind.Field or SymbolKind.Property } variable
               && variable.DeclaringSyntaxReferences.Length == 1
               && Value(variable.DeclaringSyntaxReferences[0].GetSyntax(cancellation)) is { } value && !IsAssigned(variable.Name)
            ? OfExpression(value, variables - 1)
            : null;
    }

    private IEnumerable<ITypeSymbol> OfLambda(LambdaExpressionSyntax lambda)
        => lambda.ExpressionBody is { } body && RowOf(Model(lambda.SyntaxTree).GetTypeInfo(lambda, cancellation).ConvertedType) is not null
            && Model(lambda.SyntaxTree).GetTypeInfo(WithoutCast(body, Model(lambda.SyntaxTree)), cancellation).Type is { } type
            ? [type]
            : [];

    // The name of another variable gives true too. The search through every lambda then finds this one as well.
    private bool IsAssigned(string name)
        => compilation.SyntaxTrees.SelectMany(tree => NameIndex.Of(tree).Find(tree, name))
            .Select(node => node.Parent is MemberAccessExpressionSyntax access && access.Name == node ? access : (ExpressionSyntax)node)
            .Any(node => node.Parent is AssignmentExpressionSyntax assignment && assignment.Left == node
                         || node.Parent is ArgumentSyntax { RefKindKeyword.RawKind: not (int)SyntaxKind.None });

    private bool IsInReference(ExpressionSyntax expression)
        => Model(expression.SyntaxTree).GetSymbolInfo(expression, cancellation).Symbol is { Kind: SymbolKind.Field or SymbolKind.Property or SymbolKind.Method } member
           && !member.ContainingAssembly.Is(compilation.Assembly) && !member.ContainingNamespace.IsIn("System");

    // A generic helper can pass the lambda on, and then the row is still a type parameter in one of the two places.
    private static bool IsRow(ITypeSymbol lambda, ITypeSymbol row) => lambda.Is(row) || lambda.Variables().Concat(row.Variables()).Any();

    private static ExpressionSyntax? Value(SyntaxNode declaration) => declaration switch
    {
        VariableDeclaratorSyntax variable => variable.Initializer?.Value,
        PropertyDeclarationSyntax property => property.ExpressionBody?.Expression ?? property.Initializer?.Value,
        _ => null
    };

    /// <summary>The <c>T</c> of an <c>Expression&lt;Func&lt;T, object&gt;&gt;</c>.</summary>
    private static ITypeSymbol? RowOf(ITypeSymbol? type)
        => type is INamedTypeSymbol { Name: "Expression", TypeArguments.Length: 1 } expression
           && expression.TypeArguments[0] is INamedTypeSymbol { DelegateInvokeMethod: { ReturnType.SpecialType: SpecialType.System_Object, Parameters.Length: 1 } function }
            ? function.Parameters[0].Type
            : null;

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
