namespace QueryKit.UnitTests.Syntax;

using System.Text;
using Configuration;
using Exceptions;
using QueryKit.Syntax;

/// <summary>Runs the readers and prints the nodes, so that a test can compare a whole tree in one line.</summary>
internal static class Read
{
    public static string Filter(string text, IQueryKitConfiguration? config = null)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            var root = FilterReader.Read(text, config, ref nodes);
            var tree = new StringBuilder();
            Print(tree, text, nodes, root);
            return tree.ToString();
        }
        finally
        {
            nodes.Dispose();
        }
    }

    public static string Sort(string text)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            var names = new List<string>();
            for (var i = SortReader.Read(text, ref nodes); i >= 0; i = nodes[i].Next)
            {
                names.Add($"{nodes[i].Text.In(text)} {(nodes[i].Flags == NodeFlags.Descending ? "desc" : "asc")}");
            }

            return string.Join(", ", names);
        }
        finally
        {
            nodes.Dispose();
        }
    }

    /// <summary>The position "line:column" where the reader stops, or null when it reads the text.</summary>
    public static string? ErrorIn(string text, IQueryKitConfiguration? config = null)
    {
        try
        {
            Filter(text, config);
            return null;
        }
        catch (ParsingException e)
        {
            return $"{e.Line}:{e.Column}";
        }
    }

    private static void Print(StringBuilder tree, string text, in SyntaxBuffer nodes, int index)
    {
        var node = nodes[index];
        tree.Append(node.Flags.HasFlag(NodeFlags.AtPrefix) ? "@" : "").Append(node.Kind);
        if (node.Kind == NodeKind.Compare)
        {
            tree.Append(node.Flags.HasFlag(NodeFlags.UsesAll) ? " %" : " ")
                .Append(NameTable.DefaultOperators[node.Operator])
                .Append(node.Flags.HasFlag(NodeFlags.CaseInsensitive) ? "*" : "");
        }

        if (node.First < 0)
        {
            tree.Append($"'{node.Text.In(text)}'");
            return;
        }

        tree.Append('(');
        for (var child = node.First; child >= 0; child = nodes[child].Next)
        {
            Print(tree.Append(child == node.First ? "" : ", "), text, nodes, child);
        }

        tree.Append(')');
    }
}
