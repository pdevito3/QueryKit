namespace QueryKit.ParserCheck;

using Configuration;

/// <summary>The same words for both sides: a configuration for the reader, and a table for the reference.</summary>
internal sealed record Language(IQueryKitConfiguration? Config, Words Words);

/// <summary>A finite set of texts, in steps from the shortest to the longest.</summary>
/// <param name="ReadsPerCharacter">The limit of the work, on top of a fixed number of reads.</param>
internal abstract record Scope(string Name, Language Language, int ReadsPerCharacter)
{
    public bool IsSort { get; init; }

    /// <summary>The number of texts, and how many of them are a filter or a sort. A smaller scope must fail, so both are exact.</summary>
    public required (long Texts, long Read) Expected { get; init; }

    public abstract int Steps { get; }

    public abstract long TextsIn(int step);

    public abstract string Text(int step, long index);

    protected static string Pick(string[] tokens, int length, ref long index)
    {
        var picked = new string[length];
        for (var i = 0; i < length; i++)
        {
            picked[i] = tokens[index % tokens.Length];
            index /= tokens.Length;
        }

        return string.Concat(picked);
    }

    protected static long Power(int number, int exponent) => exponent == 0 ? 1 : number * Power(number, exponent - 1);
}

/// <summary>Each sequence of 0 to MaxLength tokens, in each frame. The sequence takes the place of the '?' in the frame.</summary>
internal sealed record Sequences(string Name, Language Language, int ReadsPerCharacter, string[] Frames, string[] Tokens, int MaxLength)
    : Scope(Name, Language, ReadsPerCharacter)
{
    public override int Steps => MaxLength + 1;

    public override long TextsIn(int step) => Frames.Length * Power(Tokens.Length, step);

    public override string Text(int step, long index)
    {
        var sequence = Pick(Tokens, step, ref index);
        var frame = Frames[index];
        var hole = frame.IndexOf('?');
        return string.Concat(frame.AsSpan(0, hole), sequence, frame.AsSpan(hole + 1));
    }
}

/// <summary>
/// Each text u...u m v...v, where u is 1 to 3 tokens, m is 0 or 1 token, and v is 0 to 2 tokens. A cost that grows faster than
/// the text does not show on a few tokens, and shows here.
/// </summary>
internal sealed record Repeats(string Name, Language Language, int ReadsPerCharacter, string[] Tokens, int Times)
    : Scope(Name, Language, ReadsPerCharacter)
{
    private static readonly (int U, int M, int V)[] Lengths =
        [.. from u in Enumerable.Range(1, 3) from m in Enumerable.Range(0, 2) from v in Enumerable.Range(0, 3) select (u, m, v)];

    public override int Steps => Lengths.Length;

    public override long TextsIn(int step) => Power(Tokens.Length, Lengths[step].U + Lengths[step].M + Lengths[step].V);

    public override string Text(int step, long index)
    {
        var (u, m, v) = Lengths[step];
        var start = Pick(Tokens, u, ref index);
        var middle = Pick(Tokens, m, ref index);
        var end = Pick(Tokens, v, ref index);
        return string.Concat(Enumerable.Repeat(start, Times)) + middle + string.Concat(Enumerable.Repeat(end, Times));
    }
}

internal static class Scopes
{
    private static readonly Language Default = new(null, new Words());

    // For the scopes with more parentheses than the default limit
    private static readonly Language AnyDepth = new(new QueryKitConfiguration(c => c.MaxNestingDepth = int.MaxValue), new Words());

    private static readonly Language TwoDeep = new(new QueryKitConfiguration(c => c.MaxNestingDepth = 2), new Words(MaxDepth: 2));

    private static readonly Language TwoTerms = new(new QueryKitConfiguration(c => c.MaxTerms = 2), new Words(MaxTerms: 2));

    private static readonly Language QueryNames = new(
        new QueryKitConfiguration(c =>
        {
            c.Property<Row>(x => x.a).HasQueryName("a");
            c.Property<Row>(x => x.b).HasQueryName("a, b");
            c.Property<Row>(x => x.c).HasQueryName("a (b)");
            c.Property<Row>(x => x.d).HasQueryName("(b)");
            c.Property<Row>(x => x.e).HasQueryName("a + b");
        }),
        new Words(QueryNames: ["a", "a, b", "a (b)", "(b)", "a + b"]));

