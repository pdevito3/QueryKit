namespace QueryKit.Generated;

using System.Collections.Concurrent;
using System.Numerics;
using Binding;
using Memory;

internal sealed class TextShape() : TypeShape<string>(BuiltInMembers.OfString())
{
    internal override Step? Test(in BoundClause clause) => TextTests.Step(new TextStepMaker<Itself>(), clause.Operator, (string?)clause.Value);
}

/// <summary>The types that every app can use without generated code.</summary>
internal static class BuiltInShapes
{
    private static readonly ConcurrentDictionary<Type, TypeShape> Built = new();
    private static readonly Dictionary<Type, Func<TypeShape>> Makers = new();

    static BuiltInShapes()
    {
        Makers.Add(typeof(object), static () => new TypeShape<object>([]));
        Makers.Add(typeof(string), static () => new TextShape());
        Add<bool, EqualOnly<bool>>();
        Add<DayOfWeek, EqualOnly<DayOfWeek>>(read: Enum.TryParse);
        Add<DateTimeKind, EqualOnly<DateTimeKind>>(read: Enum.TryParse);
        Add<char, Numbers<char>>();
        Add<sbyte, Numbers<sbyte>>();
        Add<byte, Numbers<byte>>();
        Add<short, Numbers<short>>();
        Add<ushort, Numbers<ushort>>();
        Add<int, Numbers<int>>();
        Add<uint, Numbers<uint>>();
        Add<long, Numbers<long>>();
        Add<ulong, Numbers<ulong>>();
        Add<Int128, Numbers<Int128>>();
        Add<UInt128, Numbers<UInt128>>();
        Add<Half, Numbers<Half>>();
        Add<float, Numbers<float>>();
        Add<double, Numbers<double>>();
        Add<decimal, Numbers<decimal>>(BuiltInMembers.OfDecimal);
        Add<BigInteger, Numbers<BigInteger>>(BuiltInMembers.OfBigInteger);
        Add<DateTime, Ordered<DateTime>>(BuiltInMembers.OfDateTime);
        Add<DateTimeOffset, Ordered<DateTimeOffset>>(BuiltInMembers.OfDateTimeOffset);
        Add<DateOnly, Ordered<DateOnly>>(BuiltInMembers.OfDateOnly);
        Add<TimeOnly, Ordered<TimeOnly>>(BuiltInMembers.OfTimeOnly);
        Add<TimeSpan, Ordered<TimeSpan>>(BuiltInMembers.OfTimeSpan);
        Add<Guid, Ordered<Guid>>(BuiltInMembers.OfGuid);
    }

    /// <summary>The types that <see cref="Find"/> knows.</summary>
    internal static IEnumerable<Type> Types => Makers.Keys;

    public static TypeShape? Find(Type type)
        => Built.TryGetValue(type, out var shape) ? shape
            : Makers.TryGetValue(type, out var make) ? Built.GetOrAdd(type, static (_, make) => make(), make)
            : null;

    private static void Add<V, TKind>(Func<MemberShape[]>? members = null, ValueReader<V>? read = null)
        where V : struct where TKind : struct, IValueKind<V>
    {
        Makers.Add(typeof(V), () => new ValueShape<V, TKind>(members?.Invoke() ?? [], read: read));
        Makers.Add(typeof(V?), static () => new NullableShape<V, TKind>());
    }
}
