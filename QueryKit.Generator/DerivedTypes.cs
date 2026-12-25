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
    private const int MaxSteps = 3;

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
        => DerivedArguments(site).SelectMany(argument => Sources(argument.Value, MaxSteps)).OfType<LambdaExpressionSyntax>().SelectMany(OfLambda);

    /// <summary>As <see cref="OfCall"/>. When the call gets its lambda in a way that is hard to follow, each lambda of the project counts.</summary>
    /// <param name="isComplete">False when the lambda is in no source of the project.</param>
    public List<ITypeSymbol> OfDerivedProperty(SyntaxNode site, out bool isComplete)
    {
        var types = new List<ITypeSymbol>();
        isComplete = true;
        foreach (var (argument, row) in DerivedArguments(site))
        {
            foreach (var source in Sources(argument, MaxSteps))
            {
                var found = source is LambdaExpressionSyntax lambda ? OfLambda(lambda) : IsInReference(source, MaxSteps) ? null : Search(row);

                // The row of a generic method is open. The callers have the lambda, and each of them is a use to read.
                isComplete &= found is not null || (row.Variables().Any() && Model(source.SyntaxTree).GetSymbolInfo(source, cancellation).Symbol is IParameterSymbol);
                types.AddRange(found ?? []);
            }
        }

        return types;
    }

    private IEnumerable<(ExpressionSyntax Value, ITypeSymbol Row)> DerivedArguments(SyntaxNode site)
        => from argument in Arguments(site)
           let row = RowOf(Model(site.SyntaxTree).GetTypeInfo(argument.Expression, cancellation).ConvertedType)
           where row is not null
           select (argument.Expression, row);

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

    /// <summary>The expressions that can give the value of another one, as far as the code shows them.</summary>
    private IEnumerable<ExpressionSyntax> Sources(ExpressionSyntax expression, int steps)
    {
        ExpressionSyntax[] parts = expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => [parenthesized.Expression],
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } suppressed => [suppressed.Operand],
            ConditionalExpressionSyntax conditional => [conditional.WhenTrue, conditional.WhenFalse],
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce => [coalesce.Left, coalesce.Right],
            SwitchExpressionSyntax choice => [.. choice.Arms.Select(arm => arm.Expression)],
            _ => []
        };
        if (parts.Length > 0)
        {
            return parts.SelectMany(part => Sources(part, steps));
        }

        return steps > 0 && expression is not LambdaExpressionSyntax
               && Model(expression.SyntaxTree).GetSymbolInfo(expression, cancellation).Symbol is
                   { IsVirtual: false, IsOverride: false, Kind: SymbolKind.Local or SymbolKind.Field or SymbolKind.Property or SymbolKind.Method } symbol
               && symbol.DeclaringSyntaxReferences.Length == 1
               && Values(symbol.DeclaringSyntaxReferences[0].GetSyntax(cancellation)).ToArray() is { Length: > 0 } values && !IsAssigned(symbol.Name)
            ? values.SelectMany(value => Sources(value, steps - 1))
            : [expression];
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

    // For Rules.All["level"], the indexer is a framework member, and Rules says where the lambda is.
    private bool IsInReference(ExpressionSyntax expression, int steps)
        => Model(expression.SyntaxTree).GetSymbolInfo(expression, cancellation).Symbol is { Kind: SymbolKind.Field or SymbolKind.Property or SymbolKind.Method } member
           && !member.ContainingAssembly.Is(compilation.Assembly)
           && (!member.ContainingNamespace.IsIn("System")
               || (Owner(expression) is { } owner && Sources(owner, steps).Any(source => source != expression && IsInReference(source, steps - 1))));

    private static ExpressionSyntax? Owner(ExpressionSyntax expression) => expression switch
    {
        ElementAccessExpressionSyntax element => element.Expression,
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax method } => method.Expression,
        MemberAccessExpressionSyntax member => member.Expression,
        _ => null
    };

    // A generic helper can pass the lambda on, and then the row is still a type parameter in one of the two places.
    private static bool IsRow(ITypeSymbol lambda, ITypeSymbol row) => lambda.Is(row) || lambda.Variables().Concat(row.Variables()).Any();

    private static IEnumerable<ExpressionSyntax> Values(SyntaxNode declaration) => declaration switch
    {
        VariableDeclaratorSyntax { Initializer.Value: { } value } => [value],
        PropertyDeclarationSyntax { Initializer.Value: { } value } => [value],
        PropertyDeclarationSyntax { ExpressionBody.Expression: { } value } => [value],
        MethodDeclarationSyntax { ExpressionBody.Expression: { } value } => [value],
        LocalFunctionStatementSyntax { ExpressionBody.Expression: { } value } => [value],
        ForEachStatementSyntax loop => [loop.Expression],
        PropertyDeclarationSyntax or MethodDeclarationSyntax or LocalFunctionStatementSyntax => declaration
            .DescendantNodes(node => node == declaration || node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .Select(node => node switch
            {
                ReturnStatementSyntax result => result.Expression,
                ArrowExpressionClauseSyntax { Parent: AccessorDeclarationSyntax { Keyword.RawKind: (int)SyntaxKind.GetKeyword } } getter => getter.Expression,
                _ => null
            }).OfType<ExpressionSyntax>(),
        _ => []
    };

    /// <summary>The <c>T</c> of an <c>Expression&lt;Func&lt;T, object&gt;&gt;</c>.</summary>
    public static ITypeSymbol? RowOf(ITypeSymbol? type)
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
