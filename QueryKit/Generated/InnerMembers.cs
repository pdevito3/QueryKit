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
        => TKind.Step(new InnerStepMaker<TOwner, V, TGet>(), clause.Operator, (V)clause.Value!);

    internal override Step Through(Step next, bool all) => new InnerPathStep<TOwner, V, TGet>((InnerStep<V>)next);

    internal override SortKey SortKey() => new InnerKey<TOwner, V, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerNullableMember<TOwner, V, TKind, TGet>(string name, Func<Expression<Func<TOwner, V?>>> template)
    : MemberShape<TOwner, V?>(name, true, template)
    where V : struct where TKind : struct, IValueKind<V> where TGet : struct, IInnerGet<TOwner, V?>
{
    public override TypeShape Shape { get; } = new NullableShape<V, TKind>();

    internal override Step? Test(in BoundClause clause)
        => clause.Value is null
            ? new InnerNullableStep<TOwner, V, TGet, Never<V>>(default, NullTests.OfNull(clause.Operator), NullTests.OfValue(clause.Operator))
            : TKind.Step(new InnerNullableStepMaker<TOwner, V, TGet>(NullTests.OfValue(clause.Operator)), clause.Operator, (V)clause.Value);

    internal override Step Through(Step next, bool all) => new InnerPathStep<TOwner, V?, TGet>((InnerStep<V?>)next);

    internal override SortKey SortKey() => new InnerKey<TOwner, V?, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerTextMember<TOwner, TGet>(string name, bool allowsNull, Func<Expression<Func<TOwner, string?>>> template)
    : MemberShape<TOwner, string?>(name, allowsNull, template)
    where TGet : struct, IInnerGet<TOwner, object?>
{
    internal override Step? Test(in BoundClause clause)
        => TextTests.Step(new InnerTextStepMaker<TOwner, TGet>(), clause.Operator, (string?)clause.Value);

    internal override Step Through(Step next, bool all) => new InnerObjectStep<TOwner, TGet>(next);

    internal override SortKey SortKey() => new InnerKey<TOwner, object?, TGet>();
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class InnerObjectMember<TOwner, V, TGet>(string name, bool allowsNull, Func<Expression<Func<TOwner, V>>> template)
    : MemberShape<TOwner, V>(name, allowsNull, template)
    where TGet : struct, IInnerGet<TOwner, object?>
{
    internal override Step? Test(in BoundClause clause)
        => clause.Value is null && NullTests.Step<Itself>(clause.Operator) is { } step ? new InnerObjectStep<TOwner, TGet>(step) : null;

    internal override Step Through(Step next, bool all) => new InnerObjectStep<TOwner, TGet>(next);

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
        => clause.Value is null && NullTests.Step<Itself>(clause.Operator) is { } step ? new InnerObjectStep<TOwner, TGet>(step) : null;

    internal override Step Through(Step next, bool all)
        => new InnerObjectStep<TOwner, TGet>(typeof(TItem).IsValueType
            ? new ValueItemsStep<TItem, Itself>((InnerStep<TItem>)next, all)
            : new ObjectItemsStep<Itself>(next, all));

    internal override SortKey SortKey() => new InnerKey<TOwner, object?, TGet>();
}
