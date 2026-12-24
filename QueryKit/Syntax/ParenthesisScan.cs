namespace QueryKit.Syntax;

/// <summary>
/// Tells whether a parenthesis at the start of a clause holds arithmetic that is compared, for example <c>(a + b) > 1</c>.
/// </summary>
/// <remarks>
/// The parentheses of <c>((a + b) > 1)</c> are a run: only whitespace is between them, and each one starts a clause.
/// The scan of the first one reads the others too, so it answers for the whole run, and the cost stays linear.
/// Two scans read the same text only when a comparison operator and a logical operator are both an arithmetic sign.
/// </remarks>
internal struct ParenthesisScan()
{
    private int _lastOfRun = -1;

    // The outermost parenthesis of the run that holds compared arithmetic
    private int _arithmetic = -1;

    /// <summary>The lexer must be at the parenthesis, and does not move.</summary>
    public bool IsArithmetic(scoped ref FilterLexer lexer, ReadOnlySpan<char> text, int depth, int maxDepth)
    {
        var start = lexer.Position;
        if (start > _lastOfRun)
        {
            _arithmetic = -1;
            Scan(ref lexer, text, depth, maxDepth);
            lexer.Position = start;
        }

        return start == _arithmetic;
    }

    private void Scan(scoped ref FilterLexer lexer, ReadOnlySpan<char> text, int depth, int maxDepth)
    {
        var open = 0;
        var inRun = true;
        var openOfRun = 0;
        var innermostOfRun = -1;
        var innermostHasOperator = false;

        while (true)
        {
            lexer.SkipWhiteSpace();
            if (lexer.IsAt('('))
            {
                open++;
                ParseError.ThrowIfTooDeep(depth + open, maxDepth);
                if (inRun)
                {
                    openOfRun++;
                    innermostOfRun = _lastOfRun = lexer.Position;
                }

                lexer.Position++;
                continue;
            }

            inRun = false;
            if (!lexer.TryPath(out _, out _) && !lexer.TryNumber(out _))
            {
                return;
            }

            lexer.SkipWhiteSpace();
            while (!lexer.TryArithmeticOperator(out _))
            {
                var closesRun = open == openOfRun;
                if (!lexer.IsAt(')') || open == 1 && !innermostHasOperator)
                {
                    return;
                }

                lexer.Position++;
                if (closesRun)
                {
                    if (innermostHasOperator && IsCompared(ref lexer))
                    {
                        _arithmetic = innermostOfRun;
                    }

                    innermostHasOperator = false;
                    innermostOfRun = text[..innermostOfRun].LastIndexOf('(');
                    openOfRun--;
                }

                open--;
                if (open == 0)
                {
                    return;
                }

                lexer.SkipWhiteSpace();
            }

            innermostHasOperator |= open == openOfRun;
        }
    }

    private static bool IsCompared(scoped ref FilterLexer lexer)
    {
        var start = lexer.Position;
        var isCompared = lexer.TryComparisonOperator(out _, out _);
        lexer.Position = start;
        return isCompared;
    }
}
