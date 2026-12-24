namespace QueryKit.Memory;

using System.Runtime.CompilerServices;
using Generated;
using Operators;

internal interface ITextStepMaker
{
    Step Make<TTest>(TTest test) where TTest : struct, ITest<string?>;
}

internal readonly struct TextStepMaker<TGet> : ITextStepMaker where TGet : struct, IObjectGet
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<string?> => new TextStep<TGet, TTest>(test);
}

internal sealed class TextStep<TGet, TTest>(TTest test) : Step where TGet : struct, IObjectGet where TTest : struct, ITest<string?>
{
    public override bool Test(object? row) => Go(test.Is(Unsafe.As<string?>(TGet.Get(row!))), row);
}

internal readonly struct InnerTextStepMaker<TOwner, TGet> : ITextStepMaker where TGet : struct, IInnerGet<TOwner, object?>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<string?> => new InnerTextStep<TOwner, TGet, TTest>(test);
}

internal sealed class InnerTextStep<TOwner, TGet, TTest>(TTest test) : InnerStep<TOwner>
    where TGet : struct, IInnerGet<TOwner, object?> where TTest : struct, ITest<string?>
{
    public override bool Is(in TOwner owner) => test.Is(Unsafe.As<string?>(TGet.Get(in owner)));
}

internal static class TextTests
{
    public static Step? Step<TMaker>(TMaker maker, ComparisonOperator op, string? value) where TMaker : struct, ITextStepMaker
        => op.Value switch
        {
            OperatorValue.Equal => maker.Make(new Equal(value)),
            OperatorValue.NotEqual => maker.Make(new NotEqual(value)),
            _ => null
        };

    private readonly struct Equal(string? other) : ITest<string?> { public bool Is(string? value) => value == other; }
    private readonly struct NotEqual(string? other) : ITest<string?> { public bool Is(string? value) => value != other; }
}
