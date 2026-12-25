namespace QueryKit.Memory;

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Binding;
using Exceptions;
using Generated;

/// <summary>
/// Stops a long path or a long sum before it overflows the stack, because no app can catch an overflow. Each operand calls the one
/// inside it, and each step of a path calls the next one. A filter with at most <see cref="Interval"/> such levels has no guard.
/// </summary>
internal static class StackGuard
{
    /// <summary>The number of levels between two checks.</summary>
    public const int Interval = 32;

    // More than one level needs, also in code that the JIT did not optimize yet
    private const int BytesPerLevel = 512;

    /// <summary>Uses as much stack as the levels need, so that the filter fails while QueryKit builds it and not at the first row.</summary>
    /// <param name="levels">The levels inside each other.</param>
    /// <exception cref="ParsingException">This thread does not have enough stack.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Reserve(int levels)
    {
        if (levels <= Interval)
        {
            return;
        }

        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw new ParsingException(new InvalidOperationException("A path, an arithmetic expression, or a sort is too long for the stack."));
        }

        Span<byte> stack = stackalloc byte[Interval * BytesPerLevel];
        Reserve(levels - Interval);
        stack[0] = 1;
    }

    /// <summary>LINQ calls from each key of a sort to the next one, and such a call needs less stack than a level of QueryKit.</summary>
    /// <exception cref="ParsingException">This thread does not have enough stack.</exception>
    public static void ReserveForKeys(int keys) => Reserve(keys / 4);
}

/// <summary>
/// Checks the stack and reads the operand. The thread that reads the rows can have a smaller stack than the thread that built the filter.
/// </summary>
internal sealed class GuardedOperand<V>(Operand<V> inner) : Operand<V>(inner.Type)
{
    public override NumberKind Number => inner.Number;

    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return inner.TryRead(row, out value);
    }
}

/// <summary>Checks the stack and runs the rest of a path.</summary>
internal sealed class GuardedStep(Step next) : Step
{
    public override bool Test(object? row)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return Go(next.Test(row), row);
    }
}
