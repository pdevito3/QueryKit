namespace QueryKit;

// Holds one filter value for an expression tree. EF Core sends a field read on a captured object
// to the database as a parameter (@p), the same as a C# closure variable. A constant goes into the
// SQL as a literal, so each new value would compile a new query and a new database plan.
internal sealed class FilterValue<T>(T value) : IFilterValue
{
    public readonly T Value = value;

    object? IFilterValue.Value => Value;
}

internal interface IFilterValue
{
    object? Value { get; }
}
