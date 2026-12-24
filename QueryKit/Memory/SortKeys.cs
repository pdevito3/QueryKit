namespace QueryKit.Memory;

using Binding;
using Generated;

/// <summary>Sorts rows by one key. A number or a date is not boxed.</summary>
internal abstract class SortKey
{
    public abstract IOrderedEnumerable<T> First<T>(IEnumerable<T> rows, bool descending);

    public abstract IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> rows, bool descending);

    /// <param name="row">The type of the row.</param>
    /// <param name="sort">The property to sort by.</param>
    public static SortKey Create(TypeShape row, in BoundSort sort)
    {
        if (sort.Derived is { DerivedExpression: { } body, DerivedParameter: { } parameter })
        {
            return sort.Shape.InMemory.SortKey(UserLambda.Of(body, parameter));
        }

        if (sort.Members is [var member])
        {
            return member.SortKey();
        }

        var read = row.InMemory.Row;
        foreach (var part in sort.Members!)
        {
            read = part.Read(read, nullGivesNull: true);
        }

        return sort.Shape.InMemory.SortKey(read);
    }
}

internal abstract class SortKey<TKey> : SortKey
{
    // A Func<object, TKey>, or a Func<TOwner, TKey> for the member of a struct
    private protected abstract Delegate Read { get; }

    public override IOrderedEnumerable<T> First<T>(IEnumerable<T> rows, bool descending)
        => descending ? rows.OrderByDescending(Of<T>()) : rows.OrderBy(Of<T>());

    public override IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> rows, bool descending)
        => descending ? rows.ThenByDescending(Of<T>()) : rows.ThenBy(Of<T>());

    // For a class, a Func<object, TKey> is a Func<T, TKey>, and C# cannot see that. A row that is a struct is boxed.
    private Func<T, TKey> Of<T>()
    {
        var read = Read;
        if (read is Func<T, TKey> same)
        {
            return same;
        }

        var untyped = (Func<object, TKey>)read;
        return row => untyped(row!);
    }
}

internal sealed class ValueKey<V, TGet> : SortKey<V> where V : struct where TGet : struct, IValueGet<V>
{
    private protected override Delegate Read => (Func<object, V>)TGet.Get;
}

internal sealed class NullableKey<V, TGet> : SortKey<V?> where V : struct where TGet : struct, INullableGet<V>
{
    private protected override Delegate Read => (Func<object, V?>)TGet.Get;
}

internal sealed class ObjectKey<TGet> : SortKey<object?> where TGet : struct, IObjectGet
{
    private protected override Delegate Read => (Func<object, object?>)TGet.Get;
}

internal sealed class InnerKey<TOwner, TKey, TGet> : SortKey<TKey> where TGet : struct, IInnerGet<TOwner, TKey>
{
    private protected override Delegate Read => (Func<TOwner, TKey>)(static owner => TGet.Get(in owner));
}

/// <summary>The result of a derived property.</summary>
internal sealed class ReadKey<TKey>(Func<object, TKey> read) : SortKey<TKey>
{
    private protected override Delegate Read => read;
}

/// <summary>A number or a date at the end of a path. A null on the path gives a null key.</summary>
internal sealed class OperandKey<V>(Operand<V> operand) : SortKey<V?> where V : struct
{
    private protected override Delegate Read => (Func<object, V?>)(row => operand.TryRead(row, out var key) ? key : null);
}

internal sealed class OperandObjectKey(Operand<object> operand) : SortKey<object?>
{
    private protected override Delegate Read => (Func<object, object?>)(row => operand.TryRead(row, out var key) ? key : null);
}
