namespace QueryKit.ParserCheck;

/// <summary>
/// The grammar of a sort, written to be read. A comma always ends a clause. The first word is the name, and the second is the direction.
/// </summary>
internal static class SortReference
{
    /// <summary>The names in order, each with its direction, or null when the word after a name is no direction.</summary>
    public static List<(string Name, bool IsDescending)>? Read(string text)
    {
        var names = new List<(string, bool)>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return names;
        }

        foreach (var clause in text.Split(','))
        {
            var words = clause.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var name = words.FirstOrDefault("");
            var direction = words.ElementAtOrDefault(1)?.ToLowerInvariant();
            if (name.StartsWith('-'))
            {
                names.Add((name[1..], true));
            }
            else if (direction is null or "asc" or "desc")
            {
                names.Add((name, direction == "desc"));
            }
            else
            {
                return null;
            }
        }

        return names;
    }
}
