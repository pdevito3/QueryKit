namespace QueryKit.StepsCheck;

/// <param name="Name">The argument of check.sh.</param>
/// <param name="Trees">The trees. A tree can be there two times, for example as one block and as two.</param>
/// <param name="MaximumDepth">How many clauses can be on the stack at the same time.</param>
/// <param name="ExpectedTrees">The exact number of trees, so that a scope cannot shrink without a visible edit.</param>
/// <param name="ExpectedWays">The exact number of ways through all the trees.</param>
internal sealed record Scope(string Name, IEnumerable<Tree> Trees, int MaximumDepth, long ExpectedTrees, long ExpectedWays);

/// <summary>
/// <c>StepRange</c> puts a loop over the parts of a filter when a chain of links gets more than 32 clauses. The scopes other than
/// <c>small</c> have trees on both sides of that bound.
/// </summary>
internal static class Scopes
{
    private const int Cut = 32;

    private static readonly bool[] Operators = [true, false];

    public static readonly Scope[] All =
    [
        new("small", Enumerable.Range(1, 9).SelectMany(Trees), Cut, 431_059, 10_216_634),
        new("blocks", Blocks(), 2 * Cut, 6_427, 19_219_606),
        new("parts", Parts(), Cut, 300, 178_182_372),
        new("combs", Combs(), 2 * Cut, 96, 88_849_580),
        new("long", from and in Operators select Tree.Chain(and, Tree.Clause, 1000), Cut, 2, 2_002)
    ];

    /// <summary>Every tree with this number of clauses.</summary>
    private static IEnumerable<Tree> Trees(int clauses)
    {
        if (clauses == 1)
        {
            return [Tree.Clause];
        }

        return from left in Enumerable.Range(1, clauses - 1)
               from a in Trees(left)
               from b in Trees(clauses - left)
               from and in Operators
               select Tree.Join(and, a, b);
    }

    /// <summary>
    /// Every tree of one, two, or three blocks. A block is a chain with one operator. So a loop joins a clause, a chain, and another
    /// loop, on each side, with its own operator and with the other one.
    /// </summary>
    private static IEnumerable<Tree> Blocks()
    {
        var two = Chains(1, 2, Cut - 2, Cut - 1, Cut, Cut + 1, 2 * Cut, 2 * Cut + 1, 3 * Cut + 1);
        var three = Chains(1, 2, Cut - 1, Cut, Cut + 1);
        return two
            .Concat(from a in two from b in two from and in Operators select Tree.Join(and, a, b))
            .Concat(from a in three from b in three from c in three from and1 in Operators from and2 in Operators from joined in Joined(a, b, c, and1, and2) select joined);

        static Tree[] Chains(params int[] counts)
            => [.. from count in counts from and in Operators where count > 1 || and select Tree.Chain(and, Tree.Clause, count)];

        static Tree[] Joined(Tree a, Tree b, Tree c, bool and1, bool and2)
            => [Tree.Join(and2, Tree.Join(and1, a, b), c), Tree.Join(and1, a, Tree.Join(and2, b, c))];
    }

    /// <summary>A chain with the same small tree as each part, so a part of more than one clause crosses the bound.</summary>
    private static IEnumerable<Tree> Parts()
        => from clauses in Enumerable.Range(2, 3)
           from part in Trees(clauses)
           from count in Enumerable.Range(Cut / clauses, 3)
           from and in Operators
           select Tree.Chain(and, part, count);

    /// <summary>
    /// A tree with one clause on one side of each join, from 31 to 34 clauses. The operator changes after each join, after each second
    /// one, and so on.
    /// </summary>
    private static IEnumerable<Tree> Combs()
    {
        foreach (var clauses in Enumerable.Range(Cut - 1, 4))
        {
            foreach (var period in (int[])[1, 2, 3, 5, 8, 16])
            {
                foreach (var first in Operators)
                {
                    var (left, right) = (Tree.Clause, Tree.Clause);
                    for (var i = 1; i < clauses; i++)
                    {
                        var and = (i - 1) / period % 2 == 0 == first;
                        (left, right) = (Tree.Join(and, left, Tree.Clause), Tree.Join(and, Tree.Clause, right));
                    }

                    yield return left;
                    yield return right;
                }
            }
        }
    }
}
