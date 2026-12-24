namespace QueryKit.Generated;

using System.ComponentModel;
using System.Runtime.CompilerServices;

/// <summary>
/// One clause of an in-memory filter. The links between the steps are the "and" and the "or", so a join costs no call.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class Step
{
    private protected Step()
    {
    }

    /// <summary>The step after a true or a false result. Null means that the result of the filter is known.</summary>
    internal Step? Yes, No;

    public abstract bool Test(object? row);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private protected bool Go(bool result, object? row)
    {
        if (result)
        {
            var yes = Yes;
            return yes is null || yes.Test(row);
        }

        var no = No;
        return no is not null && no.Test(row);
    }
}

/// <summary>A comparison of one value, for example "greater than 5".</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface ITest<V>
{
    bool Is(V value);
}

/// <summary>Puts a comparison into the step that reads the value.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IStepMaker<V> where V : struct
{
    Step Make<TTest>(TTest test) where TTest : struct, ITest<V>;
}
