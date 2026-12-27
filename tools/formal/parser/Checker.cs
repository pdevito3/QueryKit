namespace QueryKit.ParserCheck;

using Exceptions;
using QueryKit.Syntax;

/// <summary>What one text showed.</summary>
/// <param name="Problem">The letter of the property that does not hold, and what the reader did.</param>
/// <param name="Work">Reads for each character, without the fixed number of reads. Only the counted build measures it.</param>
internal readonly record struct Result(bool IsRead, string? Problem, double Work = 0);

/// <summary>
/// Reads one text with the real reader and checks the properties.
/// a: reading ends, and the only exceptions are QueryKitException types.
/// b: the nodes are one tree, each span is inside the text, and each pooled array is returned one time.
/// c: the tree equals the tree of the reference.
/// d: the reads have a limit that is linear in the length of the text.
/// </summary>
internal static class Checker
{
    public static Result Check(string text, Scope scope)
    {
        var nodes = new SyntaxBuffer();
        Result result;
        try
        {
            result = CheckRead(text, scope, ref nodes);
        }
        finally
        {
            nodes.Dispose();
        }

#if COUNTED
        if (ArrayPool<SyntaxNode>.Shared.TakeProblem() is { } problem)
        {
            result = result with { Problem = result.Problem ?? $"b: {problem}" };
        }
#endif

        return result;
    }

#if !COUNTED
    private static Result CheckRead(string text, Scope scope, ref SyntaxBuffer nodes)
    {
        var root = Read(text, scope, ref nodes, out var answer, out var problem);
        problem ??= answer == Answer.Reads ? StructureProblem(text, scope, nodes, root) : null;
        problem ??= scope.IsSort ? SortProblem(text, nodes, answer) : MeaningProblem(text, scope, nodes, root, answer);
        return new Result(answer == Answer.Reads, problem);
    }
#else
    // One operator that is missing costs a look at each operator text, also in the shortest text
    private const int FixedReads = 120;

    // Far above the limit of property d, so a text that passes it does not end
    private const int NoEnd = 100;

    private static Result CheckRead(string text, Scope scope, ref SyntaxBuffer nodes)
    {
        var limit = (long)scope.ReadsPerCharacter * text.Length + FixedReads;
        Work.Start(limit * NoEnd);
        var root = Read(text, scope, ref nodes, out var answer, out var problem);
        var reads = Work.Reads;
        problem ??= answer == Answer.Reads ? StructureProblem(text, scope, nodes, root) : null;
        problem ??= reads > limit ? $"d: {reads} reads for {text.Length} characters, and the limit is {limit}" : null;
        return new Result(answer == Answer.Reads, problem, (double)Math.Max(reads - FixedReads, 0) / Math.Max(text.Length, 1));
    }
#endif

    private static int Read(string text, Scope scope, ref SyntaxBuffer nodes, out Answer answer, out string? problem)
    {
        problem = null;
        answer = Answer.Reads;
        try
        {
            return scope.IsSort ? SortReader.Read(text, ref nodes) : FilterReader.Read(text, scope.Language.Config, ref nodes);
        }
        catch (QueryKitNestingDepthExceededException)
        {
            answer = Answer.TooDeep;
        }
        catch (QueryKitTermCountExceededException)
        {
            answer = Answer.TooManyTerms;
        }
        catch (ParsingException e) when (!scope.IsSort)
        {
            answer = Answer.Rejects;
            problem = e.Line == 1 && e.Column >= 1 && e.Column <= text.Length + 1 ? null : $"b: the error is at {e.Line}:{e.Column}, outside the text";
        }
        catch (QueryKitParsingException) when (scope.IsSort)
        {
            answer = Answer.Rejects;
        }
#if COUNTED
        catch (DoesNotEndException)
        {
            problem = $"a: reading does not end, or it needs more than {NoEnd} times the limit of property d";
        }
#endif
        catch (Exception e)
        {
            problem = $"a: reading throws {e.GetType()}: {e.Message}";
        }

        return -1;
    }

    private static string? StructureProblem(string text, Scope scope, in SyntaxBuffer nodes, int root)
    {
        var problem = scope.IsSort ? TreeCheck.ChainProblem(nodes, root, text.Length) : TreeCheck.Problem(nodes, root, text.Length);
        return problem is null ? null : $"b: {problem}";
    }

#if !COUNTED
    private static string? MeaningProblem(string text, Scope scope, in SyntaxBuffer nodes, int root, Answer answer)
    {
        var (expected, tree) = Reference.Read(text, scope.Language.Words);
        if (answer != expected)
        {
            return $"c: the reader {answer}, and the reference {expected}";
        }

        var (actual, wanted) = (tree is null ? "" : TreeCheck.ToTree(nodes, root).Print(text), tree?.Print(text) ?? "");
        return actual == wanted ? null : $"c: the reader gives {actual}, and the reference gives {wanted}";
    }

    private static string? SortProblem(string text, in SyntaxBuffer nodes, Answer answer)
    {
        var names = SortReference.Read(text);
        if (names is null || answer != Answer.Reads)
        {
            return names is null && answer == Answer.Rejects ? null : $"c: the reader {answer}, and the reference {(names is null ? "Rejects" : "Reads")}";
        }

        var isSame = nodes.Count == names.Count;
        for (var i = 0; isSame && i < names.Count; i++)
        {
            isSame = nodes[i].Kind == NodeKind.Name && (nodes[i].Flags == NodeFlags.Descending) == names[i].IsDescending
                && text.AsSpan(nodes[i].Text.Start, nodes[i].Text.Length).SequenceEqual(names[i].Name);
        }

        return isSame ? null : $"c: the reference gives {string.Join(", ", names)}";
    }
#endif
}
