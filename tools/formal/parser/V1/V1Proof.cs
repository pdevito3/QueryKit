namespace QueryKit.ParserCheck;

using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using Configuration;
using Exceptions;
using QueryKit.UnitTests.Syntax;

/// <summary>
/// Proves the reference against the parser of v1. Unit U7 of docs/v2/design.md deletes v1 and this folder, and the reference then stands alone.
/// v1 is slow, so each scope is one token shorter here.
/// </summary>
internal static class V1Proof
{
    // Texts, texts with no answer from v1, and filters and sorts whose tree is also compared
    private static readonly (long Texts, long NoAnswer, long Trees) Expected = (5_543_403, 249_392, 12_798);

    private enum Outcome { Agrees, AgreesOnTheTree, NoAnswer, Disagrees }

    public static bool Run(string? name)
    {
        var total = new long[Enum.GetValues<Outcome>().Length];

        // "growth" has the grammar of "parentheses" after a long start, which v1 reads slowly
        foreach (var scope in Scopes.All.OfType<Sequences>().Where(x => x.Name != "growth" && (name is null || name == x.Name)))
        {
            var counts = new long[total.Length];
            var disagreements = new ConcurrentBag<string>();
            var grammar = V1Grammar.ConfigFor(scope.Language.Config);
            for (var step = 0; step < scope.Steps - 1; step++)
            {
                Parallel.For(0, scope.TextsIn(step), new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
                {
                    var text = scope.Text(step, i);
                    var outcome = scope.IsSort ? CompareSort(text) : CompareFilter(text, scope.Language, grammar);
                    Interlocked.Increment(ref counts[(int)outcome]);
                    if (outcome == Outcome.Disagrees)
                    {
                        disagreements.Add(text);
                    }
                });
            }

            Console.WriteLine($"  {scope.Name}: {string.Join(", ", Enum.GetValues<Outcome>().Select(x => $"{counts[(int)x]:N0} {x}"))}");
            foreach (var text in disagreements.OrderBy(x => x.Length).ThenBy(x => x, StringComparer.Ordinal).Take(3))
            {
                Console.WriteLine($"FAIL v1 and the reference disagree on: {text}");
            }

            for (var i = 0; i < total.Length; i++)
            {
                total[i] += counts[i];
            }
        }

        var seen = (total.Sum(), total[(int)Outcome.NoAnswer], total[(int)Outcome.AgreesOnTheTree]);
        Console.WriteLine($"{seen.Item1:N0} texts, no answer from v1 for {seen.Item2:N0}, and the same tree for {seen.Item3:N0}. Expected: {Expected}");
        return total[(int)Outcome.Disagrees] == 0 && (name is not null || seen == Expected);
    }

    private static Outcome CompareFilter(string text, Language language, IQueryKitConfiguration grammar)
    {
        var (answer, tree) = Reference.Read(text, language.Words);
        var v1 = V1Grammar.Ask(text, grammar);
        if (v1 == V1Grammar.Answer.Unknown)
        {
            return Outcome.NoAnswer;
        }

        if (v1.ToString() != (answer == Answer.Reads ? "Accepts" : answer.ToString()))
        {
            return Outcome.Disagrees;
        }

        // v1 builds a tree only for a value that fits the type, so a number and a text each have a row type
        if (tree is null || (Meaning<Row>(text, language.Config) ?? Meaning<TextRow>(text, language.Config)) is not { } meaning)
        {
            return Outcome.Agrees;
        }

        return meaning == Meaning(tree, text, language.Words) ? Outcome.AgreesOnTheTree : Outcome.Disagrees;
    }

    private static Outcome CompareSort(string text)
    {
        var names = SortReference.Read(text);
        try
        {
            var sort = SortParser.ParseSort<Row>(text).Select(x => (Meaning(x.Expression!.Body)!, !x.IsAscending));
            return names is not null && sort.SequenceEqual(names) ? Outcome.AgreesOnTheTree : Outcome.Disagrees;
        }
        catch (QueryKitParsingException)
        {
            return names is null ? Outcome.Agrees : Outcome.Disagrees;
        }
        catch (QueryKitException)
        {
            return Outcome.NoAnswer;
        }
    }

