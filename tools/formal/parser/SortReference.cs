namespace QueryKit.ParserCheck;

/// <summary>
/// The grammar of a sort, written to be read. A comma always ends a clause. The first word is the name, and the second is the direction.
/// A name that starts with '-' is always descending.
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
            if (direction is not (null or "asc" or "desc"))
            {
                return null;
            }

            names.Add(name.StartsWith('-') ? (name[1..], true) : (name, direction == "desc"));
        }

        return names;
    }
}
