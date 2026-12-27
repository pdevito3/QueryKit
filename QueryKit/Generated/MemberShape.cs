namespace QueryKit.Generated;

using System.ComponentModel;
using System.Linq.Expressions;
using Binding;
using Memory;
using Trees;

/// <summary>One member of a type. No caller sees the type arguments.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class MemberShape
{
    private BoundPath? _path;

    private protected MemberShape(string name, bool allowsNull)
    {
        Name = name;
        AllowsNull = allowsNull;
    }

    public string Name { get; }

    /// <summary>False when the member is declared as a type that cannot be null.</summary>
    public bool AllowsNull { get; }

    /// <summary>True for a public field. A sort, an arithmetic expression, and one word on the right side read only properties.</summary>
    public bool IsField { get; init; }

    /// <summary>The shape of the member's own type.</summary>
    public abstract TypeShape Shape { get; }

    /// <summary>The path of this member alone, kept until a later registration changes the shape of the type.</summary>
    internal BoundPath Path
        => _path is { } path && path.Type.Shape == OperandType.Of(Shape).Shape ? path : _path = new BoundPath(null, this);

    /// <summary>False when the loaded version of the assembly does not have the member that the shape was built with.</summary>
    internal abstract bool Exists { get; }

    /// <summary>Reads the member in an expression tree.</summary>
    internal abstract Expression On(Expression owner);

    /// <summary>Reads the member of each item: a <c>Select</c>, or a <c>SelectMany</c> when the member is a collection.</summary>
    internal abstract MethodCallExpression OnItems(Expression items);

    /// <summary>Compares the member of a row. Returns null when the type of the member does not have the operator.</summary>
    internal abstract Step? Test(in BoundClause clause);

    /// <summary>Gives the value of the member to a step.</summary>
    /// <param name="next">The step for the value.</param>
    /// <param name="ofNull">The result for a null. When it is null, <paramref name="next"/> tests the null.</param>
    internal abstract Step Through(Step next, bool? ofNull);

    /// <summary>Reads the member as one side of a comparison or as a part of a path. The member of a null is null.</summary>
    /// <param name="owner">Reads the object or the struct that has the member.</param>
    internal abstract Operand Read(Operand owner);

    internal abstract SortKey SortKey();
}

/// <summary>A member whose expression the C# compiler made from <paramref name="template"/>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class MemberShape<TOwner, V> : MemberShape
{
    private readonly Func<Expression<Func<TOwner, V>>> _template;
    private MemberExpression? _body;
    private bool _missing;

    private protected MemberShape(string name, bool allowsNull, Func<Expression<Func<TOwner, V>>> template) : base(name, allowsNull)
    {
        _template = template;
    }

    public override TypeShape Shape => QueryKitMetadata.Of<V>();

    internal override bool Exists => Body is not null;

    internal override Expression On(Expression owner)
        => (Body ?? throw new MissingMemberException(typeof(TOwner).ToString(), Name)).Update(owner);

    internal override MethodCallExpression OnItems(Expression items)
    {
        var item = Expression.Parameter(typeof(TOwner), "y");
        return MemberCalls<TOwner, V>.Select(items, On(item), item);
    }

    private MemberExpression? Body
    {
        get
        {
            if (_body is null && !_missing)
            {
                try
                {
                    _body = (MemberExpression)_template().Body;
                }
                catch (Exception e) when (e is MissingMemberException || QueryKitMetadata.IsMissingType(e))
                {
                    _missing = true;
                }
            }

            return _body;
        }
    }
}

// Takes the place of a member whose type the loaded assemblies do not have.
internal sealed class AbsentMember() : MemberShape("", true)
{
    public override TypeShape Shape => throw new NotSupportedException();

    internal override bool Exists => false;

    internal override Expression On(Expression owner) => throw new NotSupportedException();

    internal override MethodCallExpression OnItems(Expression items) => throw new NotSupportedException();

    internal override Step? Test(in BoundClause clause) => throw new NotSupportedException();

    internal override Step Through(Step next, bool? ofNull) => throw new NotSupportedException();

    internal override Operand Read(Operand owner) => throw new NotSupportedException();

    internal override SortKey SortKey() => throw new NotSupportedException();
}