    private static readonly Language Aliases = new(
        new QueryKitConfiguration(c =>
        {
            c.AndOperator = "and";
            c.OrOperator = "or";
            c.EqualsOperator = "eq";
            c.NotEqualsOperator = "not eq";
            c.NotInOperator = "eq all";
        }),
        new Words("and", "or") { Operators = new() { ["eq"] = "==", ["not eq"] = "!=", ["eq all"] = "!^^" } });

    // Two properties have the query name "a", and one query name ends with the word of an operator
    private static readonly Language NamesAndAliases = new(
        new QueryKitConfiguration(c =>
        {
            c.Property<Row>(x => x.a).HasQueryName("a");
            c.Property<Row>(x => x.b).HasQueryName("a");
            c.Property<Row>(x => x.c).HasQueryName("a eq");
            c.Property<Row>(x => x.d).HasQueryName("(a and a)");
            c.AndOperator = "and";
            c.EqualsOperator = "eq";
            c.MaxNestingDepth = int.MaxValue;
        }),
        new Words("and", QueryNames: ["a", "a", "a eq", "(a and a)"]) { Operators = new() { ["eq"] = "==" } });

    private static readonly Language MinusCompares = new(
        new QueryKitConfiguration(c => (c.EqualsOperator, c.MaxNestingDepth) = ("-", int.MaxValue)),
        new Words { Operators = new() { ["-"] = "==" } });

    private static readonly Language PlusJoins = new(
        new QueryKitConfiguration(c => (c.AndOperator, c.MaxNestingDepth) = ("+", int.MaxValue)),
        new Words("+"));

    private const string TenClauses = "a==1&&a==1&&a==1&&a==1&&a==1&&a==1&&a==1&&a==1&&a==1&&a==1&&";

