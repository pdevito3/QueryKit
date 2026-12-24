namespace QueryKit.Syntax;

using System.Runtime.CompilerServices;
using Configuration;
using Exceptions;

/// <summary>
/// Reads a filter into syntax nodes. It knows the names of the configuration, but no property and no type.
/// </summary>
internal ref struct FilterReader
{
    private readonly ReadOnlySpan<char> _text;
    private readonly ref SyntaxBuffer _nodes;
    private readonly int _maxDepth;
    private FilterLexer _lexer;
    private ParenthesisScan _scan = new();
    private int _depth;

    private FilterReader(ReadOnlySpan<char> text, NameTable names, int maxDepth, ref SyntaxBuffer nodes)
    {
        _text = text;
        _nodes = ref nodes;
        _maxDepth = maxDepth;
        _lexer = new FilterLexer(text, names);
    }

    /// <summary>Adds the nodes of the filter to the buffer and returns the index of the root.</summary>
    /// <exception cref="ParsingException">The text is not a filter.</exception>
    /// <exception cref="QueryKitInputLengthExceededException">The text is longer than the limit of the configuration.</exception>
    /// <exception cref="QueryKitNestingDepthExceededException">The parentheses are deeper than the limit of the configuration.</exception>
    public static int Read(ReadOnlySpan<char> text, IQueryKitConfiguration? config, ref SyntaxBuffer nodes)
    {
        var limits = config as IQueryKitParseLimits;
        var maxLength = limits?.MaxInputLength ?? QueryKitSettings.DefaultMaxInputLength;
        if (text.Length > maxLength)
        {
            throw new QueryKitInputLengthExceededException(text.Length, maxLength);
        }

        var maxDepth = limits?.MaxNestingDepth ?? QueryKitSettings.DefaultMaxNestingDepth;
        var reader = new FilterReader(text, new NameTable(config), maxDepth, ref nodes);
        var root = reader.ReadClauses();
        return reader._lexer.AtEnd ? root : throw reader.Error();
    }

    // Reads clauses with "and" and "or" between them. "and" binds tighter, so an "or" chain holds "and" chains.
    private int ReadClauses()
    {
        var or = new Chain(NodeKind.Or);
        var and = new Chain(NodeKind.And);
        while (true)
        {
            and.Append(ReadClause(), ref _nodes);
            var isLast = !_lexer.TryLogicalOperator(out var logical);
            if (isLast && or.IsEmpty)
            {
                return and.Close(ref _nodes);
            }

            if (isLast || logical == NodeKind.Or)
            {
                or.Append(and.Close(ref _nodes), ref _nodes);
                and = new Chain(NodeKind.And);
            }

            if (isLast)
            {
                return or.Close(ref _nodes);
            }
        }
    }

    private int ReadClause()
    {
        var followsSpace = _lexer.SkipWhiteSpace();
        if (_lexer.IsAt('('))
        {
            ParseError.ThrowIfTooDeep(_depth + 1, _maxDepth);

            // v1 reads a property list only when no whitespace is before the parenthesis inside its clause
            if (!followsSpace && TryReadComparedList(out var list, out var listOp, out var listFlags))
            {
                return AddComparison(list, listOp, listFlags, ReadValue());
            }

            if (_scan.IsArithmetic(ref _lexer, _text, _depth, _maxDepth))
            {
                return ReadArithmeticComparison();
            }
        }

        // A query name can also start with a parenthesis
        var start = _lexer.Position;
        var hasName = _lexer.TryName(out var name);
        if (hasName && _lexer.TryComparisonOperator(out var op, out var flags))
        {
            var left = _nodes.Add(new SyntaxNode(NodeKind.Name, name));
            return AddComparison(left, op, flags, ReadValue());
        }

        _lexer.Position = start;
        return _lexer.IsAt('(') ? ReadGroup() : throw Error();
    }

    private int ReadGroup()
    {
        Open();
        var clauses = ReadClauses();
        Close();
        return clauses;
    }

    /// <summary>
    /// Reads names in parentheses and the operator after them. One name is also a list, as in <c>(Title) == "a"</c>.
    /// v1 does not compare a list with a property path or with arithmetic, so that is no list.
    /// </summary>
    private bool TryReadComparedList(out int list, out byte op, out NodeFlags flags)
    {
        var start = _lexer.Position;
        var firstNode = _nodes.Count;
        if (TryReadNames(out list) && _lexer.TryComparisonOperator(out op, out flags) && !IsAtPathOrParenthesis())
        {
            return true;
        }

        (op, flags) = (0, NodeFlags.None);
        _nodes.Truncate(firstNode);
        _lexer.Position = start;
        return false;
    }

    private bool TryReadNames(out int list)
    {
        list = -1;
        var names = new Chain(NodeKind.PropertyList);
        _lexer.Position++;
        do
        {
            _lexer.SkipWhiteSpace();
            if (!_lexer.TryName(out var name))
            {
                return false;
            }

            names.Append(_nodes.Add(new SyntaxNode(NodeKind.Name, name)), ref _nodes);
            _lexer.SkipWhiteSpace();
        }
        while (_lexer.TryTake(','));

        if (!_lexer.TryTake(')'))
        {
            return false;
        }

        list = names.CloseAlways(ref _nodes);
        return true;
    }

    private bool IsAtPathOrParenthesis()
    {
        var start = _lexer.Position;
        if (_lexer.IsAt('('))
        {
            _lexer.RejectAt(start);
            return true;
        }

        _lexer.TryTake('@');
        _lexer.SkipWhiteSpace();
        var isPath = _lexer.TryPath(out var path, out var isDotted) && isDotted;
        if (isPath)
        {
            _lexer.RejectAt(path.Start + path.In(_text).IndexOf('.'));
        }

        _lexer.Position = start;
        return isPath;
    }

    private int ReadArithmeticComparison()
    {
        var left = ReadArithmeticGroup();
        if (!_lexer.TryComparisonOperator(out var op, out var flags))
        {
            throw Error();
        }

        return AddComparison(left, op, flags, _lexer.IsAt('(') ? ReadArithmeticGroup() : ReadValue());
    }

    private int ReadArithmeticGroup()
    {
        Open();
        var arithmetic = ReadSum();
        Close();
        return arithmetic;
    }

    private int ReadSum()
    {
        var left = ReadProduct();
        while (_lexer.IsAt('+') || _lexer.IsAt('-'))
        {
            _lexer.TryArithmeticOperator(out var kind);
            left = AddPair(kind, left, ReadProduct());
        }

        return left;
    }

    private int ReadProduct()
    {
        var left = ReadTerm();
        while (_lexer.IsAt('*') || _lexer.IsAt('/') || _lexer.IsAt('%'))
        {
            _lexer.TryArithmeticOperator(out var kind);
            left = AddPair(kind, left, ReadTerm());
        }

        return left;
    }

    private int ReadTerm()
    {
        _lexer.SkipWhiteSpace();
        int term;
        if (_lexer.IsAt('('))
        {
            term = ReadArithmeticGroup();
        }
        else if (_lexer.TryPath(out var path, out _))
        {
            term = _nodes.Add(new SyntaxNode(NodeKind.Name, path));
        }
        else if (_lexer.TryNumber(out var number))
        {
            term = _nodes.Add(new SyntaxNode(NodeKind.Number, number));
        }
        else
        {
            throw Error();
        }

        _lexer.SkipWhiteSpace();
        return term;
    }

    // The value on the right of a comparison, with the whitespace around it
    private int ReadValue()
    {
        var flags = _lexer.TryTake('@') ? NodeFlags.AtPrefix : NodeFlags.None;
        _lexer.SkipWhiteSpace();
        int value;
        if (_lexer.IsAt('['))
        {
            value = ReadList();
        }
        else if (_lexer.TryValue(out var node))
        {
            value = _nodes.Add(node);
        }
        else
        {
            throw Error();
        }

        _nodes[value].Flags = flags;
        _lexer.SkipWhiteSpace();
        return value;
    }

    private int ReadList()
    {
        var start = _lexer.Position;
        var items = new Chain(NodeKind.List);
        _lexer.Position++;
        while (true)
        {
            // v1 reads whitespace around a comma, but not after '[' or before ']'
            if (!_lexer.TryListItem(out var item))
            {
                throw Error();
            }

            items.Append(_nodes.Add(item), ref _nodes);
            if (_lexer.TryTake(']'))
            {
                break;
            }

            _lexer.SkipWhiteSpace();
            if (!_lexer.TryTake(','))
            {
                throw Error();
            }

            _lexer.SkipWhiteSpace();
        }

        var list = items.CloseAlways(ref _nodes);
        _nodes[list].Text = new TextSpan(start, _lexer.Position - start);
        return list;
    }

    private void Open()
    {
        ParseError.ThrowIfTooDeep(_depth + 1, _maxDepth);

        // A stack overflow ends the process, so a filter with no depth limit must fail before it
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw ParseError.At(_text, _lexer.Position);
        }

        _depth++;
        _lexer.Position++;
    }

    private void Close()
    {
        if (!_lexer.TryTake(')'))
        {
            throw Error();
        }

        _depth--;
        _lexer.SkipWhiteSpace();
    }

    private int AddComparison(int left, byte op, NodeFlags flags, int right)
    {
        var comparison = AddPair(NodeKind.Compare, left, right);
        _nodes[comparison].Operator = op;
        _nodes[comparison].Flags = flags;
        return comparison;
    }

    private int AddPair(NodeKind kind, int left, int right)
    {
        _nodes[left].Next = right;
        return _nodes.Add(new SyntaxNode(kind, first: left));
    }

    private readonly ParsingException Error() => ParseError.At(_text, _lexer.ErrorPosition);

    // Nodes that Next links, and that get one parent
    private struct Chain(NodeKind kind)
    {
        private int _first = -1;
        private int _last = -1;

        public readonly bool IsEmpty => _first < 0;

        public void Append(int node, ref SyntaxBuffer nodes)
        {
            if (IsEmpty)
            {
                _first = node;
            }
            else
            {
                nodes[_last].Next = node;
            }

            _last = node;
        }

        /// <summary>The parent of the nodes, or the node itself when it is the only one.</summary>
        public readonly int Close(ref SyntaxBuffer nodes) => _first == _last ? _first : CloseAlways(ref nodes);

        public readonly int CloseAlways(ref SyntaxBuffer nodes) => nodes.Add(new SyntaxNode(kind, first: _first));
    }
}
