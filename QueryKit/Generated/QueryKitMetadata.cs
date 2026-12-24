namespace QueryKit.Generated;

using System.Collections.Concurrent;
using System.ComponentModel;
using System.Linq.Expressions;
using Exceptions;

/// <summary>Holds the shape of each type. Generated code calls it, and an app does not have to.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class QueryKitMetadata
{
    private static readonly ConcurrentDictionary<Type, Func<TypeShape?>> ByType = new();
    private static readonly ConcurrentDictionary<Type, SoundsLikeFunction> SoundsLikeByContext = new();
    private static Action[] _sources = [];
    private static int _loadedSources;

    /// <summary>Adds a shape of <typeparamref name="T"/> to the earlier ones. The shape is built when a filter needs it.</summary>
    public static void Register<T>(Func<TypeShape<T>> create)
    {
        while (true)
        {
            var current = Volatile.Read(ref Slot<T>.Entry);
            var next = new Entry<T>(current is null ? [create] : [.. current.Factories, create]);
            if (Interlocked.CompareExchange(ref Slot<T>.Entry, next, current) == current)
            {
                ByType.TryAdd(typeof(T), Registered<T>);
                return;
            }
        }
    }

    /// <summary>Adds the <c>SoundsLike</c> method of <paramref name="context"/>, which the phonetic operators call.</summary>
    public static void RegisterSoundsLike<R>(Type context, Expression<Func<string, R>> template, Func<string, R> call)
        => SoundsLikeByContext.TryAdd(context, new SoundsLikeFunction<R>(template, call));

    /// <summary>Adds the shapes of a referenced assembly. They load only when a lookup finds nothing.</summary>
    public static void AddSource(Action load)
    {
        while (true)
        {
            var current = Volatile.Read(ref _sources);
            if (Interlocked.CompareExchange(ref _sources, [.. current, load], current) == current)
            {
                return;
            }
        }
    }

    /// <summary>Runs each registration. One that names a type that the loaded assemblies do not have is left out.</summary>
    public static void Load(params Action[] registrations)
    {
        foreach (var register in registrations)
        {
            try
            {
                register();
            }
            catch (Exception e) when (IsMissingType(e))
            {
            }
        }
    }

    /// <summary>Creates a member whose type comes from another assembly, and that can lack the type in its loaded version.</summary>
    public static MemberShape Optional(Func<MemberShape> create)
    {
        try
        {
            return create();
        }
        catch (Exception e) when (IsMissingType(e))
        {
            return new AbsentMember();
        }
    }

    internal static TypeShape<T> Of<T>()
    {
        if (Registered<T>() is { } shape)
        {
            return shape;
        }

        LoadSources();
        return Registered<T>() ?? throw new QueryKitMetadataException(typeof(T));
    }

    internal static TypeShape Of(Type type)
    {
        if (Registered(type) is { } shape)
        {
            return shape;
        }

        LoadSources();
        return Registered(type) ?? throw new QueryKitMetadataException(type);
    }

    internal static SoundsLikeFunction? SoundsLike(Type context)
    {
        if (!SoundsLikeByContext.ContainsKey(context))
        {
            LoadSources();
        }

        return SoundsLikeByContext.GetValueOrDefault(context);
    }

    // No lock is held while a source runs, because it can wait for a module initializer that waits for this class.
    // A second run of a source does nothing.
    internal static void LoadSources()
    {
        while (true)
        {
            var loaded = Volatile.Read(ref _loadedSources);
            var sources = Volatile.Read(ref _sources);
            if (loaded >= sources.Length)
            {
                return;
            }

            Load(sources[loaded..]);
            Interlocked.CompareExchange(ref _loadedSources, sources.Length, loaded);
        }
    }

    internal static bool IsMissingType(Exception e) => e is TypeLoadException or FileNotFoundException or FileLoadException;

    private static TypeShape<T>? Registered<T>()
        => Volatile.Read(ref Slot<T>.Entry) is { } entry ? entry.Shape : BuiltIn<T>.Shape;

    private static TypeShape? Registered(Type type)
        => ByType.TryGetValue(type, out var shape) ? shape() : BuiltInShapes.Find(type);

    private static class Slot<T>
    {
        public static Entry<T>? Entry;
    }

    private static class BuiltIn<T>
    {
        public static readonly TypeShape<T>? Shape = (TypeShape<T>?)BuiltInShapes.Find(typeof(T));
    }

    // The merged shape belongs to one array of factories, so a late registration cannot leave an old shape behind.
    private sealed class Entry<T>(Func<TypeShape<T>>[] factories)
    {
        private TypeShape<T>? _shape;

        public Func<TypeShape<T>>[] Factories => factories;

        public TypeShape<T> Shape
            => Volatile.Read(ref _shape)
               ?? Interlocked.CompareExchange(ref _shape, TypeShape<T>.Merge(factories), null)
               ?? _shape;
    }
}

/// <summary>The <c>SoundsLike(string)</c> method of a DbContext, for a tree and for a direct call.</summary>
internal abstract class SoundsLikeFunction
{
    public abstract Expression On(Expression text);

    public abstract object? Call(string text);
}

internal sealed class SoundsLikeFunction<R>(Expression<Func<string, R>> template, Func<string, R> call) : SoundsLikeFunction
{
    public override Expression On(Expression text) => ((MethodCallExpression)template.Body).Update(null, [text]);

    public override object? Call(string text) => call(text);
}
