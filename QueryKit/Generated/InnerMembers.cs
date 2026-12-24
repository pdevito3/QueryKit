namespace QueryKit.Generated;

using System.ComponentModel;
using System.Linq.Expressions;
using Binding;
using Memory;
using Trees;

// The members of a struct, read by reference with no boxing. The kinds match the ones in Members.cs. TOwner has no struct
// constraint, because a Nullable<T> owns HasValue and Value and does not satisfy it.

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerMember<TOwner, V, TKind, TGet>(string name, Func<Expression<Func<TOwner, V>>> template)
    : MemberShape<TOwner, V>(name, false, template)
    where V : struct where TKind : struct, IValueKind<V> where TGet : struct, IInnerGet<TOwner, V>
{
    internal override Step? Test(in BoundClause clause)
        => ValueTests.Step<V, TKind, InnerStepMaker<TOwner, V, TGet>>(default, clause);

    internal override Step Through(Step next) => new InnerPathStep<TOwner, V, TGet>((InnerStep<V>)next);

    // A V? owns HasValue and Value, and its operand is an Operand<V>
    internal override Operand Read(Operand owner, bool nullGivesNull)
        => owner is Operand<TOwner> direct ? new InnerMemberOperand<TOwner, V, TGet>(direct, typeof(V))
            : Name == "HasValue" ? owner.HasValue(nullGivesNull)
            : owner.Value(nullGivesNull);

    internal override SortKey SortKey() => new InnerKey<TOwner, V, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerNullableMember<TOwner, V, TKind, TGet>(string name, Func<Expression<Func<TOwner, V?>>> template)
    : MemberShape<TOwner, V?>(name, true, template)
    where V : struct where TKind : struct, IValueKind<V> where TGet : struct, IInnerGet<TOwner, V?>
{
    public override TypeShape Shape { get; } = new NullableShape<V, TKind>();

    internal override Step? Test(in BoundClause clause)
        => ValueTests.Step<V, TKind, InnerNullableStepMaker<TOwner, V, TGet>>(new(new NullTest(clause, clause.AsText)), clause);

    internal override Step Through(Step next) => new InnerPathStep<TOwner, V?, TGet>((InnerStep<V?>)next);

    internal override Operand Read(Operand owner, bool nullGivesNull)
        => new UnwrappedOperand<V>(new InnerMemberOperand<TOwner, V?, TGet>((Operand<TOwner>)owner, typeof(V?)));

    internal override SortKey SortKey() => new InnerKey<TOwner, V?, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerTextMember<TOwner, TGet>(string name, bool allowsNull, Func<Expression<Func<TOwner, string?>>> template)
    : MemberShape<TOwner, string?>(name, allowsNull, template)
    where TGet : struct, IInnerGet<TOwner, object?>
{
    internal override Step? Test(in BoundClause clause)
        => TextTests.Step(new InnerTextStepMaker<TOwner, TGet>(), clause);

    internal override Step Through(Step next) => new InnerObjectStep<TOwner, TGet>(next);

    internal override Operand Read(Operand owner, bool nullGivesNull)
        => new InnerMemberOperand<TOwner, object?, TGet>((Operand<TOwner>)owner, typeof(string));

    internal override SortKey SortKey() => new InnerKey<TOwner, object?, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerObjectMember<TOwner, V, TGet>(string name, bool allowsNull, Func<Expression<Func<TOwner, V>>> template)
    : MemberShape<TOwner, V>(name, allowsNull, template)
    where TGet : struct, IInnerGet<TOwner, object?>
{
    internal override Step? Test(in BoundClause clause)
        => Shape.InMemory.Test(clause) is { } step ? new InnerObjectStep<TOwner, TGet>(step) : null;

    internal override Step Through(Step next) => new InnerObjectStep<TOwner, TGet>(next);

    internal override Operand Read(Operand owner, bool nullGivesNull)
        => new InnerMemberOperand<TOwner, object?, TGet>((Operand<TOwner>)owner, typeof(V));

    internal override SortKey SortKey() => new InnerKey<TOwner, object?, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerCollectionMember<TOwner, TCollection, TItem, TGet>(
    string name, bool allowsNull, Func<Expression<Func<TOwner, TCollection>>> template)
    : MemberShape<TOwner, TCollection>(name, allowsNull, template)
    where TCollection : IEnumerable<TItem> where TGet : struct, IInnerGet<TOwner, object?>
{
    internal override MethodCallExpression OnItems(Expression items)
    {
        var item = Expression.Parameter(typeof(TOwner), "y");
        return MemberCalls<TOwner, TItem>.SelectMany(items, On(item), item);
    }

    internal override MethodCallExpression OnSelectedItems(Expression items)
    {
        var item = Expression.Parameter(typeof(TOwner), "y");
        return MemberCalls<TOwner, TItem>.SelectMany<TCollection>(items, On(item), item);
    }

    internal override Step? Test(in BoundClause clause)
        => Shape.InMemory.Test(clause) is { } step ? new InnerObjectStep<TOwner, TGet>(step) : null;

    internal override Step Through(Step next) => new InnerObjectStep<TOwner, TGet>(next);

    internal override Operand Read(Operand owner, bool nullGivesNull)
        => new InnerMemberOperand<TOwner, object?, TGet>((Operand<TOwner>)owner, typeof(TCollection));

    internal override SortKey SortKey() => new InnerKey<TOwner, object?, TGet>();
}
