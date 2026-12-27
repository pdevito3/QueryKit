namespace QueryKit.Syntax;

using Exceptions;

internal static class ParseError
{
    /// <summary>A grammar error at a position from 0. The end of the text is the position after the last character.</summary>
    public static ParsingException At(ReadOnlySpan<char> text, int position)
    {
        var before = text[..position];
        return new ParsingException(before.Count('\n') + 1, position - before.LastIndexOf('\n'));
    }

    public static void ThrowIfTooDeep(int depth, int maxDepth)
    {
        if (depth > maxDepth)
        {
            throw new QueryKitNestingDepthExceededException(depth, maxDepth);
        }
    }
}
