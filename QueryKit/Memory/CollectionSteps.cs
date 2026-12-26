namespace QueryKit.Memory;

using System.Runtime.InteropServices;
using Generated;

/// <summary>Tests the items of a collection. A null collection has no items.</summary>
/// <param name="item">The clause on one item. For a value type, it is an <see cref="InnerStep{T}"/>, so no item is boxed.</param>
/// <param name="all">True when every item must match, and false when one is enough.</param>
/// <param name="ofNull">The result for a null item. When it is null, <paramref name="item"/> tests the null.</param>
internal sealed class ItemsStep<T>(Step item, bool all, bool? ofNull) : Step
{
    // A cast for each item is slow, so there is one here
    private readonly InnerStep<T>? _value = typeof(T).IsValueType ? (InnerStep<T>)item : null;

    public override bool Test(object? row) => Go(Matches(row), row);

    private bool Matches(object? items)
    {
        if (items is null)
        {
            return all;
        }

        if (ItemSpans.TryGet<T>(items, out var span))
        {
            foreach (ref readonly var value in span)
            {
                if (Is(in value) != all)
                {
                    return !all;
                }
            }

            return all;
        }

        foreach (var value in (IEnumerable<T>)items)
        {
            if (Is(in value) != all)
            {
                return !all;
            }
        }

        return all;
    }

    private bool Is(in T value)
        => value is null && ofNull is { } result ? result
            : typeof(T).IsValueType ? _value!.Is(in value)
            : item.Test(value);
}

/// <summary>The clause that an operator such as <c>!^$</c> negates as a whole.</summary>
internal sealed class NotStep(Step inner) : Step
{
    public override bool Test(object? row) => Go(!inner.Test(row), row);
}

internal static class ItemSpans
{
    /// <summary>Reads an array or a list with no enumerator.</summary>
    public static bool TryGet<T>(object items, out ReadOnlySpan<T> span)
    {
        if (items is T[] array)
        {
            span = array;
            return true;
        }

        // A type that derives from List<T> can have its own enumerator
        if (items.GetType() == typeof(List<T>))
        {
            span = CollectionsMarshal.AsSpan((List<T>)items);
            return true;
        }

        span = default;
        return false;
    }
}

/// <summary>
/// The items that a path reads, one by one, for a count and for a comparison with a property. Such a clause needs both the item
/// and the row, or a number, so <see cref="ItemsStep{T}"/> cannot serve it.
/// </summary>
/// <param name="collection">Reads the collection from the row, or from an item of the outer collection.</param>
/// <param name="steps">The type of an item.</param>
/// <param name="nested">The collection in each item. Null when there is none.</param>
/// <param name="value">Reads the value from an item of the last collection. Null when the item is the value.</param>
internal sealed class ItemPath(Operand<object> collection, TypeSteps steps, ItemPath? nested = null, Operand? value = null)
{
    /// <summary>The value in an item that <see cref="Read"/> gives.</summary>
    public Operand Value { get; } = nested?.Value ?? value ?? steps.Row;

    /// <summary>The count of a null collection. A null array of a database row has no length, so its count is null. A null navigation has no items.</summary>
    public static int? CountOfNull(Type item) => item.IsValueType || item == typeof(string) ? null : 0;

    /// <summary>Counts the items.</summary>
    public int? Count(object? row)
    {
        if (!collection.TryRead(row, out var items))
        {
            return nested is null ? CountOfNull(steps.Row.Type) : 0;
        }

        if (nested is null)
        {
            return steps.Count(items);
        }

        var count = 0;
        foreach (var item in steps.Items(items))
        {
            count += nested.Count(item) ?? 0;
        }

        return count;
    }

    public IEnumerable<object?> Read(object? row)
    {
        if (!collection.TryRead(row, out var items))
        {
            yield break;
        }

        foreach (var item in steps.Items(items))
        {
            if (nested is null)
            {
                yield return item;
                continue;
            }

            foreach (var inner in nested.Read(item))
            {
                yield return inner;
            }
        }
    }
}

/// <summary>Compares each item of a collection with a value of the row.</summary>
internal sealed class ItemPairsStep(ItemPath items, PairStep test, bool all) : Step
{
    public override bool Test(object? row)
    {
        foreach (var item in items.Read(row))
        {
            if (test.Is(item, row) != all)
            {
                return Go(!all, row);
            }
        }

        return Go(all, row);
    }
}

internal sealed class CountOperand(ItemPath items) : Operand<int>(typeof(int))
{
    public override bool TryRead(object? row, out int value)
    {
        var count = items.Count(row);
        value = count.GetValueOrDefault();
        return count.HasValue;
    }
}

/// <summary>Finds an object in the list of an in operator. The type of the object decides what is equal.</summary>
internal sealed class ObjectListStep<T>(List<T> items, bool isNegative) : Step
{
    public override bool Test(object? row) => Go(items.Contains((T)row!) != isNegative, row);
}
