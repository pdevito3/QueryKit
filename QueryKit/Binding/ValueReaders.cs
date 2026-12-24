namespace QueryKit.Binding;

using System.Globalization;

/// <summary>Reads the types that a filter can write as a value. Every type but TimeSpan uses the invariant culture.</summary>
internal static class ValueReaders
{
    /// <summary>True for a type that <see cref="Read"/> knows.</summary>
    public static bool CanRead(Type type)
        => type.IsEnum
            || Type.GetTypeCode(type) is not (TypeCode.Object or TypeCode.DBNull)
            || type == typeof(Guid) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(TimeSpan);

    /// <exception cref="FormatException">The text is not a value of the type.</exception>
    /// <exception cref="OverflowException">The number does not fit the type.</exception>
    /// <exception cref="ArgumentException">The text is not a name of the enum.</exception>
    public static object Read(Type type, ReadOnlySpan<char> text, bool inList)
    {
        if (type.IsEnum)
        {
            return Enum.Parse(type, text);
        }

        var culture = CultureInfo.InvariantCulture;
        return Type.GetTypeCode(type) switch
        {
            TypeCode.String => text.ToString(),
            TypeCode.Boolean => bool.Parse(text),
            TypeCode.Char => char.Parse(text.ToString()),
            TypeCode.SByte => sbyte.Parse(text, culture),
            TypeCode.Byte => byte.Parse(text, culture),
            TypeCode.Int16 => short.Parse(text, culture),
            TypeCode.UInt16 => ushort.Parse(text, culture),
            TypeCode.Int32 => int.Parse(text, culture),
            TypeCode.UInt32 => uint.Parse(text, culture),
            TypeCode.Int64 => long.Parse(text, culture),
            TypeCode.UInt64 => ulong.Parse(text, culture),
            TypeCode.Single => float.Parse(text, culture),
            TypeCode.Double => double.Parse(text, culture),
            TypeCode.Decimal => decimal.Parse(text, culture),
            TypeCode.DateTime => ReadDateTime(text, inList),
            _ when type == typeof(Guid) => Guid.Parse(text),
            _ when type == typeof(DateTimeOffset) => ReadDateTimeOffset(text, inList),
            _ when type == typeof(DateOnly) => DateOnly.Parse(text, culture),
            _ when type == typeof(TimeOnly) => ReadTimeOnly(text, inList),
            _ when type == typeof(TimeSpan) => TimeSpan.Parse(text),
            _ => throw new InvalidOperationException($"Unsupported value '{text}' for type '{type}'")
        };
    }

    // A single value with no offset is local. In a list it has no kind.
    private static DateTime ReadDateTime(ReadOnlySpan<char> text, bool inList)
    {
        if (inList)
        {
            return DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
        }

        return text.EndsWith("Z")
            ? DateTime.SpecifyKind(DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc)
            : DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
    }

    // Npgsql accepts a DateTimeOffset only with the offset 0. The UTC value is the same instant.
    private static DateTimeOffset ReadDateTimeOffset(ReadOnlySpan<char> text, bool inList)
    {
        var style = inList ? DateTimeStyles.None : text.EndsWith("Z") ? DateTimeStyles.AdjustToUniversal : DateTimeStyles.AssumeLocal;
        return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, style).ToUniversalTime();
    }

    // A single value has microseconds, the precision of a database.
    private static TimeOnly ReadTimeOnly(ReadOnlySpan<char> text, bool inList)
    {
        var time = TimeOnly.Parse(text, CultureInfo.InvariantCulture);
        return inList ? time : new TimeOnly(time.Ticks - time.Ticks % TimeSpan.TicksPerMicrosecond);
    }
}
