namespace QueryKit.Binding;

using Operators;

/// <summary>One comparison with its value converted to the type of the member.</summary>
internal readonly record struct BoundClause(ComparisonOperator Operator, object? Value);
