namespace QueryKit.Syntax;

using Exceptions;

/// <summary>
/// Reads a sort such as <c>"Title asc, -Age"</c> into a chain of Name nodes that Next links.
/// </summary>
internal static class SortReader
{
    /// <summary>Adds a node for each property and returns the index of the first one, or -1 for a blank text.</summary>
    /// <remarks>A clause with no name, as in <c>"Title,,Age"</c>, gives a Name with an empty text.</remarks>
    /// <exception cref="QueryKitParsingException">The word after a name is not a direction.</exception>
    public static int Read(ReadOnlySpan<char> text, ref SyntaxBuffer nodes)
    {
        if (text.IsWhiteSpace())
        {
            return -1;
        }

        var first = nodes.Count;
        var start = 0;
        while (true)
        {
            var comma = text[start..].IndexOf(',');
            var end = comma < 0 ? text.Length : start + comma;
            var node = nodes.Add(ReadClause(text, start, end));
            if (node > first)
            {
                nodes[node - 1].Next = node;
            }

            if (comma < 0)
            {
                return first;
            }

            start = end + 1;
        }
    }

    private static SyntaxNode ReadClause(ReadOnlySpan<char> text, int start, int end)
    {
        var name = Word(text, start, end);
        if (name.In(text).StartsWith('-'))
        {
            // The '-' decides, so v1 does not look at a direction after the name
            var property = new TextSpan(name.Start + 1, name.Length - 1);
            return new SyntaxNode(NodeKind.Name, property) { Flags = NodeFlags.Descending };
        }

        var direction = Word(text, name.Start + name.Length, end).In(text);
        return new SyntaxNode(NodeKind.Name, name)
        {
            Flags = IsDescending(direction) ? NodeFlags.Descending : NodeFlags.None
        };
    }

    // The next word of a clause, or an empty span at the end of the clause
    private static TextSpan Word(ReadOnlySpan<char> text, int start, int end)
    {
        while (start < end && char.IsWhiteSpace(text[start]))
        {
            start++;
        }

        var length = 0;
        while (start + length < end && !char.IsWhiteSpace(text[start + length]))
        {
            length++;
        }

        return new TextSpan(start, length);
    }

    private static bool IsDescending(ReadOnlySpan<char> direction)
    {
        if (direction.IsEmpty || direction.Equals("asc", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (direction.Equals("desc", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var written = direction.ToString().ToLowerInvariant();
        throw new QueryKitParsingException(
            $"Invalid direction: {written}. Allowed values are 'asc' and 'desc'.",
            QueryKitParsingReason.UnsupportedOperator,
            written);
    }
}
