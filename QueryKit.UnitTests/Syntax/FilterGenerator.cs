namespace QueryKit.UnitTests.Syntax;

using System.Text;

/// <summary>Makes texts that are filters, almost filters, or noise. The same seed gives the same texts.</summary>
internal sealed class FilterGenerator(int seed)
{
    // Each list starts with texts that are right in every configuration, and PickLikely prefers those
    private static readonly string[] Names =
        ["Title", "Author.Name", "a", "x_1", "FIRST", "new", "nullable", "abcdefab", "first", "first name", "last, first", "price (usd)", "years-old", "(raw)"];

    private static readonly string[] Operators =
        ["==", "!=", ">", "<", ">=", "<=", "@=", "_=", "_-=", "!@=", "!_=", "!_-=", "^^", "!^^", "~~", "!~", "#==", "#!=", "#>", "#<", "#>=", "#<=",
         "^$", "!^$", "==*", "%==", "%@=*", " eq ", " not eq ", " gt ", " gte ", " eq/i ", " in ", " IN ", " not in ", " has ", " contains ", " -eq ", " -gt ", " @@$ ", " @@$$ ", " %in ", " - ", " % ", " - 1 "];

    private static readonly string[] Values =
        ["null", "1", "-5", "1.5", ".5", "\"a\"", "\"\"", "\"a (b) && c\"", "\"\"\"a \"b\" c\"\"\"", "\"\"\" x \"\"\"", "true", "Active", "Author.Name",
         "2024-01-01", "2024-01-01T10:20:30Z", "2024-01-01T10:20:30.1234567+02:00", "10:20:30", "10:20:30.5",
         "3f2504e0-4f89-11d3-9a0c-0305e82c3301", "abcdefab-4f89-11d3-9a0c-0305e82c3301",
         "[1, 2]", "[\"a\" , b]", "[null,nope]", "@\"a\"", "@ 5", "@null",
         "new", "next", "5.", "2024-01-01T10", "10:20", "3f2504e0-4f89", "[ 1]", "[1 ]", "[]", "[a.b]", "[[1]]", "(5)", "(a + 1)", "((2))"];

    private static readonly string[] Logicals = ["&&", "||", " && ", " || ", " and ", " or ", " OR ", " -and ", " -or ", " + ", " * ", "&", " "];

    private const int RightNames = 8;
    private const int RightOperators = 27;
    private const int RightValues = 26;
    private const int RightLogicals = 4;

    private static readonly string[] Pieces =
        [.. Names, .. Operators, .. Values, .. Logicals, "(", ")", "(", ")", ",", "+", "-", "*", "/", "%", ".", "\"", "[", "]", "@", "\n", "\t", "\u00a0", "\u0661", "\u00bd", "\u0130", "\ud83d"];

    private readonly Random _random = new(seed);

    public string Next() => _random.Next(8) switch
    {
        < 3 => Filter(3),
        < 6 => Mutate(Filter(3)),
        6 => string.Concat(Enumerable.Range(0, _random.Next(1, 14)).Select(_ => Pick(Pieces))),
        _ => Noise()
    };

    private string Filter(int depth)
    {
        var text = new StringBuilder(Clause(depth));
        while (_random.Next(3) == 0)
        {
            text.Append(PickLikely(Logicals, RightLogicals)).Append(Clause(depth));
        }

        return text.ToString();
    }

    private string Clause(int depth) => _random.Next(depth > 0 ? 9 : 4) switch
    {
        < 4 => Name() + Space() + Operator() + Space() + Value(),
        4 => $"({Space()}{string.Join($"{Space()},{Space()}", Enumerable.Range(0, _random.Next(1, 4)).Select(_ => Name()))}{Space()}){Space()}{Operator()}{Space()}{Value()}",
        5 or 6 => Arithmetic(depth) + Space() + Operator() + Space() + (_random.Next(2) == 0 ? Value() : Arithmetic(depth)),
        _ => $"{Space()}({Space()}{Filter(depth - 1)}{Space()}){Space()}"
    };

    private string Arithmetic(int depth)
    {
        var text = new StringBuilder("(");
        do
        {
            text.Append(Space()).Append(_random.Next(6) switch
            {
                < 4 => Name(),
                4 when depth > 0 => Arithmetic(depth - 1),
                _ => _random.Next(20).ToString()
            }).Append(Space());
            if (_random.Next(3) == 0)
            {
                break;
            }

            text.Append("+-*/%"[_random.Next(5)]);
        }
        while (true);

        return text.Append(')').ToString();
    }

    private string Mutate(string text)
    {
        for (var i = _random.Next(1, 4); i > 0; i--)
        {
            var at = _random.Next(text.Length + 1);
            var length = Math.Min(_random.Next(1, 4), text.Length - at);
            text = _random.Next(3) switch
            {
                0 => text.Remove(at, length),
                1 => text.Insert(at, Pick(Pieces)),
                _ => text.Insert(at, text.Substring(at, length))
            };
        }

        return text;
    }

    private string Noise()
    {
        var characters = new char[_random.Next(40)];
        for (var i = 0; i < characters.Length; i++)
        {
            characters[i] = (char)(_random.Next(4) == 0 ? _random.Next(char.MaxValue + 1) : _random.Next(' ', '~' + 1));
        }

        return new string(characters);
    }

    private string Space() => _random.Next(3) == 0 ? " " : "";

    private string Name() => PickLikely(Names, RightNames);

    private string Operator() => PickLikely(Operators, RightOperators);

    private string Value() => PickLikely(Values, RightValues);

    private string PickLikely(string[] choices, int right) => choices[_random.Next(_random.Next(8) == 0 ? choices.Length : right)];

    private string Pick(string[] choices) => choices[_random.Next(choices.Length)];
}