    public static readonly Scope[] All =
    [
        // Precedence and groups. One token is a whole clause, so the sequences reach deep.
        new Sequences("clauses", Default, 12, ["?"], ["a==1", "&&", "||", "(", ")", " "], 8) { Expected = (2_015_539, 1_743) },

        // A parenthesis is a list, arithmetic, or a group. "||a==1" is a clause after the parenthesis or inside it.
        new Sequences("parentheses", Default, 12, ["?"], ["(", ")", "a", "+", ",", "==1", "||a==1"], 8) { Expected = (6_725_601, 132) },

        // More than one list, sum, and group in a filter, so a decision about one parenthesis can be wrong for a later one
        new Sequences("nested parentheses", Default, 12, ["?"], ["(", ")", "a", "a==1", "(a+a)", "(a,a)", "==1", "||"], 7) { Expected = (2_396_745, 305) },

        // The same question with whitespace at each place
        new Sequences("spaces", Default, 12, ["?"], ["(", ")", "a", "+", "==1", " "], 8) { Expected = (2_015_539, 782) },

        // Each nesting of sums and products, on the left and on the right of a comparison
        new Sequences("arithmetic", Default, 12, ["(?)==1", "(a+1)==(?)"], ["a", "1", "+", "-", "*", "(", ")"], 7) { Expected = (1_921_600, 9_321) },

        // Each arithmetic sign, "-5" after a sign, and a decimal point
        new Sequences("signs", Default, 12, ["(a?a)==1"], ["+", "-", "*", "/", "%", " ", "1", ".", "a"], 5) { Expected = (66_430, 5_328) },

        // Each kind of value after a name. "n" makes a word that starts or ends with null, "&&a==1" is a clause after the value.
        new Sequences("values", Default, 12, ["a==?"], ["a", ".", "1", "-", "\"", "null", "n", "[", "]", ",", "@", " ", "&&a==1"], 6) { Expected = (5_229_043, 56_805) },

        // The value after a list is no path, and the value after arithmetic can be arithmetic
        new Sequences("values after a parenthesis", Default, 12, ["(a)==?", "(a+1)==?"], ["a", ".", "1", "\"", "null", "[", "]", "@", " ", "(", ")", "+"], 5) { Expected = (542_906, 6_216) },

        new Sequences("list items", Default, 12, ["a==[?]"], ["a", "1", "null", "\"", ",", ".", " ", "-"], 6) { Expected = (299_593, 9_947) },

        // Three or more quotes, quotes inside them, and the padding
        new Sequences("quotes", Default, 12, ["a==?"], ["\"", " ", "a"], 11) { Expected = (265_720, 4_695) },

        // The parts of a date, a time, and a Guid in each order
        new Sequences("formats", Default, 12, ["a==?"], ["2024-01-02", "T03:04:05", "03:04:05", ".", "5", "-06", "+06", ":06", "Z", "abcdefab-0000-0000-0000-000000000000"], 6) { Expected = (1_111_111, 205) },

        // Each character that a format can have, at each place near its end
        new Sequences("format characters", Default, 12,
            ["a==0?", "a==00:0?", "a==0000-?", "a==0000-00-00T00:0?", "a==0000-00-00T00:00:00?", "a==aaaaaaaa-0000-0000-0000-00000000?"],
            ["0", "a", "-", ":", ".", "T", "Z", "+"], 5) { Expected = (224_694, 49) },

        // Each character of the operators, so each default text with its "%" and "*", and each text that is almost one.
        // The longest text has 6 characters with both.
        new Sequences("operators", Default, 12, ["a?1"], ["=", "!", "<", ">", "@", "_", "-", "^", "$", "~", "#", "%", "*", " "], 6) { Expected = (8_108_731, 4_380) },

        // A query name that holds a comma, a parenthesis, or a sign, beside the same characters as grammar. The longest name wins,
        // and "A" shows that case does not count.
        new Sequences("query names", QueryNames, 30, ["?"], ["(", ")", "A", " + b", ", b", " (b)", "+a", ",", "==1"], 7) { Expected = (5_380_840, 158) },

        // An alias is a whole word, the longest one wins, and the default texts stay valid
        new Sequences("alias operators", Aliases, 30, ["a?1"], [" ", "eq", "EQ", "not", "all", "*", "%", "=="], 6) { Expected = (299_593, 19_701) },
        new Sequences("alias logicals", Aliases, 30, ["a==1?a==1"], [" ", "and", "OR", "&&", "||", "a", "==1", "(", ")"], 6) { Expected = (597_871, 3_462) },
        new Sequences("alias clauses", Aliases, 30, ["?"], ["a", "(", ")", ",", "+", " ", " eq 1", " or "], 7) { Expected = (2_396_745, 733) },

        // Query names and the words of operators in one configuration, so one word can be a part of both
        new Sequences("names and aliases", NamesAndAliases, 30, ["?"], ["a", " eq", " and ", " 1", "(", ")", "+", "&&"], 7) { Expected = (2_396_745, 255) },

        // An alias that is an arithmetic sign: first for a comparison, then for "and". Both at the same time is out of scope.
        new Sequences("minus compares", MinusCompares, 12, ["?"], ["a", "1", " - ", " > ", "(", ")", "&&", " + "], 7) { Expected = (2_396_745, 540) },
        new Sequences("plus joins", PlusJoins, 12, ["?"], ["a", "1", " - ", " > ", "(", ")", " * ", " + "], 7) { Expected = (2_396_745, 274) },

        // The nesting limit counts each kind of parenthesis
        new Sequences("nesting limit", TwoDeep, 12, ["?"], ["(", ")", "a", "+", "==1", "a==1", ","], 7) { Expected = (960_800, 39) },

        // The names of a try to read a list, which the reader gives up, must not count
        new Sequences("term limit", TwoTerms, 12, ["?"], ["a", ".a", "(", ")", ",a", "+1.5", "==1.5", "==true", "||a==1"], 7) { Expected = (5_380_840, 187) },

        // More nodes than the first and the second array of the buffer hold, so the buffer grows at each place
        new Sequences("growth", Default, 12, [TenClauses + "?", TenClauses + TenClauses + "?"], ["(", ")", "a", "+", ",", "==1", "||a==1"], 6) { Expected = (274_514, 70) },

        new Repeats("repeats", AnyDepth, 12, ["(", ")", "a", "a==1", "+", ",", "==1", "&&", " "], 32) { Expected = (745_290, 96) },

        new Repeats("repeats of names and aliases", NamesAndAliases, 30, ["a", " eq", " and ", "a eq eq 1", "(", ")", "+", ","], 32) { Expected = (383_688, 6) },
        new Repeats("repeats when minus compares", MinusCompares, 12, ["a", "1", " - ", " > ", "(", ")", "&&", " + "], 32) { Expected = (383_688, 70) },
        new Repeats("repeats when plus joins", PlusJoins, 12, ["a", "1", " - ", " > ", "(", ")", " * ", " + "], 32) { Expected = (383_688, 35) },

        // The words of a sort, with "-" and "." inside and before a name
        new Sequences("sorts", Default, 12, ["?"], ["a", "b", "-", ",", " ", ".", "asc", "DESC"], 7) { IsSort = true, Expected = (2_396_745, 1_680_993) }
    ];
}

/// <summary>The query names need properties.</summary>
internal sealed class Row
{
    public int a { get; set; }

    public int b { get; set; }

    public int c { get; set; }

    public int d { get; set; }

    public int e { get; set; }
}
