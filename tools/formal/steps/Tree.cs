namespace QueryKit.StepsCheck;

/// <summary>A filter of clauses with <c>&amp;&amp;</c> and <c>||</c>. A leaf is one clause.</summary>
internal sealed record Tree(bool And, Tree? Left, Tree? Right)
{
    public static readonly Tree Clause = new(false, null, null);

    public int Clauses { get; } = Left is null ? 1 : Left.Clauses + Right!.Clauses;

    public static Tree Join(bool and, Tree left, Tree right) => new(and, left, right);

    /// <summary>As the binder joins <c>a &amp;&amp; b &amp;&amp; c</c>: from the left to the right.</summary>
    public static Tree Chain(bool and, Tree part, int count)
    {
        var chain = part;
        for (var i = 1; i < count; i++)
        {
            chain = Join(and, chain, part);
        }

        return chain;
    }

    public override string ToString()
    {
        var clause = 0;
        return Text(this);

        string Text(Tree tree) => tree.Left is null ? $"c{clause++}" : $"({Text(tree.Left)} {(tree.And ? "&&" : "||")} {Text(tree.Right!)})";
    }
}
