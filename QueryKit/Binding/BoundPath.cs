namespace QueryKit.Binding;

using System.Linq.Expressions;
using Generated;

/// <summary>What a name of a filter reads: the members on the way to a value, or the lambda of a derived property.</summary>
internal readonly struct BoundPath
{
    private readonly MemberShape[]? _parents;
    private readonly MemberShape? _last;

    /// <param name="parents">Null for a path of one member, so that it allocates nothing.</param>
    /// <param name="last">The member with the value.</param>
    public BoundPath(MemberShape[]? parents, MemberShape last)
    {
        _parents = parents;
        _last = last;
        var firstCollection = 0;
        while (firstCollection < Parents.Length && Parents[firstCollection].Shape.Item is null)
        {
            firstCollection++;
        }

        ReadsItems = firstCollection < Parents.Length;
        Type = OperandType.Of(last.Shape);
        if (ReadsItems)
        {
            // v1 turns the Guid of an item into a text for every operator, but only right after the first collection
            ReadsItemsAsText = firstCollection == Parents.Length - 1 && Type is { IsCollection: false, Shape: var shape } && shape.NotNull.Type == typeof(Guid);
            Type = new OperandType(ReadsItemsAsText ? QueryKitMetadata.Of<string>() : Type.Shape, true);
        }
    }

    public BoundPath(Expression body, ParameterExpression row)
    {
        Body = body;
        Row = row;
        Type = OperandType.Of(body.Type);
    }

    /// <summary>The body of a derived property, which reads <see cref="Row"/>. Null for members.</summary>
    public Expression? Body { get; }

    public ParameterExpression? Row { get; }

    public ReadOnlySpan<MemberShape> Parents => _parents;

    public MemberShape Last => _last!;

    public OperandType Type { get; }

    /// <summary>True when the path goes through a collection, so it gives a value for each item.</summary>
    public bool ReadsItems { get; }

    /// <summary>True when the values are the texts of Guids.</summary>
    public bool ReadsItemsAsText { get; }

    /// <summary>The path without its last member. The path must have more than one.</summary>
    public BoundPath Parent
        => Body is MemberExpression { Expression: { } owner } ? new(owner, Row!) : new(_parents!.Length == 1 ? null : _parents[..^1], _parents[^1]);

    /// <summary>True when each member is a property that one value has. Only such a path is valid in arithmetic and on the right side.</summary>
    public bool IsPlainProperty
    {
        get
        {
            foreach (var parent in Parents)
            {
                if (parent.IsField)
                {
                    return false;
                }
            }

            return _last is { IsField: false } && !ReadsItems;
        }
    }

    /// <summary>The names of the members joined with '.'.</summary>
    public override string ToString() => _parents is null ? Last.Name : string.Join('.', _parents.Append(Last).Select(member => member.Name));
}
