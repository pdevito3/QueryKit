namespace QueryKit.StepsCheck;

using System.Numerics;
using Generated;
using Memory;

/// <summary>Runs the real steps of one tree, and compares them with the operators of C#.</summary>
internal sealed class Checker
{
    private readonly bool[] _truths;
    private readonly List<int> _expected = [];
    private readonly List<int> _actual = [];
    private int _depth;
    private int _maximumDepth;

    private Checker(int clauses)
    {
        _truths = new bool[clauses];
    }

    /// <summary>Runs every way through the tree. Returns null when all of them are right, and otherwise the first fault.</summary>
    /// <remarks>
    /// A way is the clauses that C# reads, with their results. C# does not read the other clauses, so one way stands for each
    /// combination of their results. When the steps read the same clauses, they cannot tell these combinations apart either.
    /// <paramref name="ways"/> adds up to every combination, or this method reports a fault.
    /// </remarks>
    public static string? Check(Tree tree, int maximumDepth, out long ways)
    {
        var checker = new Checker(tree.Clauses);
        var clause = 0;
        var first = checker.Build(tree, ref clause).Close();
        var waysByClauses = new long[tree.Clauses + 1];
        ways = 0;
        do
        {
            ways++;
            checker._expected.Clear();
            checker._actual.Clear();
            var expected = checker.InCSharp(tree, 0);
            var actual = first.Test(checker);
            waysByClauses[checker._expected.Count]++;
            if (!checker._expected.SequenceEqual(checker._actual))
            {
                return $"FAIL b: C# reads {checker.Read(checker._expected)}, and the steps read {checker.Read(checker._actual)}";
            }

            if (expected != actual)
            {
                return $"FAIL a: C# gives {expected}, and the steps give {actual} for {checker.Read(checker._expected)}";
            }
        }
        while (checker.MoveToNextWay());

        if (checker._maximumDepth > maximumDepth)
        {
            return $"FAIL c: {checker._maximumDepth} steps call each other, and the limit is {maximumDepth}";
        }

        var combinations = waysByClauses.Select((count, read) => count * BigInteger.Pow(2, tree.Clauses - read)).Aggregate(BigInteger.Add);
        return combinations == BigInteger.Pow(2, tree.Clauses) ? null : $"FAIL: the ways hold {combinations} combinations, and there are 2^{tree.Clauses}";
    }

    private StepRange Build(Tree tree, ref int clause)
    {
        var builder = new StepBuilder(null!);
        if (tree.Left is null)
        {
            return new StepRange(new Clause(clause++));
        }

        var left = Build(tree.Left, ref clause);
        return builder.Join(tree.And, left, Build(tree.Right!, ref clause));
    }

    /// <param name="tree">A part of the filter.</param>
    /// <param name="first">The number of the first clause of the part.</param>
    private bool InCSharp(Tree tree, int first)
    {
        if (tree.Left is null)
        {
            _expected.Add(first);
            return _truths[first];
        }

        var right = first + tree.Left.Clauses;
        return tree.And
            ? InCSharp(tree.Left, first) && InCSharp(tree.Right!, right)
            : InCSharp(tree.Left, first) || InCSharp(tree.Right!, right);
    }

    // Changes the last clause that was false to true, and starts again with false after it
    private bool MoveToNextWay()
    {
        for (var i = _expected.Count - 1; i >= 0; i--)
        {
            ref var truth = ref _truths[_expected[i]];
            truth = !truth;
            if (truth)
            {
                return true;
            }
        }

        return false;
    }

    private string Read(List<int> clauses) => string.Join(' ', clauses.Select(clause => $"c{clause}={(_truths[clause] ? 1 : 0)}"));

    /// <summary>A clause that writes down each read. The row is the checker.</summary>
    private sealed class Clause(int number) : Step
    {
        public override bool Test(object? row)
        {
            var checker = (Checker)row!;
            checker._actual.Add(number);
            if (checker._actual.Count > checker._truths.Length)
            {
                throw new InvalidOperationException("The steps do not end");
            }

            checker._maximumDepth = Math.Max(checker._maximumDepth, ++checker._depth);
            var result = Go(checker._truths[number], row);
            checker._depth--;
            return result;
        }
    }
}
