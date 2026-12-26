namespace QueryKit.Memory;

using System.Runtime.CompilerServices;
using Generated;

internal readonly struct TextStepMaker<TGet> : IStepMaker<string?> where TGet : struct, IObjectGet
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<string?> => new TextStep<TGet, TTest>(test);
}

internal sealed class TextStep<TGet, TTest>(TTest test) : Step where TGet : struct, IObjectGet where TTest : struct, ITest<string?>
{
    public override bool Test(object? row) => Go(test.Is(Unsafe.As<string?>(TGet.Get(row!))), row);
}

internal readonly struct InnerTextStepMaker<TOwner, TGet> : IStepMaker<string?> where TGet : struct, IInnerGet<TOwner, object?>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<string?> => new InnerTextStep<TOwner, TGet, TTest>(test);
}

internal sealed class InnerTextStep<TOwner, TGet, TTest>(TTest test) : InnerStep<TOwner>
    where TGet : struct, IInnerGet<TOwner, object?> where TTest : struct, ITest<string?>
{
    public override bool Is(in TOwner owner) => test.Is(Unsafe.As<string?>(TGet.Get(in owner)));
}
