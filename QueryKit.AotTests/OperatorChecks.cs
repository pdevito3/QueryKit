namespace QueryKit.AotTests;

using System.Linq.Expressions;
using System.Numerics;
using System.Runtime.CompilerServices;
using Trees;

/// <summary>Runs each operator template and each conversion template, and compares the result with the one that C# gives.</summary>
internal static class OperatorChecks
{
    private static readonly HashSet<(ExpressionType Kind, Type Left, Type Right)> Ran = [];
    private static int _failures;

    /// <summary>Returns the number of failures.</summary>
    public static int Run()
    {
        Numbers<int>(7, 2);
        Numbers<uint>(7, 2);
        Numbers<long>(7, 2);
        Numbers<ulong>(7, 2);
        Numbers<float>(7.5f, 2);
        Numbers<double>(7.5, 2);
        Numbers<decimal>(7.5m, 2);
        Numbers<Half>((Half)7.5, (Half)2);
        Numbers<Int128>(7, 2);
        Numbers<UInt128>(7, 2);
        Numbers<BigInteger>(7, 2);
        Comparisons(new DateTime(2020, 1, 2), new DateTime(2020, 1, 1));
        Comparisons(new DateTimeOffset(2020, 1, 2, 0, 0, 0, default), new DateTimeOffset(2020, 1, 1, 0, 0, 0, default));
        Comparisons(new DateOnly(2020, 1, 2), new DateOnly(2020, 1, 1));
        Comparisons(new TimeOnly(5, 0), new TimeOnly(4, 0));
        Comparisons(TimeSpan.FromHours(5), TimeSpan.FromHours(4));
        Comparisons(new Guid(2, 0, 0, new byte[8]), new Guid(1, 0, 0, new byte[8]));
        Dates();
        Text();
        Conversions();

        foreach (var template in OperatorTemplates.All)
        {
            var key = (((BinaryExpression)template.Body).NodeType, template.Parameters[0].Type, template.Parameters[1].Type);
            Check($"{key} has a check", true, Ran.Contains(key));
        }

        Console.WriteLine($"{Ran.Count} operators, {_failures} failures");
        return _failures;
    }

    private static void Numbers<V>(V high, V low) where V : struct, INumber<V>
    {
        Comparisons(high, low);
        Arithmetic(ExpressionType.Add, high, low, high + low);
        Arithmetic(ExpressionType.Subtract, high, low, high - low);
        Arithmetic(ExpressionType.Multiply, high, low, high * low);
        Arithmetic(ExpressionType.Divide, high, low, high / low);
        Arithmetic(ExpressionType.Modulo, high, low, high % low);
    }

    private static void Comparisons<V>(V high, V low) where V : struct, IComparable<V>
    {
        foreach (var (left, right) in new[] { (high, low), (low, high), (high, high) })
        {
            var order = left.CompareTo(right);
            Comparison(ExpressionType.Equal, left, right, order == 0);
            Comparison(ExpressionType.NotEqual, left, right, order != 0);
            Comparison(ExpressionType.GreaterThan, left, right, order > 0);
            Comparison(ExpressionType.GreaterThanOrEqual, left, right, order >= 0);
            Comparison(ExpressionType.LessThan, left, right, order < 0);
            Comparison(ExpressionType.LessThanOrEqual, left, right, order <= 0);
        }
    }

    private static void Comparison<V>(ExpressionType kind, V left, V right, bool expected) where V : struct
    {
        Ran.Add((kind, typeof(V), typeof(V)));
        Check($"{left} {kind} {right}", expected, Result<V, V, bool>(kind, left, right));
        Check($"{left}? {kind} {right}", expected, Result<V?, V?, bool>(kind, left, right));
        Check($"null {kind} {right}", kind == ExpressionType.NotEqual, Result<V?, V?, bool>(kind, null, right));
    }

    private static void Arithmetic<TLeft, TRight, TResult>(ExpressionType kind, TLeft left, TRight right, TResult expected)
        where TLeft : struct where TRight : struct where TResult : struct
    {
        Ran.Add((kind, typeof(TLeft), typeof(TRight)));
        Check($"{left} {kind} {right}", expected, Result<TLeft, TRight, TResult>(kind, left, right));
        if (!RuntimeFeature.IsDynamicCodeSupported && default(TResult) is Half or Int128 or UInt128 or BigInteger)
        {
            CheckIsRefused($"{left}? {kind} {right}", () => Result<TLeft?, TRight?, TResult?>(kind, left, right));
            return;
        }

        Check($"{left}? {kind} {right}", expected, Result<TLeft?, TRight?, TResult?>(kind, left, right));
        Check($"null {kind} {right}", null, Result<TLeft?, TRight?, TResult?>(kind, null, right));
    }

