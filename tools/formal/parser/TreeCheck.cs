namespace QueryKit.ParserCheck;

using Operators;
using QueryKit.Syntax;

/// <summary>Checks that the nodes of a read are one tree, and makes a tree of the reference from them.</summary>
internal static class TreeCheck
{
    private static readonly string[] KindNames = Enum.GetNames<NodeKind>();

    /// <summary>Follows each link and needs no trust in the links: a node that is reached twice or never is a problem.</summary>
    public static string? Problem(in SyntaxBuffer nodes, int root, int textLength)
    {
        var parents = new int[nodes.Count];
        for (var i = 0; i < nodes.Count; i++)
        {
            var (start, length) = nodes[i].Text;
            if (start < 0 || length < 0 || start + length > textLength)
            {
                return $"node {i} has the span {start}+{length} outside the text";
            }

            // The order children first makes a cycle impossible, so the walk below ends
            var next = -1;
            for (var child = nodes[i].First; child >= 0; child = nodes[child].Next)
            {
                if (child >= i || child <= next)
                {
                    return $"node {i} has the child {child}, which is not before it or not after its sibling";
                }

                next = child;
                parents[child]++;
            }
        }

        for (var i = 0; i < parents.Length; i++)
        {
            if (parents[i] != (i == root ? 0 : 1))
            {
                return $"node {i} of {parents.Length} has {parents[i]} parents, and the root is node {root}";
            }
        }

        return root >= 0 && root < parents.Length ? null : $"the root is node {root} of {parents.Length}";
    }

    /// <summary>The nodes of a sort are one chain in the order of the text, or no node at all.</summary>
    public static string? ChainProblem(in SyntaxBuffer nodes, int first, int textLength)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            var (start, length) = nodes[i].Text;
            if (start < 0 || length < 0 || start + length > textLength)
            {
                return $"node {i} has the span {start}+{length} outside the text";
            }

            if (nodes[i].First != -1 || nodes[i].Next != (i + 1 < nodes.Count ? i + 1 : -1))
            {
                return $"node {i} of {nodes.Count} is not a link of one chain";
            }
        }

        return first == (nodes.Count == 0 ? -1 : 0) ? null : $"the first node is {first}";
    }

    public static Tree ToTree(in SyntaxBuffer nodes, int index)
    {
        var node = nodes[index];
        var children = new List<Tree>();
        for (var child = node.First; child >= 0; child = nodes[child].Next)
        {
            children.Add(ToTree(nodes, child));
        }

        return new Tree(KindNames[(int)node.Kind], node.Text.Start, node.Text.Length, [.. children])
        {
            HasAt = node.Flags.HasFlag(NodeFlags.AtPrefix),
            Operator = node.Kind == NodeKind.Compare
                ? new Operator(ComparisonOperator.FromValue(node.Operator).Name, node.Flags.HasFlag(NodeFlags.UsesAll), node.Flags.HasFlag(NodeFlags.CaseInsensitive))
                : default
        };
    }
}
