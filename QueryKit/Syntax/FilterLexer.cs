namespace QueryKit.Syntax;

/// <summary>
/// Reads one token at a time. A token depends on its place, so the reader asks for the kind that it needs:
/// "-5" is a value on the right of an operator and a subtraction in arithmetic, and a query name is a name only on the left.
/// </summary>
internal ref struct FilterLexer(ReadOnlySpan<char> text, NameTable names)
{
    private readonly ReadOnlySpan<char> _text = text;
    private readonly NameTable _names = names;
    private int _furthest;

    public int Position;

    public readonly bool AtEnd => Position == _text.Length;

    /// <summary>The first character that no reading of the text can continue with.</summary>
    public readonly int ErrorPosition => Math.Max(Position, _furthest);

    /// <summary>Tells that the text cannot continue with the character at this position in the reading that the reader gives up.</summary>
    public void RejectAt(int position) => _furthest = Math.Max(_furthest, position);

    private readonly ReadOnlySpan<char> Rest => _text[Position..];

    public readonly bool IsAt(char c) => Position < _text.Length && _text[Position] == c;

    public bool SkipWhiteSpace()
    {
        var start = Position;
        while (Position < _text.Length && char.IsWhiteSpace(_text[Position]))
        {
            Position++;
        }

        return Position > start;
    }

    public bool TryTake(char c)
    {
        if (!IsAt(c))
        {
            Reach(0);
            return false;
        }

        Position++;
        return true;
    }

    /// <summary>A query name of the configuration, else a path of identifiers.</summary>
    public bool TryName(out TextSpan name)
    {
        var reached = 0;
        var length = _names.MatchQueryName(Rest, ref reached);
        Reach(reached);
        return length > 0 ? Take(length, out name) : TryPath(out name, out _);
    }

    /// <summary>One or more identifiers with a '.' between them.</summary>
    public bool TryPath(out TextSpan path, out bool isDotted)
    {
        isDotted = false;
        var length = IdentifierLength(Rest);
        if (length == 0)
        {
            Reach(0);
            path = default;
            return false;
        }

        while (length < Rest.Length && Rest[length] == '.')
        {
            var next = IdentifierLength(Rest[(length + 1)..]);
            if (next == 0)
            {
                Reach(length + 1);
                break;
            }

            isDotted = true;
            length += 1 + next;
        }

        return Take(length, out path);
    }

    public bool TryNumber(out TextSpan number)
    {
        var reached = 0;
        var length = ValueFormats.Number(Rest, ref reached);
        Reach(reached);
        return Take(length, out number);
    }

    public bool TryArithmeticOperator(out NodeKind kind)
    {
        kind = AtEnd ? default : _text[Position] switch
        {
            '+' => NodeKind.Add,
            '-' => NodeKind.Subtract,
            '*' => NodeKind.Multiply,
            '/' => NodeKind.Divide,
            '%' => NodeKind.Modulo,
            _ => default
        };
        if (kind == default)
        {
            Reach(0);
            return false;
        }

        Position++;
        return true;
    }

    /// <summary>"&amp;&amp;", "||", or an alias of the configuration, with the whitespace around it.</summary>
    public bool TryLogicalOperator(out NodeKind kind)
    {
        SkipWhiteSpace();
        kind = NodeKind.And;
        var reached = 0;
        var length = 0;
        if (Rest is ['&', '&', ..])
        {
            length = 2;
        }
        else if (Rest is ['|', '|', ..])
        {
            length = 2;
            kind = NodeKind.Or;
        }
        else if (_names.OrAlias is { } or && NameTable.MatchAlias(Rest, or, "", ref reached))
        {
            length = or.Length;
            kind = NodeKind.Or;
        }
        else if (_names.AndAlias is { } and && NameTable.MatchAlias(Rest, and, "", ref reached))
        {
            length = and.Length;
        }

        if (length == 0)
        {
            Reach(Math.Max(reached, Rest is ['&' or '|', ..] ? 1 : 0));
            return false;
        }

        Position += length;
        SkipWhiteSpace();
        return true;
    }

    /// <summary>A comparison operator with the whitespace around it.</summary>
    public bool TryComparisonOperator(out byte op, out NodeFlags flags)
    {
        SkipWhiteSpace();
        var start = Position;
        flags = TryTake('%') ? NodeFlags.UsesAll : NodeFlags.None;
        var reached = 0;
        var length = _names.MatchOperatorAlias(Rest, out op, out var caseInsensitive, ref reached);
        if (length == 0)
        {
            (op, length) = DefaultOperator(Rest);
            caseInsensitive = length > 0 && Rest[length..].StartsWith('*');
            if (length == 0)
            {
                Reach(Math.Max(reached, DefaultOperatorStart(Rest)));
                Position = start;
                return false;
            }

            length += caseInsensitive ? 1 : 0;
        }

        flags |= caseInsensitive ? NodeFlags.CaseInsensitive : NodeFlags.None;
        Position += length;
        SkipWhiteSpace();
        return true;
    }

    /// <summary>A value on the right of an operator, except a list.</summary>
    public bool TryValue(out SyntaxNode value)
    {
        // v1 takes every unquoted value that starts with a small n for null, so it does not read a word such as "new"
        if (IsAt('n') && !Rest.StartsWith("null"))
        {
            Reach(Rest.CommonPrefixLength("null"));
            value = default;
            return false;
        }

        if (TryLiteral(out value))
        {
            return true;
        }

        if (!TryPath(out var word, out _))
        {
            return false;
        }

        value = new SyntaxNode(NodeKind.Bare, word);
        return true;
    }

    /// <summary>A value in a list. An unquoted word is one identifier here.</summary>
    public bool TryListItem(out SyntaxNode item)
    {
        if (TryLiteral(out item))
        {
            return true;
        }

        if (!Take(IdentifierLength(Rest), out var word))
        {
            return false;
        }

        item = new SyntaxNode(NodeKind.Bare, word);
        return true;
    }

    private bool TryLiteral(out SyntaxNode literal)
    {
        literal = default;
        if (AtEnd)
        {
            Reach(0);
            return false;
        }

        if (_text[Position] == '"')
        {
            return TryText(out literal);
        }

        var rest = Rest;
        if (rest.StartsWith("null"))
        {
            return TakeLiteral(NodeKind.Null, 4, out literal);
        }

        var reached = 0;
        var (kind, length) = (NodeKind.Guid, ValueFormats.Guid(rest, ref reached));
        if (length == 0)
        {
            (kind, length) = (NodeKind.Date, ValueFormats.Date(rest, ref reached));
        }

        if (length == 0)
        {
            (kind, length) = (NodeKind.Time, ValueFormats.Time(rest, ref reached));
        }

        if (length == 0)
        {
            (kind, length) = (NodeKind.Number, ValueFormats.Number(rest, ref reached));
        }

        Reach(reached);
        return length > 0 && TakeLiteral(kind, length, out literal);
    }

    private bool TakeLiteral(NodeKind kind, int length, out SyntaxNode literal)
    {
        Take(length, out var span);
        literal = new SyntaxNode(kind, span);
        return true;
    }

    // One quote closes a text that one quote opened. Three or more quotes close with the same number of quotes.
    private bool TryText(out SyntaxNode literal)
    {
        var rest = Rest;
        var quotes = rest.IndexOfAnyExcept('"');
        quotes = quotes < 0 ? rest.Length : quotes;
        var isRaw = quotes >= 3;
        var opening = isRaw ? quotes : 1;
        var length = rest[opening..].IndexOf(rest[..opening]);
        if (length < 0)
        {
            literal = default;
            Reach(rest.Length);
            return false;
        }

        var content = new TextSpan(Position + opening, length);
        if (isRaw && content.In(_text) is [' ', .., ' '] padded && !padded.Trim(' ').IsEmpty)
        {
            content = new TextSpan(content.Start + 1, length - 2);
        }

        literal = new SyntaxNode(NodeKind.Text, content);
        Position += opening + length + opening;
        return true;
    }

    private bool Take(int length, out TextSpan span)
    {
        span = new TextSpan(Position, length);
        Position += length;
        if (length == 0)
        {
            Reach(0);
        }

        return length > 0;
    }

    private void Reach(int length) => RejectAt(Position + length);

    private static int IdentifierLength(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || !char.IsLetter(text[0]))
        {
            return 0;
        }

        var length = 1;
        while (length < text.Length && (char.IsLetterOrDigit(text[length]) || text[length] == '_'))
        {
            length++;
        }

        return length;
    }

    private static (byte Operator, int Length) DefaultOperator(ReadOnlySpan<char> text) => text switch
    {
        ['=', '=', ..] => (0, 2),
        ['!', '=', ..] => (1, 2),
        ['>', '=', ..] => (4, 2),
        ['<', '=', ..] => (5, 2),
        ['>', ..] => (2, 1),
        ['<', ..] => (3, 1),
        ['@', '=', ..] => (6, 2),
        ['_', '=', ..] => (7, 2),
        ['_', '-', '=', ..] => (8, 3),
        ['!', '@', '=', ..] => (9, 3),
        ['!', '_', '=', ..] => (10, 3),
        ['!', '_', '-', '=', ..] => (11, 4),
        ['^', '^', ..] => (12, 2),
        ['!', '^', '^', ..] => (23, 3),
        ['~', '~', ..] => (13, 2),
        ['!', '~', ..] => (14, 2),
        ['#', '=', '=', ..] => (15, 3),
        ['#', '!', '=', ..] => (16, 3),
        ['#', '>', '=', ..] => (19, 3),
        ['#', '<', '=', ..] => (20, 3),
        ['#', '>', ..] => (17, 2),
        ['#', '<', ..] => (18, 2),
        ['^', '$', ..] => (21, 2),
        ['!', '^', '$', ..] => (22, 3),
        _ => (0, 0)
    };

    // The part of a default operator that starts the text, after no whole operator matched
    private static int DefaultOperatorStart(ReadOnlySpan<char> text)
    {
        var longest = 0;
        foreach (var op in NameTable.DefaultOperators)
        {
            longest = Math.Max(longest, text.CommonPrefixLength(op));
        }

        return longest;
    }
}
