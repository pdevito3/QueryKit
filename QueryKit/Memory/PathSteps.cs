namespace QueryKit.Memory;

using Generated;

// Each step reads one name of a path and gives the value to the rest of the path. For a null, a path that goes on has the result
// ofNull. Without an ofNull, the member is the end of the path, and the next step tests the null.

internal sealed class PathStep<TGet>(Step next, bool? ofNull) : Step where TGet : struct, IObjectGet
{
    public override bool Test(object? row)
    {
        var value = TGet.Get(row!);
        return Go(value is null && ofNull is { } result ? result : next.Test(value), row);
    }
}

internal sealed class ValuePathStep<V, TGet>(InnerStep<V> next) : Step where V : struct where TGet : struct, IValueGet<V>
{
    public override bool Test(object? row) => Go(next.Is(TGet.Get(row!)), row);
}

internal sealed class NullablePathStep<V, TGet>(InnerStep<V?> next, bool? ofNull) : Step where V : struct where TGet : struct, INullableGet<V>
{
    public override bool Test(object? row)
    {
        var value = TGet.Get(row!);
        return Go(value is null && ofNull is { } result ? result : next.Is(value), row);
    }
}

internal sealed class InnerPathStep<TOwner, V, TGet>(InnerStep<V> next, bool? ofNull) : InnerStep<TOwner> where TGet : struct, IInnerGet<TOwner, V>
{
    public override bool Is(in TOwner owner)
    {
        var value = TGet.Get(in owner);
        return value is null && ofNull is { } result ? result : next.Is(value);
    }
}

internal sealed class InnerObjectStep<TOwner, TGet>(Step next, bool? ofNull) : InnerStep<TOwner> where TGet : struct, IInnerGet<TOwner, object?>
{
    public override bool Is(in TOwner owner)
    {
        var value = TGet.Get(in owner);
        return value is null && ofNull is { } result ? result : next.Test(value);
    }
}

/// <summary>Gives a collection that is a struct to the step of a collection.</summary>
internal sealed class BoxedStep<V>(Step next) : InnerStep<V> where V : struct
{
    public override bool Is(in V value) => next.Test(value);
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
