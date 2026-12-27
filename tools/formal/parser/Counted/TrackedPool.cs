namespace QueryKit.Syntax;

/// <summary>Knows each array of this thread that is rented and not returned.</summary>
internal static class ArrayPool<T>
{
    public static TrackedPool<T> Shared { get; } = new();
}

internal sealed class TrackedPool<T>
{
    [ThreadStatic] private static List<T[]>? _rented;
    [ThreadStatic] private static string? _problem;

    public T[] Rent(int minimumLength)
    {
        var array = new T[minimumLength];
        (_rented ??= []).Add(array);
        return array;
    }

    public void Return(T[] array)
    {
        if (_rented?.Remove(array) != true)
        {
            _problem ??= "an array is returned that is not rented";
        }

        // Another parse can own the array now, so a later read of it must show
        Array.Clear(array);
    }

    /// <summary>The problem since the last call, or null.</summary>
    public string? TakeProblem()
    {
        var problem = _problem ?? (_rented?.Count > 0 ? $"arrays that are not returned: {_rented.Count}" : null);
        _problem = null;
        _rented?.Clear();
        return problem;
    }
}
