namespace QueryKit.Generator;

using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>The positions of each name in one file. An edit makes one new syntax tree, so it indexes one file again.</summary>
internal sealed class NameIndex
{
    private static readonly ConditionalWeakTable<SyntaxTree, NameIndex> Cache = new();

    private readonly Dictionary<string, List<int>> _positions = new(StringComparer.Ordinal);
    private readonly List<LambdaIndex> _lambdas = [];

    private NameIndex(SyntaxTree tree)
    {
        foreach (var node in tree.GetRoot().DescendantNodes())
        {
            if (node is LambdaExpressionSyntax lambda && LambdaIndex.Of(lambda) is { } index)
            {
                _lambdas.Add(index);
            }

            if (node is not SimpleNameSyntax name)
            {
                continue;
            }

            if (!_positions.TryGetValue(name.Identifier.ValueText, out var positions))
            {
                _positions.Add(name.Identifier.ValueText, positions = []);
            }

            positions.Add(name.SpanStart);
        }
    }

    /// <summary>The lambdas that can be a derived property.</summary>
    public IReadOnlyList<LambdaIndex> Lambdas => _lambdas;

    public static NameIndex Of(SyntaxTree tree) => Cache.GetValue(tree, static tree => new NameIndex(tree));

    // The index keeps positions and not nodes, because a node would keep the whole parsed file in memory.
    public IEnumerable<SimpleNameSyntax> Find(SyntaxTree tree, string name)
        => _positions.TryGetValue(name, out var positions)
            ? positions.Select(position => tree.GetRoot().FindToken(position).Parent).OfType<SimpleNameSyntax>()
            : [];
}
