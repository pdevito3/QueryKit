namespace QueryKit.Binding;

using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Configuration;
using Generated;
using Operators;

/// <summary>One comparison with its value converted to the type of the member.</summary>
/// <param name="Operator">The operator.</param>
/// <param name="Value">A value of the type of the member, a <c>List&lt;T&gt;</c> of that type for the in operators, or null.</param>
/// <param name="CaseMode">How an operator that ignores case changes the texts.</param>
/// <param name="AsText">True when the member is a Guid and the value is a text.</param>
/// <param name="IsOnItem">True when the member is one of the items of a collection, or a part of an item.</param>
internal readonly record struct BoundClause(
    ComparisonOperator Operator,
    object? Value,
    CaseInsensitiveMode CaseMode = CaseInsensitiveMode.Lower,
    bool AsText = false,
    bool IsOnItem = false);

/// <summary>A comparison of a filter, with its names resolved and its value converted.</summary>
/// <remarks>It refers to the paths and does not hold them, because a copy of a path takes as long as the lookup of a name.</remarks>
internal readonly ref struct BoundComparison
{
    private readonly ref readonly BoundPath _left;
    private readonly ref readonly BoundPath _right;

    /// <summary>Compares a property with <see cref="Value"/>.</summary>
    public BoundComparison(ref readonly BoundPath left)
    {
        _left = ref left;
    }

    /// <summary>Compares two properties.</summary>
    public BoundComparison(ref readonly BoundPath left, ref readonly BoundPath right)
    {
        _left = ref left;
        _right = ref right;
    }

    public required ComparisonOperator Operator { get; init; }

    public ref readonly BoundPath Left => ref _left;

    /// <summary>True when the operator compares the text of a Guid.</summary>
    public bool LeftAsText { get; init; }

    /// <summary>True when the right side is <see cref="Right"/>, and false when it is <see cref="Value"/>.</summary>
    public bool HasRight => !Unsafe.IsNullRef(in _right);

    public ref readonly BoundPath Right => ref _right;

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