    private static string? Meaning<T>(string text, IQueryKitConfiguration? config)
    {
        try
        {
            return Meaning(FilterParser.ParseFilter<T>(text, config).Body);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Null for an expression that is no plain comparison, for example a call of Contains
    private static string? Meaning(Expression expression) => expression switch
    {
        BinaryExpression x when Sign(x.NodeType) is { } sign && Meaning(x.Left) is { } left && Meaning(x.Right) is { } right => $"({left} {sign} {right})",
        UnaryExpression { NodeType: ExpressionType.Convert } x => Meaning(x.Operand),
        MemberExpression { Expression: ParameterExpression } x => x.Member.Name,
        ConstantExpression x => Value(Convert.ToString(x.Value ?? "null", CultureInfo.InvariantCulture)!),
        _ => null
    };

    private static string? Sign(ExpressionType type) => type switch
    {
        ExpressionType.AndAlso => "&&",
        ExpressionType.OrElse => "||",
        ExpressionType.Equal => "==",
        ExpressionType.NotEqual => "!=",
        ExpressionType.GreaterThan => ">",
        ExpressionType.GreaterThanOrEqual => ">=",
        ExpressionType.LessThan => "<",
        ExpressionType.LessThanOrEqual => "<=",
        ExpressionType.Add => "+",
        ExpressionType.Subtract => "-",
        ExpressionType.Multiply => "*",
        ExpressionType.Divide => "/",
        ExpressionType.Modulo => "%",
        _ => null
    };

    private static string Meaning(Tree tree, string text, Words words)
    {
        return tree.Kind switch
        {
            "And" => Join(tree, "&&"),
            "Or" => Join(tree, "||"),
            "Compare" when tree.Children is [{ Kind: "PropertyList" } list, var value]
                => list.Children.Select(x => $"({Meaning(x, text, words)} {tree.Operator.Text} {Meaning(value, text, words)})")
                    .Aggregate((left, right) => $"({left} {(tree.Operator.Text.Contains('!') ? "&&" : "||")} {right})"),
            "Compare" => Join(tree, tree.Operator.Text),
            "Add" => Join(tree, "+"),
            "Subtract" => Join(tree, "-"),
            "Multiply" => Join(tree, "*"),
            "Divide" => Join(tree, "/"),
            "Modulo" => Join(tree, "%"),
            "Group" => Meaning(tree.Children[0], text, words),
            "Name" when Array.FindIndex(words.QueryNames ?? [], x => x.Equals(TextOf(tree, text), StringComparison.OrdinalIgnoreCase)) is >= 0 and var i => $"{"abcde"[i]}",
            "Name" => TextOf(tree, text).ToLowerInvariant(),

            // v1 keeps a list as the text of its items
            "List" => (tree.HasAt ? "@" : "") + $"[{string.Join(",", tree.Children.Select(x => TextOf(x, text)))}]",
            _ => Value((tree.HasAt ? "@" : "") + TextOf(tree, text))
        };

        string Join(Tree chain, string sign) => chain.Children.Select(x => Meaning(x, text, words)).Aggregate((left, right) => $"({left} {sign} {right})");
    }

    private static string TextOf(Tree tree, string text) => text.Substring(tree.Start, tree.Length);

    // ".5" and "0.5" are one number, and so are "1+" and "1", because v1 converts a quoted value in arithmetic that way
    private static string Value(string text)
        => decimal.TryParse(text, NumberStyles.Float | NumberStyles.AllowTrailingSign, CultureInfo.InvariantCulture, out var number) ? number.ToString("G29", CultureInfo.InvariantCulture) : text;

    private sealed class TextRow
    {
        public string a { get; set; } = "";

        public string b { get; set; } = "";

        public string c { get; set; } = "";

        public string d { get; set; } = "";

        public string e { get; set; } = "";
    }
}
