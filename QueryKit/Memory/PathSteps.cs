namespace QueryKit.Memory;

using Generated;

// Each step reads one name of a path and gives the value to the rest of the path.

internal sealed class PathStep<TGet>(Step next) : Step where TGet : struct, IObjectGet
{
    public override bool Test(object? row) => Go(next.Test(TGet.Get(row!)), row);
}

internal sealed class ValuePathStep<V, TGet>(InnerStep<V> next) : Step where V : struct where TGet : struct, IValueGet<V>
{
    public override bool Test(object? row) => Go(next.Is(TGet.Get(row!)), row);
}

internal sealed class NullablePathStep<V, TGet>(InnerStep<V?> next) : Step where V : struct where TGet : struct, INullableGet<V>
{
    public override bool Test(object? row) => Go(next.Is(TGet.Get(row!)), row);
}

internal sealed class InnerPathStep<TOwner, V, TGet>(InnerStep<V> next) : InnerStep<TOwner> where TGet : struct, IInnerGet<TOwner, V>
{
    public override bool Is(in TOwner owner) => next.Is(TGet.Get(in owner));
}

internal sealed class InnerObjectStep<TOwner, TGet>(Step next) : InnerStep<TOwner> where TGet : struct, IInnerGet<TOwner, object?>
{
    public override bool Is(in TOwner owner) => next.Test(TGet.Get(in owner));
}

/// <summary>The row is the value.</summary>
internal readonly struct Itself : IObjectGet
{
    public static object? Get(object row) => row;
}

/// <summary>The struct is the value.</summary>
internal readonly struct Same<V> : IInnerGet<V, V>
{
    public static V Get(in V owner) => owner;
}

internal sealed class ObjectItemsStep<TGet>(Step item, bool all) : Step where TGet : struct, IObjectGet
{
    public override bool Test(object? row)
    {
        foreach (var value in (IEnumerable<object?>)(TGet.Get(row!) ?? throw new ArgumentNullException("source")))
        {
            if (item.Test(value) != all)
            {
                return Go(!all, row);
            }
        }

        return Go(all, row);
    }
}

// TItem is always a value type. It has no constraint, because the member that makes the step cannot prove it.
internal sealed class ValueItemsStep<TItem, TGet>(InnerStep<TItem> item, bool all) : Step where TGet : struct, IObjectGet
{
    public override bool Test(object? row)
    {
        foreach (var value in (IEnumerable<TItem>)(TGet.Get(row!) ?? throw new ArgumentNullException("source")))
        {
            if (item.Is(in value) != all)
            {
                return Go(!all, row);
            }
        }

        return Go(all, row);
    }
}
