namespace QueryKit.Memory;

using Generated;

internal abstract class SortKey
{
    public abstract IOrderedEnumerable<T> First<T>(IEnumerable<T> rows, bool descending);

    public abstract IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> rows, bool descending);
}

internal abstract class SortKey<TKey> : SortKey
{
    private protected abstract Delegate Key { get; }

    // T is the owner of the member. For a class, a Func<object, TKey> is a Func<T, TKey>, and C# cannot see that.
    public override IOrderedEnumerable<T> First<T>(IEnumerable<T> rows, bool descending)
        => descending ? rows.OrderByDescending((Func<T, TKey>)Key) : rows.OrderBy((Func<T, TKey>)Key);

    public override IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> rows, bool descending)
        => descending ? rows.ThenByDescending((Func<T, TKey>)Key) : rows.ThenBy((Func<T, TKey>)Key);
}

internal sealed class ValueKey<V, TGet> : SortKey<V> where V : struct where TGet : struct, IValueGet<V>
{
    private protected override Delegate Key => (Func<object, V>)TGet.Get;
}

internal sealed class NullableKey<V, TGet> : SortKey<V?> where V : struct where TGet : struct, INullableGet<V>
{
    private protected override Delegate Key => (Func<object, V?>)TGet.Get;
}

internal sealed class ObjectKey<TGet> : SortKey<object?> where TGet : struct, IObjectGet
{
    private protected override Delegate Key => (Func<object, object?>)TGet.Get;
}

internal sealed class InnerKey<TOwner, TKey, TGet> : SortKey<TKey> where TGet : struct, IInnerGet<TOwner, TKey>
{
    private protected override Delegate Key => (Func<TOwner, TKey>)(static owner => TGet.Get(in owner));
}
