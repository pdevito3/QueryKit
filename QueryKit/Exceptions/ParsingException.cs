namespace QueryKit.Exceptions;

public sealed class ParsingException : QueryKitException
{
    public ParsingException(Exception exception)
        : base(BaseMessage, exception)
    {
    }

    // A filter value that does not convert to the type of its property. The client sent the value and the property,
    // so the message can name them.
    public ParsingException(string value, string propertyName, Type targetType, Exception exception)
        : base($"The value '{value}' is not a valid {targetType.Name} for the filter property '{propertyName}'.", exception)
    {
        Value = value;
        PropertyName = propertyName;
        TargetType = targetType;
    }

    internal ParsingException(int line, int column)
        : base($"{BaseMessage} Failed at Line {line}, Column {column}.")
    {
        Line = line;
        Column = column;
    }

    /// <summary>The filter property of a value that does not convert. Null for a syntax failure.</summary>
    public string? PropertyName { get; }

    /// <summary>The type that the value did not convert to. Null for a syntax failure.</summary>
    public Type? TargetType { get; }

    /// <summary>
    /// The value that did not convert, as the client wrote it. Null for a syntax failure.
    /// This is user input: do not write it to a log or a trace without the same care as the rest of the request.
    /// </summary>
    public string? Value { get; }

    /// <summary>The line of a syntax failure, from 1. Null when the failure is not a syntax failure.</summary>
    public int? Line { get; }

    /// <summary>The column of a syntax failure, from 1. Null when the failure is not a syntax failure.</summary>
    public int? Column { get; }

    private const string BaseMessage = "There was a parsing failure, likely due to an invalid comparison or logical operator. You may also be missing double quotes surrounding a string or guid.";
}
