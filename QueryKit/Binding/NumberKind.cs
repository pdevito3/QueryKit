namespace QueryKit.Binding;

/// <summary>How a number in memory takes part in arithmetic.</summary>
/// <param name="Type">
/// The type that picks the type of the next operator. A ulong and another whole number give a decimal that counts as a ulong,
/// so beside a double it becomes a double.
/// </param>
/// <param name="HasULong">Arithmetic with a ulong gave a wrapped number in v1, and it can give a number that is too large for a decimal.</param>
internal readonly record struct NumberKind(Type Type, bool HasULong)
{
    public static NumberKind Of(Type type) => new(type, type == typeof(ulong));

    /// <summary>Gives the type of the arithmetic on two operands, or null when a side is not a number. The result has a kind when a ulong is part of it.</summary>
    public (Type? Type, NumberKind? Result) With(NumberKind other)
    {
        var type = NumberTypes.ForArithmeticInMemory(Type, other.Type);
        var isWhole = type == typeof(decimal) && Type != type && other.Type != type;
        return (type, type is not null && (HasULong || other.HasULong) ? new(isWhole ? typeof(ulong) : type, HasULong: true) : null);
    }
}
