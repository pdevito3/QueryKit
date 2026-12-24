namespace QueryKit.Binding;

using System.Linq.Expressions;
using Configuration;
using Generated;
using Operators;

/// <summary>One comparison with its value converted to the type of the member.</summary>
internal readonly record struct BoundClause(ComparisonOperator Operator, object? Value);

/// <summary>A comparison of a filter, with its names resolved and its value converted.</summary>
internal readonly struct BoundComparison
{
    public required ComparisonOperator Operator { get; init; }

    public required BoundPath Left { get; init; }

    /// <summary>True when the operator compares the text of a Guid.</summary>
    public bool LeftAsText { get; init; }

    /// <summary>The property on the right side. Null when the right side is <see cref="Value"/>.</summary>
    public BoundPath? Right { get; init; }

    public bool RightAsText { get; init; }

    public BoundValue Value { get; init; }

    public CaseInsensitiveMode CaseMode { get; init; }

    public Type? DbContextType { get; init; }
}

internal enum BoundValueKind : byte
{
    /// <summary>One value of the type of the shape, or null.</summary>
    Value,

    /// <summary>A <c>List&lt;T&gt;</c> with items of the type of the shape.</summary>
    List,

    /// <summary>A value that <c>HasConversion&lt;string&gt;</c> built from <see cref="BoundValue.Text"/>.</summary>
    Constructed,

    /// <summary>A null that a collection itself is compared with, and not its items.</summary>
    NullCollection
}

internal readonly record struct BoundValue(BoundValueKind Kind, TypeShape Shape, object? Value, string? Text = null);

/// <summary>
/// One term of arithmetic in postfix order: a property, a number, or the operator that joins the two results before it.
/// </summary>
internal readonly record struct BoundTerm(BoundPath? Path, object? Number, ExpressionType Operator);