    private static void Dates()
    {
        var day = TimeSpan.FromDays(1);
        var date = new DateTime(2020, 1, 2);
        Arithmetic(ExpressionType.Subtract, date, date - day, day);
        Arithmetic(ExpressionType.Add, date, day, date + day);
        Arithmetic(ExpressionType.Subtract, date, day, date - day);
        var offset = new DateTimeOffset(date, default);
        Arithmetic(ExpressionType.Subtract, offset, offset - day, day);
        Arithmetic(ExpressionType.Add, offset, day, offset + day);
        Arithmetic(ExpressionType.Subtract, offset, day, offset - day);
        Arithmetic(ExpressionType.Subtract, new TimeOnly(5, 0), new TimeOnly(4, 0), TimeSpan.FromHours(1));
        Arithmetic(ExpressionType.Add, day, day, day + day);
        Arithmetic(ExpressionType.Subtract, day, day, TimeSpan.Zero);
        Arithmetic(ExpressionType.Multiply, day, 2.0, day * 2.0);
        Arithmetic(ExpressionType.Divide, day, 2.0, day / 2.0);
        Arithmetic(ExpressionType.Divide, day, day, 1.0);
    }

    private static void Text()
    {
        foreach (var kind in new[] { ExpressionType.Equal, ExpressionType.NotEqual })
        {
            Ran.Add((kind, typeof(string), typeof(string)));
            Check($"text {kind}, the same", kind == ExpressionType.Equal, Result<string, string, bool>(kind, "a", new string('a', 1)));
            Check($"text {kind}, another", kind == ExpressionType.NotEqual, Result<string, string, bool>(kind, "a", "b"));
        }
    }

    private static void Conversions()
    {
        var sources = new HashSet<Type>();
        Convert<byte>(3);
        Convert<sbyte>(3);
        Convert<short>(3);
        Convert<ushort>(3);
        Convert<int>(3);
        Convert<uint>(3);
        Convert<long>(3);
        Convert<ulong>(3);
        Convert<float>(3);
        Convert<double>(3);
        foreach (var template in ConversionTemplates.All)
        {
            Check($"{template.Parameters[0].Type} to decimal has a check", true, sources.Contains(template.Parameters[0].Type));
        }

        void Convert<V>(V value) where V : struct
        {
            sources.Add(typeof(V));
            Check($"{typeof(V)} to decimal", 3m, To<V, decimal>(value));
            Check($"{typeof(V)}? to decimal?", 3m, To<V?, decimal?>(value));
            Check($"null {typeof(V)}? to decimal?", null, To<V?, decimal?>(null));
        }
    }

    private static TResult To<TFrom, TResult>(TFrom value)
    {
        var parameter = Expression.Parameter(typeof(TFrom), "a");
        return Expression.Lambda<Func<TFrom, TResult>>(ConversionTemplates.Convert(parameter, typeof(TResult)), parameter).Compile()(value);
    }

    private static TResult Result<TLeft, TRight, TResult>(ExpressionType kind, TLeft left, TRight right)
    {
        var a = Expression.Parameter(typeof(TLeft), "a");
        var b = Expression.Parameter(typeof(TRight), "b");
        return Expression.Lambda<Func<TLeft, TRight, TResult>>(OperatorTemplates.Binary(kind, a, b), a, b).Compile()(left, right);
    }

    // Without dynamic code, Expression.Add refuses a V? of these types, whatever method it gets. When a new .NET version accepts
    // it, this check fails and can go.
    private static void CheckIsRefused(string name, Action run)
    {
        try
        {
            run();
            Check(name, "NotSupportedException", "a result");
        }
        catch (NotSupportedException)
        {
        }
    }

    private static void Check(string name, object? expected, object? actual)
    {
        if (!Equals(expected, actual))
        {
            _failures++;
            Console.WriteLine($"FAIL {name}: expected {expected ?? "null"}, got {actual ?? "null"}");
        }
    }
}
