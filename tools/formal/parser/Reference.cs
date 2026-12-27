namespace QueryKit.ParserCheck;

using System.Text.RegularExpressions;

internal enum Answer { Reads, Rejects, TooDeep, TooManyTerms }

/// <summary>The words that a configuration adds to the grammar.</summary>
internal sealed record Words(string? And = null, string? Or = null, string[]? QueryNames = null, int MaxDepth = int.MaxValue, int MaxTerms = int.MaxValue)
{
    /// <summary>The operator that each alias stands for, for example "eq" for "==".</summary>
    public Dictionary<string, string> Operators { get; init; } = [];
}

/// <summary>A node of the reference. A leaf has a place in the text, and a "Group" is a parenthesis inside arithmetic.</summary>
internal sealed record Tree(string Kind, int Start, int Length, params Tree[] Children)
{
    public Tree(string kind, params Tree[] children) : this(kind, 0, 0, children) { }

    public Operator Operator { get; init; }

    public bool HasAt { get; init; }

    /// <summary>The whole tree in one line, with the place of each name and value. Two trees are equal when their lines are.</summary>
    public string Print(string text)
    {
        if (Kind == "Group")
        {
            return Children[0].Print(text);
        }

        var place = Length > 0 || Children.Length == 0 ? $" '{text.Substring(Start, Length)}' at {Start}" : "";
        var children = Children.Length > 0 ? $"({string.Join(", ", Children.Select(x => x.Print(text)))})" : "";
        return $"{(HasAt ? "@" : "")}{Kind}{Operator}{place}{children}";
    }
}

internal readonly record struct Operator(string Text, bool UsesAll, bool IgnoresCase)
{
    public override string ToString() => Text is null ? "" : $" {(UsesAll ? "%" : "")}{Text}{(IgnoresCase ? "*" : "")}";
}

/// <summary>
/// The grammar of docs/v2/design.md sections 4.2 and 4.3, written to be read and not to be fast.
/// Each method is one rule. It tries its alternatives in order, the first one that fits decides, and null means that none fits.
/// It must share no code with QueryKit/Syntax.
/// </summary>
internal sealed partial class Reference
{
    private static readonly string[] DefaultOperators =
    [
        "==", "!=", ">=", "<=", ">", "<", "@=", "_=", "_-=", "!@=", "!_=", "!_-=", "^^", "!^^", "~~", "!~",
        "#==", "#!=", "#>=", "#<=", "#>", "#<", "^$", "!^$"
    ];

    private readonly string _text;
    private readonly Words _words;
    private int _at;
    private int _depth;
    private bool _tooDeep;

    private Reference(string text, Words words) => (_text, _words) = (text, words);

    // filter = or, then the end of the text
    public static (Answer Answer, Tree? Tree) Read(string text, Words words)
    {
        var reference = new Reference(text, words);
        var tree = reference.Or();
        return reference._tooDeep ? (Answer.TooDeep, null)
            : tree is null || reference._at != text.Length ? (Answer.Rejects, null)
            : reference.Terms(tree) > words.MaxTerms ? (Answer.TooManyTerms, null)
            : (Answer.Reads, tree);
    }

    private int Terms(Tree tree, bool inArithmetic = false) => tree.Kind switch
    {
        "Name" => TextOf(tree).Split('.').Length,
        "Bare" => TextOf(tree).ToLowerInvariant() is "true" or "false" ? 0 : TextOf(tree).Split('.').Length,
        "Number" => inArithmetic ? 1 : 0,
        "List" => 0,
        var kind => tree.Children.Sum(x => Terms(x, kind is not ("Or" or "And" or "Compare" or "PropertyList")))
    };

    // or = and { "||" and }
    private Tree? Or() => Chain("Or", And, "||", _words.Or);

    // and = clause { "&&" clause }
    private Tree? And() => Chain("And", Clause, "&&", _words.And);

    // clause = list | arithmetic | comparison | group
    private Tree? Clause() => Try(PropertyList) ?? Try(Arithmetic) ?? Try(Comparison) ?? Try(Group);

    // list = "(" name { "," name } ")" operator value. The value is no path with a dot.
    private Tree? PropertyList()
        => Spaced(() => InParentheses(Names)) is { } names && Operator() is { } op
            && Value() is { } value && !IsDottedPath(value)
                ? Compare(names, op, value)
                : null;

