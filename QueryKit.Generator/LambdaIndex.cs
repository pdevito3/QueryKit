namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

/// <summary>One lambda of a file that can be a derived property, with what its text says about the type of its row.</summary>
/// <param name="Reads">The members of the row that the lambda reads. A row type without one of them does not fit.</param>
/// <param name="IsMember">The lambda returns a member of the row and does nothing else.</param>
internal sealed record LambdaIndex(TextSpan Span, IReadOnlyList<string> Reads, bool IsMember)
{
    // These methods run the lambda themselves, so it goes to no derived property. They have most of the lambdas of a project.
    private static readonly HashSet<string> Consumers = new(StringComparer.Ordinal)
    {
        "Where", "Select", "SelectMany", "Any", "All", "Count", "First", "FirstOrDefault", "Single", "SingleOrDefault", "Last", "LastOrDefault",
        "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "GroupBy", "ToDictionary", "ToLookup", "Sum", "Min", "Max", "Average"
    };

    /// <summary>Null when the lambda cannot be a derived property.</summary>
    public static LambdaIndex? Of(LambdaExpressionSyntax lambda)
    {
        var parameter = lambda switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } full => full.ParameterList.Parameters[0],
            _ => null
        };
        if (parameter is null || lambda.ExpressionBody is not { } body
            || lambda.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } } && Consumers.Contains(call.Name.Identifier.ValueText))
        {
            return null;
        }

        var row = parameter.Identifier.ValueText;
        var reads = body.DescendantNodesAndSelf().OfType<MemberAccessExpressionSyntax>().Where(access => IsRead(access, row)).Select(access => access.Name.Identifier.ValueText);
        return new LambdaIndex(lambda.Span, [.. reads.Distinct()], body is MemberAccessExpressionSyntax member && IsRead(member, row));
    }

    public LambdaExpressionSyntax Find(SyntaxTree tree) => (LambdaExpressionSyntax)tree.GetRoot().FindNode(Span, getInnermostNodeForTie: true);

    // A call can name an extension method, so it says nothing about the type.
    private static bool IsRead(MemberAccessExpressionSyntax access, string row)
        => access.Expression is IdentifierNameSyntax name && name.Identifier.ValueText == row && access.Parent is not InvocationExpressionSyntax;
}
