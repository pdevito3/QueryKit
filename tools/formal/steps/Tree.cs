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

    /// <summary>The filter as C# writes it. A long chain of clauses is short: <c>(c0 &amp;&amp; ... &amp;&amp; c32)</c>.</summary>
    public override string ToString() => Text(0);

    private string Text(int first)
    {
        if (Left is null)
        {
            return $"c{first}";
        }

        var (op, last) = (And ? "&&" : "||", first + Clauses - 1);
        return Clauses > 4 && IsChain
            ? $"(c{first} {op} ... {op} c{last})"
            : $"({Left.Text(first)} {op} {Right!.Text(first + Left.Clauses)})";
    }

    private bool IsChain => Right!.Left is null && (Left!.Left is null || Left.And == And && Left.IsChain);
}
