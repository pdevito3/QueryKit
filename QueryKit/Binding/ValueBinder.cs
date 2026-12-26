namespace QueryKit.Binding;

using System.Collections;
using System.Globalization;
using System.Text;
using Exceptions;
using Generated;
using Operators;
using Syntax;

/// <summary>Converts the value on the right side of a comparison.</summary>
internal readonly ref struct ValueBinder(ReadOnlySpan<char> filter, ref readonly SyntaxBuffer nodes, DateTimeKind withoutOffset)
{
    private const string Null = "null";

    private readonly ReadOnlySpan<char> _filter = filter;
    private readonly ref readonly SyntaxBuffer _nodes = ref nodes;

    /// <summary>The value as the filter wrote it, without quotes.</summary>
    public ReadOnlySpan<char> TextOf(in SyntaxNode node)
    {
        var text = node.Text.In(_filter);
        return (node.Flags & NodeFlags.AtPrefix) == 0 ? text : string.Concat("@", text);
    }

    /// <param name="node">The value.</param>
    /// <param name="op">The operator of the comparison.</param>
    /// <param name="type">The type of the left side.</param>
    /// <param name="name">The left side as the filter wrote it, for an error.</param>
    /// <param name="mapping">The configuration of the left side, which can have a conversion.</param>
    public BoundValue Bind(in SyntaxNode node, ComparisonOperator op, OperandType type, TextSpan name, QueryKitPropertyInfo? mapping)
    {
        var text = TextOf(node);
        var shape = type.Shape;
        if (type.IsCollection)
        {
            if (op.IsCountOperator() && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            {
                return new BoundValue(BoundValueKind.Value, QueryKitMetadata.Of<int>(), count);
            }

            shape = OperandType.LastItem(shape);
        }
        else if (mapping is { UsesConversion: true, ConversionTargetType: { } target } && !IsKnown(shape.NotNull.Type))
        {
            if (target == typeof(string) && (shape.NotNull.HasTextConstructor || text is Null && AllowsNull(shape)))
            {
                return BindConversion(node, op, shape, name);
            }

            shape = QueryKitMetadata.Of(target);
        }

        var one = shape.NotNull.Type;
        if (one == typeof(Guid) && op.IsStringComparisonOperator())
        {
            return BindGuidText(node, op, shape, name, mapping);
        }

        // A quoted "null" is a text for a string. No other type has a text null.
        return text is not Null || !AllowsNull(shape) || !IsKnown(one) || node.Kind == NodeKind.Text && one == typeof(string)
            ? Read(node, op, shape, name)
            : new BoundValue(BoundValueKind.Value, shape, null);
    }

    // For an operator that compares the text of a Guid
    private BoundValue BindGuidText(in SyntaxNode node, ComparisonOperator op, TypeShape guid, TextSpan name, QueryKitPropertyInfo? mapping)
    {
        var text = QueryKitMetadata.Of<string>();
        var readsText = mapping is { UsesConversion: true } && mapping.ConversionTargetType == typeof(string);
        if (TextOf(node) is Null && !(readsText && node.Kind == NodeKind.Text))
        {
            return AllowsNull(guid) || readsText ? new BoundValue(BoundValueKind.Value, text, null) : throw NoNull(name, guid.Type);
        }

        return Read(node, op, text, name);
    }

    /// <summary>Converts a value for a custom operation, which has no type.</summary>
    public object? BindUntyped(in SyntaxNode node)
    {
        if (node.Kind == NodeKind.List)
        {
            return ListText(node);
        }

        ThrowIfWord(node, typeof(string));
        var text = TextOf(node);
        var isQuoted = node.Kind == NodeKind.Text;
        if (!isQuoted)
        {
            if (text is Null)
            {
                return null;
            }

            if (bool.TryParse(text, out var flag))
            {
                return flag;
            }

            if (ReadNumber(text, NumberStyles.Any, NumberStyles.Any, NumberStyles.Any) is { } number)
            {
                return number;
            }
        }

        var reached = 0;
        if ((!isQuoted || text.Length > 0 && ValueFormats.Date(text, ref reached) == text.Length)
            && ValueReaders.TryReadDateTime(text, withoutOffset, out var date))
        {
            return date;
        }

        return Guid.TryParse(text, out var guid) ? guid : text.ToString();
    }

    /// <summary>Reads a number as an int, or else as a decimal, or else as a double.</summary>
    public static object? ReadNumber(
        ReadOnlySpan<char> text,
        NumberStyles whole = NumberStyles.Integer,
        NumberStyles exact = NumberStyles.Number,
        NumberStyles real = NumberStyles.Float)
        => int.TryParse(text, whole, CultureInfo.InvariantCulture, out var asInt) ? asInt
            : decimal.TryParse(text, exact, CultureInfo.InvariantCulture, out var asDecimal) ? asDecimal
            : double.TryParse(text, real, CultureInfo.InvariantCulture, out var asDouble) ? asDouble
            : null;

    // One word is a value only for a type that can read it, such as an enum. Text needs quotes.
    public void ThrowIfWord(in SyntaxNode node, Type type)
    {
        if (node.Kind == NodeKind.Bare && (type == typeof(string) || type == typeof(char)) && !bool.TryParse(TextOf(node), out _))
        {
            throw ParseError.At(_filter, node.Text.Start);
        }
    }

    private static bool IsKnown(Type type) => ValueReaders.CanRead(type) || type == typeof(object);

    private static bool AllowsNull(TypeShape shape) => shape.OrNull == shape.Type;

    private static bool IsQuotedList(in SyntaxNode node, ComparisonOperator op, ReadOnlySpan<char> text)
        => op.TakesList && node.Kind == NodeKind.Text && text is ['[', .., ']'];

    private BoundValue Read(in SyntaxNode node, ComparisonOperator op, TypeShape shape, TextSpan name)
    {
        var text = TextOf(node);
        if (shape.Type == typeof(object))
        {
            return bool.TryParse(text, out var flag)
                ? new BoundValue(BoundValueKind.Value, QueryKitMetadata.Of<bool>(), flag)
                : throw new InvalidOperationException($"Unsupported value '{text}' for type 'Object'");
        }

        var one = shape.NotNull;
        if (!ValueReaders.CanRead(one.Type))
        {
            throw new InvalidOperationException($"Unsupported value '{text}' for type '{one.Type}'");
        }

        if (node.Kind == NodeKind.List || IsQuotedList(node, op, text))
        {
            // An in operator finds the left side in the list, so the items have the type of the left side
            var itemShape = op.TakesList ? shape : one;
            return new BoundValue(BoundValueKind.List, itemShape, ReadItems(node, itemShape, name));
        }

        ThrowIfWord(node, one.Type);
        return new BoundValue(BoundValueKind.Value, shape, Convert(one, text, false, name));
    }

    private BoundValue BindConversion(in SyntaxNode node, ComparisonOperator op, TypeShape shape, TextSpan name)
    {
        var text = TextOf(node);
        if (text is Null && AllowsNull(shape))
        {
            return new BoundValue(BoundValueKind.Value, shape, null);
        }

        var one = shape.NotNull;
        if (node.Kind == NodeKind.Null)
        {
            throw NoNull(name, one.Type);
        }

        if (op.TakesList && (node.Kind == NodeKind.List || IsQuotedList(node, op, text)))
        {
            var items = shape.NewList();
            foreach (var item in node.Kind == NodeKind.List ? WrittenItems(node) : SplitQuotedList(text))
            {
                items.Add(item is not null ? Construct(one, item, name) : AllowsNull(shape) ? null : throw NoNull(name, one.Type));
            }

            return new BoundValue(BoundValueKind.List, shape, items);
        }

        ThrowIfWord(node, typeof(string));
        var written = node.Kind == NodeKind.List ? ListText(node) : text.ToString();
        return new BoundValue(BoundValueKind.Constructed, shape, Construct(one, written, name), written);
    }

    private object Convert(TypeShape shape, ReadOnlySpan<char> text, bool inList, TextSpan name)
    {
        try
        {
            return shape.Parse(text, inList, withoutOffset);
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
        {
            throw new ParsingException(text.ToString(), name.In(_filter).ToString(), shape.Type, e);
        }
    }

    // The type is the consumer's, so its constructor can throw any exception for a text that it refuses.
    private object Construct(TypeShape shape, string text, TextSpan name)
    {
        try
        {
            return shape.Construct(text);
        }
        catch (Exception e)
        {
            throw new ParsingException(text, name.In(_filter).ToString(), shape.Type, e);
        }
    }

    private ParsingException NoNull(TextSpan name, Type type)
        => new(Null, name.In(_filter).ToString(), type, new FormatException($"The type '{type}' has no null."));

    private IList ReadItems(in SyntaxNode node, TypeShape shape, TextSpan name)
    {
        var items = shape.NewList();
        var one = shape.NotNull;
        if (node.Kind == NodeKind.List)
        {
            for (var i = node.First; i >= 0; i = _nodes[i].Next)
            {
                ThrowIfWord(_nodes[i], one.Type);
                items.Add(_nodes[i].Kind == NodeKind.Null && AllowsNull(shape) ? null : Convert(one, TextOf(_nodes[i]), true, name));
            }

            return items;
        }

        foreach (var item in SplitQuotedList(TextOf(node)))
        {
            var hasQuotes = one.Type == typeof(string) && item is ['"', ..] and [.., '"'];
            items.Add(item is null && AllowsNull(shape) ? null : Convert(one, hasQuotes ? item!.Trim('"') : item ?? Null, true, name));
        }

        return items;
    }

    // An unquoted null is null
    private List<string?> WrittenItems(in SyntaxNode list)
    {
        var items = new List<string?>();
        for (var i = list.First; i >= 0; i = _nodes[i].Next)
        {
            ThrowIfWord(_nodes[i], typeof(string));
            items.Add(_nodes[i].Kind == NodeKind.Null ? null : TextOf(_nodes[i]).ToString());
        }

        return items;
    }

    // The in operators also read a quoted text such as "[a, b]" as a list. A backslash keeps the character after it.
    // The word null is null there too.
    private static List<string?> SplitQuotedList(ReadOnlySpan<char> list)
    {
        var items = new List<string?>();
        var item = new StringBuilder();
        var content = list[1..^1];
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] == '\\' && i + 1 < content.Length)
            {
                item.Append(content[++i]);
            }
            else if (content[i] == ',')
            {
                items.Add(Written(item));
                item.Clear();
            }
            else
            {
                item.Append(content[i]);
            }
        }

        items.Add(Written(item));
        return items;

        static string? Written(StringBuilder item) => item.ToString().Trim() is var text && text == Null ? null : text;
    }

    private string ListText(in SyntaxNode list) => $"[{string.Join(',', WrittenItems(list).Select(item => item ?? Null))}]";
}
