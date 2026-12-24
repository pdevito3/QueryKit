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

/// <summary>An operator that compares two values of one type, for example "greater than".</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IComparison<V> where V : struct
{
    static abstract bool Is(V left, V right);
}

/// <summary>Puts a comparison into the step that reads the values.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IComparisonMaker<V> where V : struct
{
    Step Make<TComparison>() where TComparison : struct, IComparison<V>;
}
