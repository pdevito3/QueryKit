namespace QueryKit.Memory;

using Binding;
using Generated;
using Operators;

/// <summary>A test of one value, for example "greater than 5".</summary>
internal interface ITest<V>
{
    bool Is(V value);
}

/// <summary>Puts a test into the step that reads the value.</summary>
internal interface IStepMaker<V>
{
    Step Make<TTest>(TTest test) where TTest : struct, ITest<V>;
}

internal readonly struct ValueStepMaker<V, TGet> : IStepMaker<V> where V : struct where TGet : struct, IValueGet<V>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V> => new ValueStep<V, TGet, TTest>(test);
}

internal sealed class ValueStep<V, TGet, TTest>(TTest test) : Step
    where V : struct where TGet : struct, IValueGet<V> where TTest : struct, ITest<V>
{
    public override bool Test(object? row) => Go(test.Is(TGet.Get(row!)), row);
}

internal readonly struct NullableStepMaker<V, TGet>(NullTest ofNull) : IStepMaker<V> where V : struct where TGet : struct, INullableGet<V>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V> => new NullableStep<V, TGet, TTest>(test, ofNull);
}

internal sealed class NullableStep<V, TGet, TTest>(TTest test, NullTest ofNull) : Step
    where V : struct where TGet : struct, INullableGet<V> where TTest : struct, ITest<V>
{
    public override bool Test(object? row) => Go(TGet.Get(row!) is { } value ? test.Is(value) : ofNull.Is(), row);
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

internal readonly struct InnerNullableStepMaker<TOwner, V, TGet>(NullTest ofNull) : IStepMaker<V>
    where V : struct where TGet : struct, IInnerGet<TOwner, V?>
{
    public Step Make<TTest>(TTest test) where TTest : struct, ITest<V> => new InnerNullableStep<TOwner, V, TGet, TTest>(test, ofNull);
}

internal sealed class InnerNullableStep<TOwner, V, TGet, TTest>(TTest test, NullTest ofNull) : InnerStep<TOwner>
    where V : struct where TGet : struct, IInnerGet<TOwner, V?> where TTest : struct, ITest<V>
{
    public override bool Is(in TOwner owner) => TGet.Get(in owner) is { } value ? test.Is(value) : ofNull.Is();
}

/// <summary>Picks the test of a clause on a value.</summary>
internal static class ValueTests
{
    /// <summary>Returns null when the type does not have the operator.</summary>
    public static Step? Step<V, TKind, TMaker>(TMaker maker, in BoundClause clause)
        where V : struct where TKind : struct, IValueKind<V> where TMaker : struct, IStepMaker<V>
    {
        if (typeof(V) == typeof(Guid) && clause.AsText)
        {
            return clause.Operator.TakesList
                ? maker.Make(new GuidTextTest<V, TextListTest>(new TextListTest(clause)))
                : maker.Make(new GuidTextTest<V, TextTest>(new TextTest(clause)));
        }

        return clause switch
        {
            { Operator.TakesList: true } => maker.Make(ListTest<V>.Create(clause)),
            { Value: V value } => TKind.Step(new ConstantMaker<V, TMaker>(maker, value), clause.Operator),
            _ when clause.Operator.IsEquality => maker.Make(new ConstantTest<V>(clause.Operator.IsNegative)),

            // Nothing is greater or less than null
            _ => TKind.Step(new NothingMaker<V, TMaker>(maker), clause.Operator)
        };
    }

    private readonly struct ConstantMaker<V, TMaker>(TMaker maker, V value) : IComparisonMaker<V> where V : struct where TMaker : struct, IStepMaker<V>
    {
        public Step Make<TComparison>() where TComparison : struct, IComparison<V> => maker.Make(new ComparisonTest<V, TComparison>(value));
    }

    private readonly struct NothingMaker<V, TMaker>(TMaker maker) : IComparisonMaker<V> where V : struct where TMaker : struct, IStepMaker<V>
    {
        public Step Make<TComparison>() where TComparison : struct, IComparison<V> => maker.Make(new ConstantTest<V>(false));
    }
}

internal readonly struct ComparisonTest<V, TComparison>(V right) : ITest<V> where V : struct where TComparison : struct, IComparison<V>
{
    public bool Is(V value) => TComparison.Is(value, right);
}

internal readonly struct ConstantTest<V>(bool result) : ITest<V>
{
    public bool Is(V value) => result;
}

/// <summary>Finds a value in the list of an in operator.</summary>
internal readonly struct ListTest<V>(List<V> items, HashSet<V>? set, bool isNegative) : ITest<V> where V : struct
{
    // A short list is faster than a set, and a set needs memory
    private const int MinimumForSet = 16;

    public static ListTest<V> Create(in BoundClause clause)
    {
        var items = clause.Value as List<V> ?? ((List<V?>)clause.Value!).ConvertAll(item => item!.Value);

        // A user's type can have an Equals that does not agree with its GetHashCode
        var set = items.Count < MinimumForSet || QueryKitMetadata.Of<V>().HasTextConstructor ? null : new HashSet<V>(items);
        return new ListTest<V>(items, set, clause.Operator.IsNegative);
    }

    public bool Is(V value) => (set is null ? items.Contains(value) : set.Contains(value)) != isNegative;
}

/// <summary>What a clause gives for a null.</summary>
internal enum NullResult : byte
{
    False,
    True,

    /// <summary>The clause calls a method on the item of a collection, and v1 did not look for a null first.</summary>
    Throws
}

/// <param name="clause">The clause.</param>
/// <param name="isText">True when the clause compares texts.</param>
internal readonly struct NullTest(in BoundClause clause, bool isText)
{
    private readonly NullResult _result
        = clause.Value is null ? clause.Operator.Value == OperatorValue.Equal ? NullResult.True : NullResult.False
            : isText && clause.IsOnItem && clause.Operator.NeedsText(isText) ? NullResult.Throws
            : clause.Operator.IsNegative ? NullResult.True
            : NullResult.False;

    public bool Is() => _result == NullResult.Throws ? throw new NullReferenceException() : _result == NullResult.True;
}

internal sealed class NullStep(bool isNegative) : Step
{
    public override bool Test(object? row) => Go(row is null != isNegative, row);
}
