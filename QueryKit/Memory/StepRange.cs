namespace QueryKit.Memory;

using System.Runtime.CompilerServices;
using Generated;

/// <summary>
/// The linked steps of one part of a filter. The steps whose result is the result of the part have no link yet, and <see cref="Join"/>
/// or <see cref="Close"/> sets it. Until then, that link points to the next step that waits for the same one, so a join needs no list.
/// </summary>
internal readonly struct StepRange
{
    /// <summary>A step calls the next one, so a long chain of links could overflow the stack.</summary>
    private const int MaximumSteps = 32;

    private readonly Step _first;
    private readonly int _count;
    private readonly Waiting _yes;
    private readonly Waiting _no;

    public StepRange(Step step) : this(step, 1, new Waiting(step, step), new Waiting(step, step))
    {
    }

    private StepRange(Step first, int count, Waiting yes, Waiting no)
    {
        _first = first;
        _count = count;
        _yes = yes;
        _no = no;
    }

    public static StepRange Join(bool and, in StepRange left, in StepRange right)
    {
        if (left._first is LoopStep loop && left._count == 1 && loop.IsAnd == and)
        {
            loop.Add(right);
            return left;
        }

        return TryLink(and, left, right, out var linked) ? linked : new StepRange(new LoopStep(and, left, right));
    }

    /// <summary>Links the steps with no loop. Returns false when that makes a chain that is too long.</summary>
    public static bool TryLink(bool and, in StepRange left, in StepRange right, out StepRange linked)
    {
        var count = left._count + right._count;
        if (count > MaximumSteps)
        {
            linked = default;
            return false;
        }

        left.EndLoop();
        right.EndLoop();
        if (and)
        {
            left._yes.LinkYes(right._first);
            left._no.Last.No = right._no.First;
            linked = new StepRange(left._first, count, right._yes, new Waiting(left._no.First, right._no.Last));
        }
        else
        {
            left._no.LinkNo(right._first);
            left._yes.Last.Yes = right._yes.First;
            linked = new StepRange(left._first, count, new Waiting(left._yes.First, right._yes.Last), right._no);
        }

        return true;
    }

    /// <summary>Makes the result of the part the result of the filter, and returns the first step.</summary>
    public Step Close()
    {
        EndLoop();
        _yes.LinkYes(null);
        _no.LinkNo(null);
        return _first;
    }

    private void EndLoop()
    {
        if (_count == 1)
        {
            (_first as LoopStep)?.End();
        }
    }

    /// <summary>The first and the last of the steps that wait for one link.</summary>
    private readonly record struct Waiting(Step First, Step Last)
    {
        public void LinkYes(Step? target)
        {
            for (Step? step = First, next; step is not null; step = next)
            {
                next = step.Yes;
                step.Yes = target;
            }
        }

        public void LinkNo(Step? target)
        {
            for (Step? step = First, next; step is not null; step = next)
            {
                next = step.No;
                step.No = target;
            }
        }
    }
}

/// <summary>Runs the parts of a filter that is too long for links alone. The parts have one operator between them.</summary>
internal sealed class LoopStep : Step
{
    private readonly List<Step> _parts = [];

    // The last part, which can take more steps
    private StepRange? _open;

    public LoopStep(bool isAnd, in StepRange left, in StepRange right)
    {
        IsAnd = isAnd;
        _open = left;
        Add(right);
    }

    public bool IsAnd { get; }

    public void Add(in StepRange part)
    {
        if (_open is { } open && StepRange.TryLink(IsAnd, open, part, out var longer))
        {
            _open = longer;
            return;
        }

        End();
        _open = part;
    }

    public void End()
    {
        if (_open is { } open)
        {
            _parts.Add(open.Close());
            _open = null;
        }
    }

    public override bool Test(object? row) => Go(Matches(row), row);

    private bool Matches(object? row)
    {
        // The thread that reads the rows can have a smaller stack than the thread that built the filter
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var part in _parts)
        {
            if (part.Test(row) != IsAnd)
            {
                return !IsAnd;
            }
        }

        return IsAnd;
    }
}
