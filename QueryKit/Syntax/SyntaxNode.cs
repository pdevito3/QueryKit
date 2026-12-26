namespace QueryKit.Syntax;

internal enum NodeKind : byte
{
    // A chain of clauses. First is the first operand, and Next links the operands.
    And,
    Or,

    // First is the left side, and the Next of the left side is the right side.
    Compare,

    // First is the first Name.
    PropertyList,
    Name,

    // First is the first item, or -1 on a list that is still open.
    List,
    Text,
    Bare,
    Number,
    Date,
    Time,
    Guid,
    Null,

    // First is the left operand, and the Next of the left operand is the right operand.
    Add,
    Subtract,
    Multiply,
    Divide,
    Modulo
}

[Flags]
internal enum NodeFlags : byte
{
    None = 0,

    /// <summary>On a Compare: the operator ignores case, for example ==*.</summary>
    CaseInsensitive = 1,

    /// <summary>On a Compare: the operator must hold for each element, for example %==.</summary>
    UsesAll = 2,

    /// <summary>On a value: the filter wrote '@' before it. The '@' is part of the value, but not of the node text.</summary>
    AtPrefix = 4,

    /// <summary>On a Name in a sort: the order is descending.</summary>
    Descending = 8
}

internal readonly record struct TextSpan(int Start, int Length)
{
    public ReadOnlySpan<char> In(ReadOnlySpan<char> text) => text.Slice(Start, Length);
}

/// <summary>
/// One node of a filter or a sort. The nodes of a filter are in the order children first, so the root is the last node.
/// </summary>
internal struct SyntaxNode
{
    public SyntaxNode(NodeKind kind, TextSpan text = default, int first = -1)
    {
        Kind = kind;
        Text = text;
        First = first;
        Next = -1;
    }

    public NodeKind Kind;

    /// <summary>On a Compare: the value of the comparison operator.</summary>
    public byte Operator;

    public NodeFlags Flags;

    /// <summary>The name or the value. A quoted value has no quotes here, and a raw string has no padding.</summary>
    public TextSpan Text;

    /// <summary>The index of the first child, or -1.</summary>
    public int First;

    /// <summary>The index of the next sibling, or -1.</summary>
    public int Next;
}
