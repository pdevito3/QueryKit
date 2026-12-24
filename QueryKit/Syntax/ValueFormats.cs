namespace QueryKit.Syntax;

/// <summary>
/// The values with a fixed format. Each method gives the length of the value that starts the text, or 0,
/// and moves <c>reached</c> to the first character that does not fit the format.
/// </summary>
internal static class ValueFormats
{
    public static int Guid(ReadOnlySpan<char> text, ref int reached)
        => Match(text, 0, "hhhhhhhh-hhhh-hhhh-hhhh-hhhhhhhhhhhh", ref reached);

    public static int Date(ReadOnlySpan<char> text, ref int reached)
    {
        var length = Match(text, 0, "dddd-dd-dd", ref reached);
        if (length == 0)
        {
            return 0;
        }

        length += Match(text, length, "Tdd:dd:dd", ref reached);
        length += Fraction(text, length, ref reached);
        if (length < text.Length && text[length] == 'Z')
        {
            return length + 1;
        }

        var offset = Math.Max(Match(text, length, "+dd", ref reached), Match(text, length, "-dd", ref reached));
        return offset == 0 ? length : length + offset + Match(text, length + offset, ":dd", ref reached);
    }

    public static int Time(ReadOnlySpan<char> text, ref int reached)
    {
        var length = Match(text, 0, "dd:dd:dd", ref reached);
        return length == 0 ? 0 : length + Fraction(text, length, ref reached);
    }

    public static int Number(ReadOnlySpan<char> text, ref int reached)
    {
        var length = text.StartsWith('-') ? 1 : 0;
        var whole = Digits(text[length..]);
        length += whole;
        if (length == text.Length || text[length] != '.')
        {
            reached = Math.Max(reached, length);
            return whole == 0 ? 0 : length;
        }

        var fraction = Digits(text[(length + 1)..]);
        reached = Math.Max(reached, length + 1 + fraction);
        return fraction == 0 ? 0 : length + 1 + fraction;

        static int Digits(ReadOnlySpan<char> text)
        {
            var i = 0;
            while (i < text.Length && char.IsNumber(text[i]))
            {
                i++;
            }

            return i;
        }
    }

    private static int Fraction(ReadOnlySpan<char> text, int start, ref int reached)
    {
        const int maxDigits = 7;
        if (start == text.Length || text[start] != '.')
        {
            return 0;
        }

        var end = start + 1;
        while (end < text.Length && end - start <= maxDigits && char.IsDigit(text[end]))
        {
            end++;
        }

        reached = Math.Max(reached, end);
        return end == start + 1 ? 0 : end - start;
    }

    // In a format, 'd' is a digit, 'h' is a hexadecimal digit, and any other character is itself
    private static int Match(ReadOnlySpan<char> text, int start, string format, ref int reached)
    {
        for (var i = 0; i < format.Length; i++)
        {
            var at = start + i;
            var fits = at < text.Length && format[i] switch
            {
                'd' => char.IsDigit(text[at]),
                'h' => char.IsAsciiHexDigit(text[at]),
                var expected => text[at] == expected
            };
            if (!fits)
            {
                reached = Math.Max(reached, at);
                return 0;
            }
        }

        return format.Length;
    }
}
