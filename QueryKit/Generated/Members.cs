namespace QueryKit.Generated;

using System.ComponentModel;
using System.Linq.Expressions;
using Binding;
using Memory;
using Trees;

// The members of a class or an interface. InnerMembers.cs has the members of a struct.

/// <summary>A number, a bool, a char, an enum, a date, a Guid, or a user struct.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class ValueMember<TOwner, V, TKind, TGet>(string name, Func<Expression<Func<TOwner, V>>> template)
    : MemberShape<TOwner, V>(name, false, template)
    where V : struct where TKind : struct, IValueKind<V> where TGet : struct, IValueGet<V>
{
    internal override Step? Test(in BoundClause clause)
        => ValueTests.Step<V, TKind, ValueStepMaker<V, TGet>>(default, clause);

    internal override Step Through(Step next) => new ValuePathStep<V, TGet>((InnerStep<V>)next);

    internal override Operand Read(Operand owner, bool nullGivesNull) => new ValueMemberOperand<V, TGet>((Operand<object>)owner, nullGivesNull);

    internal override SortKey SortKey() => new ValueKey<V, TGet>();
}

/// <summary>A <c>V?</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class NullableMember<TOwner, V, TKind, TGet>(string name, Func<Expression<Func<TOwner, V?>>> template)
    : MemberShape<TOwner, V?>(name, true, template)
    where V : struct where TKind : struct, IValueKind<V> where TGet : struct, INullableGet<V>
{
    public override TypeShape Shape { get; } = new NullableShape<V, TKind>();

    internal override Step? Test(in BoundClause clause)
        => ValueTests.Step<V, TKind, NullableStepMaker<V, TGet>>(new(new NullTest(clause, clause.AsText)), clause);

    internal override Step Through(Step next) => new NullablePathStep<V, TGet>((InnerStep<V?>)next);

    internal override Operand Read(Operand owner, bool nullGivesNull) => new NullableMemberOperand<V, TGet>((Operand<object>)owner, nullGivesNull);

    internal override SortKey SortKey() => new NullableKey<V, TGet>();
}

/// <summary>A string.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class TextMember<TOwner, TGet>(string name, bool allowsNull, Func<Expression<Func<TOwner, string?>>> template)
    : MemberShape<TOwner, string?>(name, allowsNull, template)
    where TGet : struct, IObjectGet
{
    internal override Step? Test(in BoundClause clause)
        => TextTests.Step(new TextStepMaker<TGet>(), clause);

    internal override Step Through(Step next) => new PathStep<TGet>(next);

    internal override Operand Read(Operand owner, bool nullGivesNull) => new ObjectMemberOperand<TGet>((Operand<object>)owner, nullGivesNull, typeof(string));

    internal override SortKey SortKey() => new ObjectKey<TGet>();
}

/// <summary>Any other class or interface.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class ObjectMember<TOwner, V, TGet>(string name, bool allowsNull, Func<Expression<Func<TOwner, V>>> template)
    : MemberShape<TOwner, V>(name, allowsNull, template)
    where TGet : struct, IObjectGet
{
    internal override Step? Test(in BoundClause clause)
        => Shape.InMemory.Test(clause) is { } step ? new PathStep<TGet>(step) : null;

    internal override Step Through(Step next) => new PathStep<TGet>(next);

    internal override Operand Read(Operand owner, bool nullGivesNull) => new ObjectMemberOperand<TGet>((Operand<object>)owner, nullGivesNull, typeof(V));

    internal override SortKey SortKey() => new ObjectKey<TGet>();
}

/// <summary>An <c>IEnumerable&lt;TItem&gt;</c> other than a string.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class CollectionMember<TOwner, TCollection, TItem, TGet>(
    string name, bool allowsNull, Func<Expression<Func<TOwner, TCollection>>> template)
    : MemberShape<TOwner, TCollection>(name, allowsNull, template)
    where TCollection : IEnumerable<TItem> where TGet : struct, IObjectGet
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
        => Shape.InMemory.Test(clause) is { } step ? new PathStep<TGet>(step) : null;

    internal override Step Through(Step next) => new PathStep<TGet>(next);

    internal override Operand Read(Operand owner, bool nullGivesNull) => new ObjectMemberOperand<TGet>((Operand<object>)owner, nullGivesNull, typeof(TCollection));

    internal override SortKey SortKey() => new ObjectKey<TGet>();
}
