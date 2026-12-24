namespace QueryKit.Trees;

using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

/// <summary>Writes a value of the type T into a tree.</summary>
internal static class ValueTrees<T>
{
    private static MemberExpression? _parameter;

    /// <summary>A value that EF Core sends as a SQL parameter.</summary>
    public static Expression Parameter(T value)
        => (_parameter ??= Template(holder => holder.Value)).Update(Expression.Constant(new FilterValue<T>(value)));

    /// <summary>A value that EF Core writes into the SQL.</summary>
    public static Expression Literal(object? value) => DateTrees.Literal(value) ?? Expression.Constant(value, typeof(T));

    private static MemberExpression Template(Expression<Func<FilterValue<T>, T>> template) => (MemberExpression)template.Body;
}

/// <summary>Writes a value of the type V? into a tree.</summary>
internal static class NullableTrees<V> where V : struct
{
    private static NewExpression? _wrap;

    /// <summary>A date, a time, and an enum are the argument of a <c>Nullable</c> constructor. Every other value is a constant.</summary>
    public static Expression Literal(object? value)
        => (DateTrees.Literal(value) ?? (value is V && typeof(V).IsEnum ? Expression.Constant(value, typeof(V)) : null)) is { } literal
            ? (_wrap ??= Template(inner => new V?(inner))).Update([literal])
            : Expression.Constant(value, typeof(V?));

    private static NewExpression Template(Expression<Func<V, V?>> template) => (NewExpression)template.Body;
}

/// <summary>Writes a list into a tree as the array that an operator compares with an array property.</summary>
internal static class ArrayTrees<T>
{
    private static NewArrayExpression? _array;

    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The first statement makes a T[], so a native app has the array type")]
    public static Expression Create(List<T> items)
    {
        T[] values = [.. items];
        return (_array ??= Template(() => new[] { default(T)! })).Update(values.Select(value => Expression.Constant(value, typeof(T))));
    }

    private static NewArrayExpression Template(Expression<Func<T[]>> template) => (NewArrayExpression)template.Body;
}

/// <summary>Writes a date or a time as a constructor call, the same as C# code would.</summary>
internal static class DateTrees
{
    private static readonly NewExpression DateTimeCall = Template((long ticks, DateTimeKind kind) => new DateTime(ticks, kind));
    private static readonly NewExpression DateTimeOffsetCall = Template((long ticks, TimeSpan offset) => new DateTimeOffset(ticks, offset));
    private static readonly NewExpression DateOnlyCall = (NewExpression)((Expression<Func<int, DateOnly>>)(part => new DateOnly(part, part, part))).Body;
    private static readonly NewExpression TimeOnlyCall = (NewExpression)((Expression<Func<int, TimeOnly>>)(part => new TimeOnly(part, part, part, part, part))).Body;

    /// <summary>Returns null when the value is not a date or a time.</summary>
    public static Expression? Literal(object? value) => value switch
    {
        DateTime dateTime => DateTimeCall.Update([Expression.Constant(dateTime.Ticks), Expression.Constant(dateTime.Kind)]),
        DateTimeOffset dateTimeOffset => DateTimeOffsetCall.Update([Expression.Constant(dateTimeOffset.Ticks), Expression.Constant(dateTimeOffset.Offset)]),
        DateOnly date => DateOnlyCall.Update([Expression.Constant(date.Year), Expression.Constant(date.Month), Expression.Constant(date.Day)]),
        TimeOnly time => TimeOnlyCall.Update(
        [
            Expression.Constant(time.Hour),
            Expression.Constant(time.Minute),
            Expression.Constant(time.Second),
            Expression.Constant(time.Millisecond),
            Expression.Constant(time.Microsecond)
        ]),
        _ => null
    };

    private static NewExpression Template<T1, T2, T>(Expression<Func<T1, T2, T>> template) => (NewExpression)template.Body;
}
