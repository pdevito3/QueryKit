namespace QueryKit.Memory;

using Generated;
using Operators;

internal readonly struct ValueStepMaker<V, TGet> : IStepMaker<V> where V : struct where TGet : struct, IValueGet<V>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V> => new ValueStep<V, TGet, TTest>(test);
}

internal sealed class ValueStep<V, TGet, TTest>(TTest test) : Step
    where V : struct where TGet : struct, IValueGet<V> where TTest : struct, ITest<V>
{
    public override bool Test(object? row) => Go(test.Is(TGet.Get(row!)), row);
}

internal readonly struct NullableStepMaker<V, TGet>(bool ifNull) : IStepMaker<V> where V : struct where TGet : struct, INullableGet<V>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V> => new NullableStep<V, TGet, TTest>(test, ifNull, false);
}

// A test runs only on a value. When ifValue is true, each value passes without a test, as for "!= null".
internal sealed class NullableStep<V, TGet, TTest>(TTest test, bool ifNull, bool ifValue) : Step
    where V : struct where TGet : struct, INullableGet<V> where TTest : struct, ITest<V>
{
    public override bool Test(object? row) => Go(TGet.Get(row!) is { } value ? ifValue || test.Is(value) : ifNull, row);
}

/// <summary>A clause on a member of a struct. A path to the struct calls <see cref="Is"/>, so the struct is not boxed.</summary>
internal abstract class InnerStep<TOwner> : Step
{
    public abstract bool Is(in TOwner owner);

    public sealed override bool Test(object? row) => Go(Is((TOwner)row!), row);
}

internal readonly struct InnerStepMaker<TOwner, V, TGet> : IStepMaker<V> where V : struct where TGet : struct, IInnerGet<TOwner, V>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V> => new ValueInnerStep<TOwner, V, TGet, TTest>(test);
}

internal sealed class ValueInnerStep<TOwner, V, TGet, TTest>(TTest test) : InnerStep<TOwner>
    where V : struct where TGet : struct, IInnerGet<TOwner, V> where TTest : struct, ITest<V>
{
    public override bool Is(in TOwner owner) => test.Is(TGet.Get(in owner));
}

internal readonly struct InnerNullableStepMaker<TOwner, V, TGet>(bool ifNull) : IStepMaker<V>
    where V : struct where TGet : struct, IInnerGet<TOwner, V?>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V>
        => new InnerNullableStep<TOwner, V, TGet, TTest>(test, ifNull, false);
}

internal sealed class InnerNullableStep<TOwner, V, TGet, TTest>(TTest test, bool ifNull, bool ifValue) : InnerStep<TOwner>
    where V : struct where TGet : struct, IInnerGet<TOwner, V?> where TTest : struct, ITest<V>
{
    public override bool Is(in TOwner owner) => TGet.Get(in owner) is { } value ? ifValue || test.Is(value) : ifNull;
}

// A comparison with null needs no test of the value.
internal readonly struct Never<V> : ITest<V>
{
    public bool Is(V value) => false;
}

// What a comparison gives when one side is null, as in C#: only "==" and "!=" can be true.
internal static class NullTests
{
    public static bool OfNull(ComparisonOperator op) => op.Value == OperatorValue.Equal;

    public static bool OfValue(ComparisonOperator op) => op.Value == OperatorValue.NotEqual;

    public static Step? Step<TGet>(ComparisonOperator op) where TGet : struct, IObjectGet
        => OfNull(op) || OfValue(op) ? new NullStep<TGet>(OfNull(op)) : null;
}

internal sealed class NullStep<TGet>(bool ifNull) : Step where TGet : struct, IObjectGet
{
    public override bool Test(object? row) => Go(TGet.Get(row!) is null == ifNull, row);
}