    private Tree? Names()
    {
        var names = new List<Tree>();
        do
        {
            if (Spaced(Name) is not { } name)
            {
                return null;
            }

            names.Add(name);
        }
        while (Take(","));

        return new Tree("PropertyList", [.. names]);
    }

    // arithmetic = "(" sum with an operator in it ")" operator ( "(" sum ")" | value )
    private Tree? Arithmetic()
        => Spaced(SumInParentheses) is { } left && HasOperator(left) && Operator() is { } op
            && (Try(() => Spaced(SumInParentheses)) ?? Value()) is { } right
                ? Compare(left, op, right)
                : null;

    private static bool HasOperator(Tree sum) => sum.Kind == "Group" ? HasOperator(sum.Children[0]) : sum.Children.Length > 0;

    private Tree? SumInParentheses() => InParentheses(Sum);

    private Tree? Sum() => Pairs(Product, "+-");

    private Tree? Product() => Pairs(() => Spaced(Term), "*/%");

    // A chain of pairs that leans to the left: a - b - c is (a - b) - c
    private Tree? Pairs(Func<Tree?> operand, string signs)
    {
        var left = operand();
        while (left is not null && _at < _text.Length && signs.Contains(_text[_at]))
        {
            var kind = _text[_at++] switch { '+' => "Add", '-' => "Subtract", '*' => "Multiply", '/' => "Divide", _ => "Modulo" };
            left = operand() is { } right ? new Tree(kind, left, right) : null;
        }

        return left;
    }

    private Tree? Term()
        => Match("Name", Path()) ?? Match("Number", Number()) ?? (SumInParentheses() is { } sum ? new Tree("Group", sum) : null);

    // comparison = name operator value
    private Tree? Comparison()
        => Spaced(Name) is { } name && Operator() is { } op && Value() is { } value ? Compare(name, op, value) : null;

    // group = "(" or ")"
    private Tree? Group() => Spaced(() => InParentheses(Or));

    // name = the longest query name that ends where a path ends | path
    private Tree? Name()
    {
        foreach (var name in (_words.QueryNames ?? []).OrderByDescending(x => x.Length))
        {
            var end = _at + name.Length;
            if (IsHere(name, StringComparison.OrdinalIgnoreCase)
                && (end == _text.Length || !char.IsLetterOrDigit(_text[end]) && _text[end] is not ('_' or '.')))
            {
                _at = end;
                return new Tree("Name", end - name.Length, name.Length);
            }
        }

        return Match("Name", Path());
    }

    // operator = [ "%" ] ( alias, then a space or the end | default text [ "*" ] ). The longest text wins.
    private Operator? Operator()
    {
        Space();
        var usesAll = Take("%");
        var found = _words.Operators
            .SelectMany(x => new[] { (Alias: x.Key, x.Value, IgnoresCase: false), (Alias: x.Key + "*", x.Value, IgnoresCase: true) })
            .OrderByDescending(x => x.Alias.Length)
            .Where(x => TakeWord(x.Alias))
            .Select(x => new Operator(x.Value, usesAll, x.IgnoresCase))
            .FirstOrDefault();
        if (found.Text is null)
        {
            var text = DefaultOperators.OrderByDescending(x => x.Length).FirstOrDefault(Take);
            if (text is null)
            {
                return null;
            }

            found = new Operator(text, usesAll, Take("*"));
        }

        Space();
        return found;
    }

    // value = list of items | literal | path | "@" ( literal | identifier ). The path "null" is null.
    private Tree? Value()
        => Take("@")
            ? Spaced(() => Literal() ?? Word(Path())) is { } value && !IsDottedPath(value) ? value with { HasAt = true } : null
            : Spaced(() => Try(ItemList) ?? Literal() ?? Word(Path()));

    private bool IsDottedPath(Tree value) => value.Kind == "Bare" && TextOf(value).Contains('.');

    // list of items = "[" item { "," item } "]"
    private Tree? ItemList()
    {
        var start = _at;
        if (!Take("["))
        {
            return null;
        }

        var items = new List<Tree>();
        do
        {
            if (Spaced(() => Literal() ?? Word(Identifier())) is not { } item)
            {
                return null;
            }

            items.Add(item);
        }
        while (Take(","));

        return Take("]") ? new Tree("List", start, _at - start, [.. items]) : null;
    }

    private Tree? Word(Regex regex) => Match("Bare", regex) is { } word ? TextOf(word) == "null" ? word with { Kind = "Null" } : word : null;

    private Tree? Literal()
        => Match("Guid", Guid()) ?? Match("Date", Date()) ?? Match("Time", Time()) ?? Match("Number", Number()) ?? Quoted();

