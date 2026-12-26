// These types have the names that QueryKit/Syntax uses, and its own namespace wins over System. So the unchanged source
// compiles against them. When the source starts to use another member of a span or a pool, add that member here.
namespace QueryKit.Syntax;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

/// <summary>Counts the reads of one parse. Each thread checks its own texts.</summary>
internal static class Work
{
    [ThreadStatic] private static long _reads;
    [ThreadStatic] private static long _limit;

    public static long Reads => _reads;

    public static void Start(long limit) => (_reads, _limit) = (0, limit);

    public static void Read(int characters)
    {
        _reads += characters;
        if (_reads > _limit)
        {
            throw new DoesNotEndException();
        }
    }
}

internal sealed class DoesNotEndException : Exception;

/// <summary>A span that counts each element that the reader looks at.</summary>
[CollectionBuilder(typeof(CountedSpan), nameof(CountedSpan.Create))]
internal readonly ref struct ReadOnlySpan<T>(System.ReadOnlySpan<T> span) where T : IEquatable<T>
{
    public readonly System.ReadOnlySpan<T> Uncounted = span;

    public int Length => Uncounted.Length;

    public bool IsEmpty => Uncounted.IsEmpty;

    public T this[int index]
    {
        get
        {
            Work.Read(1);
            return Uncounted[index];
        }
    }

    public ReadOnlySpan<T> Slice(int start, int length) => new(Uncounted.Slice(start, length));

    public System.ReadOnlySpan<T>.Enumerator GetEnumerator() => Uncounted.GetEnumerator();

    public override string ToString() => Uncounted.ToString();

    public static implicit operator ReadOnlySpan<T>(System.ReadOnlySpan<T> span) => new(span);

    public static implicit operator ReadOnlySpan<T>(T[] array) => new(array);

    // Only a span of char is made from a string
    public static implicit operator ReadOnlySpan<T>(string? text)
        => new(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<char, T>(ref MemoryMarshal.GetReference(text.AsSpan())), text?.Length ?? 0));
}

internal static class CountedSpan
{
    public static ReadOnlySpan<T> Create<T>(System.ReadOnlySpan<T> items) where T : IEquatable<T> => new(items.ToArray());

    public static bool StartsWith(this ReadOnlySpan<char> text, char c) => text.Length > 0 && text[0] == c;

    public static bool SequenceEqual(this ReadOnlySpan<char> text, ReadOnlySpan<char> other)
    {
        Work.Read(Math.Min(text.Length, other.Length));
        return text.Uncounted.SequenceEqual(other.Uncounted);
    }

    public static int CommonPrefixLength(this ReadOnlySpan<char> text, ReadOnlySpan<char> other)
    {
        var length = text.Uncounted.CommonPrefixLength(other.Uncounted);
        Work.Read(length + 1);
        return length;
    }

    public static int IndexOf(this ReadOnlySpan<char> text, char c) => Found(text.Uncounted.IndexOf(c), text.Length);

    public static int IndexOf(this ReadOnlySpan<char> text, ReadOnlySpan<char> other)
        => Found(text.Uncounted.IndexOf(other.Uncounted), text.Length);

    public static int IndexOfAnyExcept(this ReadOnlySpan<char> text, char c) => Found(text.Uncounted.IndexOfAnyExcept(c), text.Length);

    public static int LastIndexOf(this ReadOnlySpan<char> text, char c)
    {
        var index = text.Uncounted.LastIndexOf(c);
        Work.Read(text.Length - Math.Max(index, 0));
        return index;
    }

    public static int Count(this ReadOnlySpan<char> text, char c)
    {
        Work.Read(text.Length);
        return text.Uncounted.Count(c);
    }

    public static ReadOnlySpan<char> Trim(this ReadOnlySpan<char> text, char c)
    {
        var trimmed = text.Uncounted.Trim(c);
        Work.Read(text.Length - trimmed.Length + 1);
        return trimmed;
    }

    public static bool IsWhiteSpace(this ReadOnlySpan<char> text)
    {
        Work.Read(text.Length);
        return text.Uncounted.IsWhiteSpace();
    }

    public static bool Equals(this ReadOnlySpan<char> text, ReadOnlySpan<char> other, StringComparison comparison)
    {
        Work.Read(Math.Min(text.Length, other.Length));
        return text.Uncounted.Equals(other.Uncounted, comparison);
    }

    private static int Found(int index, int length)
    {
        Work.Read(index < 0 ? length : index + 1);
        return index;
    }
}
