namespace QueryKit.Syntax;

using System.Numerics;
using Configuration;

/// <summary>
/// The operator texts and the query names of a configuration. A configuration can change between two parses,
/// so each parse builds its own table.
/// </summary>
internal readonly struct NameTable
{
    // The order in which v1 compares the aliases, which decides between two operators with the same text.
    // Each number is the value of a comparison operator.
    private static ReadOnlySpan<byte> AliasOrder =>
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 23, 15, 16, 17, 18, 19, 20, 21, 22, 13, 14];

    private static readonly string[] DefaultTexts =
    [
        "==", "!=", ">", "<", ">=", "<=", "@=", "_=", "_-=", "!@=", "!_=", "!_-=", "^^", "~~", "!~",
        "#==", "#!=", "#>", "#<", "#>=", "#<=", "^$", "!^$", "!^^"
    ];

    private readonly IQueryKitConfiguration? _config;

    // Bit n is set when the operator AliasOrder[n] has a text that is not the default one
    private readonly uint _aliases;

    public NameTable(IQueryKitConfiguration? config)
    {
        _config = config;
        if (config is null)
        {
            return;
        }

        for (var i = 0; i < AliasOrder.Length; i++)
        {
            if (OperatorText(config, AliasOrder[i]) != DefaultTexts[AliasOrder[i]])
            {
                _aliases |= 1u << i;
            }
        }

        AndAlias = config.AndOperator == "&&" ? null : config.AndOperator;
        OrAlias = config.OrOperator == "||" ? null : config.OrOperator;
    }

    public string? AndAlias { get; }

    public string? OrAlias { get; }

    public static ReadOnlySpan<string> DefaultOperators => DefaultTexts;

    /// <summary>The length of the longest operator alias that starts the text, or 0.</summary>
    public int MatchOperatorAlias(ReadOnlySpan<char> text, out byte op, out bool caseInsensitive, ref int reached)
    {
        op = 0;
        caseInsensitive = false;
        var longest = 0;
        for (var left = _aliases; left != 0; left &= left - 1)
        {
            var candidate = AliasOrder[BitOperations.TrailingZeroCount(left)];
            var alias = OperatorText(_config!, candidate);
            var appendix = _config!.CaseInsensitiveAppendix;
            if (alias?.Length > longest && MatchAlias(text, alias, "", ref reached))
            {
                (longest, op, caseInsensitive) = (alias.Length, candidate, false);
            }

            if (alias?.Length + appendix?.Length > longest && MatchAlias(text, alias, appendix, ref reached))
            {
                (longest, op, caseInsensitive) = (alias!.Length + appendix!.Length, candidate, true);
            }
        }

        return longest;
    }

    /// <summary>An alias is a whole word: whitespace or the end of the text must follow it.</summary>
    public static bool MatchAlias(ReadOnlySpan<char> text, ReadOnlySpan<char> alias, ReadOnlySpan<char> appendix, ref int reached)
    {
        var matched = CommonLength(text, alias);
        if (matched == alias.Length)
        {
            matched += CommonLength(text[matched..], appendix);
        }

        reached = Math.Max(reached, matched);
        return matched == alias.Length + appendix.Length
            && (matched == text.Length || char.IsWhiteSpace(text[matched]));

        // v1 compares an alias with the rules of the current culture
        static int CommonLength(ReadOnlySpan<char> text, ReadOnlySpan<char> alias)
        {
            var i = 0;
            while (i < alias.Length && i < text.Length
                && (text[i] == alias[i] || char.ToLower(text[i]) == char.ToLower(alias[i])))
            {
                i++;
            }

            return i;
        }
    }

    /// <summary>The length of the longest query name that starts the text, or 0.</summary>
    public int MatchQueryName(ReadOnlySpan<char> text, ref int reached)
    {
        if (_config?.PropertyMappings is not { } mappings)
        {
            return 0;
        }

        var longest = MatchQueryName(text, mappings.PropertyMappings, 0, ref reached);
        longest = MatchQueryName(text, mappings.DerivedPropertyMappings, longest, ref reached);
        return MatchQueryName(text, mappings.CustomOperationMappings, longest, ref reached);
    }

    private static int MatchQueryName(ReadOnlySpan<char> text, Dictionary<string, QueryKitPropertyInfo> mappings, int longest, ref int reached)
    {
        foreach (var info in mappings.Values)
        {
            if (info.QueryName is not { } name || name.Length <= longest)
            {
                continue;
            }

            var matched = 0;
            while (matched < name.Length && matched < text.Length
                && (text[matched] == name[matched] || char.ToLowerInvariant(text[matched]) == char.ToLowerInvariant(name[matched])))
            {
                matched++;
            }

            reached = Math.Max(reached, matched);
            if (matched == name.Length && (matched == text.Length || !ContinuesPath(text[matched])))
            {
                longest = matched;
            }
        }

        return longest;
    }

    private static bool ContinuesPath(char c) => char.IsLetterOrDigit(c) || c is '_' or '.';

    private static string? OperatorText(IQueryKitConfiguration config, byte op) => op switch
    {
        0 => config.EqualsOperator,
        1 => config.NotEqualsOperator,
        2 => config.GreaterThanOperator,
        3 => config.LessThanOperator,
        4 => config.GreaterThanOrEqualOperator,
        5 => config.LessThanOrEqualOperator,
        6 => config.ContainsOperator,
        7 => config.StartsWithOperator,
        8 => config.EndsWithOperator,
        9 => config.NotContainsOperator,
        10 => config.NotStartsWithOperator,
        11 => config.NotEndsWithOperator,
        12 => config.InOperator,
        13 => config.SoundsLikeOperator,
        14 => config.DoesNotSoundLikeOperator,
        15 => config.HasCountEqualToOperator,
        16 => config.HasCountNotEqualToOperator,
        17 => config.HasCountGreaterThanOperator,
        18 => config.HasCountLessThanOperator,
        19 => config.HasCountGreaterThanOrEqualOperator,
        20 => config.HasCountLessThanOrEqualOperator,
        21 => config.HasOperator,
        22 => config.DoesNotHaveOperator,
        _ => config.NotInOperator
    };
}