    // Three or more quotes close with the same number of quotes. The text between them loses one space at each end when both ends have one.
    private Tree? Quoted()
    {
        if (!IsHere("\""))
        {
            return null;
        }

        var raw = RawText().Match(_text, _at);
        var match = raw.Success ? raw : PlainText().Match(_text, _at);
        if (!match.Success)
        {
            return null;
        }

        _at += match.Length;
        var content = match.Groups["content"];
        var isPadded = raw.Success && content.Value.StartsWith(' ') && content.Value.EndsWith(' ') && content.Value.Trim(' ') != "";
        return isPadded ? new Tree("Text", content.Index + 1, content.Length - 2) : new Tree("Text", content.Index, content.Length);
    }

    [GeneratedRegex(@"\G[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex Guid();

    [GeneratedRegex(@"\G\d{4}-\d\d-\d\d(T\d\d:\d\d:\d\d)?(\.\d{1,7})?(Z|[+-]\d\d(:\d\d)?)?")]
    private static partial Regex Date();

    [GeneratedRegex(@"\G\d\d:\d\d:\d\d(\.\d{1,7})?")]
    private static partial Regex Time();

    [GeneratedRegex(@"\G-?(\p{N}+(\.\p{N}+)?|\.\p{N}+)")]
    private static partial Regex Number();

    [GeneratedRegex(@"\G\p{L}[\p{L}\p{Nd}_]*")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\G\p{L}[\p{L}\p{Nd}_]*(\.\p{L}[\p{L}\p{Nd}_]*)*")]
    private static partial Regex Path();

    [GeneratedRegex("\\G(?<quotes>(?>\"{3,}))(?<content>.*?)\\k<quotes>", RegexOptions.Singleline)]
    private static partial Regex RawText();

    [GeneratedRegex("\\G\"(?<content>[^\"]*)\"")]
    private static partial Regex PlainText();

    private static Tree Compare(Tree left, Operator op, Tree right) => new("Compare", left, right) { Operator = op };

    private string TextOf(Tree tree) => _text.Substring(tree.Start, tree.Length);

    private Tree? Chain(string kind, Func<Tree?> operand, string text, string? alias)
    {
        if (operand() is not { } first)
        {
            return null;
        }

        var operands = new List<Tree> { first };
        while (Try(() => TakeSpaced(text, alias) ? operand() : null) is { } next)
        {
            operands.Add(next);
        }

        return operands.Count == 1 ? first : new Tree(kind, [.. operands]);
    }

    private Tree? InParentheses(Func<Tree?> inner)
    {
        if (!Take("("))
        {
            return null;
        }

        _depth++;
        _tooDeep |= _depth > _words.MaxDepth;
        var tree = inner();
        _depth--;
        return tree is not null && Take(")") ? tree : null;
    }

    private Tree? Try(Func<Tree?> rule)
    {
        var start = _at;
        var tree = rule();
        _at = tree is null ? start : _at;
        return tree;
    }

    private Tree? Spaced(Func<Tree?> rule)
    {
        Space();
        var tree = rule();
        Space();
        return tree;
    }

    private Tree? Match(string kind, Regex regex)
    {
        foreach (var match in regex.EnumerateMatches(_text, _at))
        {
            _at += match.Length;
            return new Tree(kind, match.Index, match.Length);
        }

        return null;
    }

    private void Space()
    {
        while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
        {
            _at++;
        }
    }

    private bool IsHere(string text, StringComparison comparison = StringComparison.Ordinal)
        => string.Compare(_text, _at, text, 0, text.Length, comparison) == 0;

    private bool Take(string text)
    {
        var isHere = IsHere(text);
        _at += isHere ? text.Length : 0;
        return isHere;
    }

    // An alias ignores case, and a space or the end of the text follows it
    private bool TakeWord(string? alias)
    {
        if (alias is null || !IsHere(alias, StringComparison.OrdinalIgnoreCase)
            || _at + alias.Length < _text.Length && !char.IsWhiteSpace(_text[_at + alias.Length]))
        {
            return false;
        }

        _at += alias.Length;
        return true;
    }

    // A separator with the space around it. Without the separator, the space is not read.
    private bool TakeSpaced(string text, string? alias = null)
    {
        var start = _at;
        Space();
        if (Take(text) || TakeWord(alias))
        {
            Space();
            return true;
        }

        _at = start;
        return false;
    }
}
