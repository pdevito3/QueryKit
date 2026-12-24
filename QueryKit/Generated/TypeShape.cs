namespace QueryKit.Generated;

using System.Collections;
using System.ComponentModel;
using System.Linq.Expressions;
using Binding;
using Memory;
using Trees;

/// <summary>What QueryKit knows about one type.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class TypeShape
{
    private protected TypeShape(MemberShape[] members)
    {
        Members = members;
    }

    public abstract Type Type { get; }

    /// <summary>The shape of an item, when the type is a collection.</summary>
    public virtual TypeShape? Item => null;

    /// <summary>In the order of a lookup: properties before fields, and the members of the type before inherited ones.</summary>
    internal MemberShape[] Members { get; private protected set; }

    /// <summary>The operators that the type declares.</summary>
    internal abstract UserOperator[] Operators { get; }

    /// <summary>Compares a value of the type itself, for a clause on the items of a collection. Null when the type does not have the operator.</summary>
    internal abstract Step? Test(in BoundClause clause);

    // The LINQ calls on a collection whose items have this type.
    internal abstract MethodCallExpression Any(Expression items, Expression test, ParameterExpression item);

    internal abstract MethodCallExpression All(Expression items, Expression test, ParameterExpression item);

    internal abstract MethodCallExpression Count(Expression items);

    /// <summary>Calls <c>ICollection&lt;T&gt;.Contains</c>, for the in operators.</summary>
    internal abstract MethodCallExpression Contains(Expression list, Expression item);

    /// <summary>The shape of the <c>V</c> of a <c>V?</c>, and the shape itself for every other type.</summary>
    internal virtual TypeShape NotNull => this;

    /// <summary>The type that can also hold null: <c>V?</c> for a value type.</summary>
    internal virtual Type OrNull => Type;

    /// <summary>Reads a value from a filter. Throws the exception of the parse method of the type.</summary>
    internal abstract object Parse(ReadOnlySpan<char> text, bool inList);

    /// <summary>True for a type that <c>HasConversion&lt;string&gt;</c> can build from a text.</summary>
    internal abstract bool HasTextConstructor { get; }

    internal abstract object Construct(string text);

    internal abstract Expression Construct(Expression text);

    internal abstract Expression ToExpression(object? value, bool asParameter);

    /// <summary>An empty list for the items of an in operator.</summary>
    internal abstract IList NewList();

    internal abstract Expression ToListExpression(IList items, bool asParameter);

    internal abstract Expression ToArrayExpression(IList items);

    /// <summary>The shape that serves the type now. It differs from this one after another assembly registers the same type.</summary>
    private protected abstract TypeShape Current { get; }

    /// <summary>Finds a member. The search ignores case, and the first match wins.</summary>
    public MemberShape? Find(ReadOnlySpan<char> name)
    {
        if (Search(name) is { } found)
        {
            return found;
        }

        QueryKitMetadata.LoadSources();
        var current = Current;
        return ReferenceEquals(current, this) ? null : current.Search(name);
    }

    private MemberShape? Search(ReadOnlySpan<char> name)
    {
        foreach (var member in Members)
        {
            if (name.Equals(member.Name, StringComparison.OrdinalIgnoreCase) && member.Exists)
            {
                return member;
            }
        }

        return null;
    }
}

/// <summary>A class or an interface that is not a collection. The derived types are the other kinds of type.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public class TypeShape<T>(
    MemberShape[] members,
    TextConstructor<T>? fromText = null,
    ValueReader<T>? read = null,
    UserOperator[]? operators = null) : TypeShape(members)
{
    private UserOperator[] _operators = operators ?? [];

    public override Type Type => typeof(T);

    /// <summary>For HasConversion&lt;string&gt;. Null when the type has no public constructor that takes one string.</summary>
    internal TextConstructor<T>? FromText { get; private set; } = fromText;

    /// <summary>Reads a value of an enum. Null for every other type.</summary>
    internal ValueReader<T>? Read { get; private set; } = read;

    internal override UserOperator[] Operators => _operators;

    private protected override TypeShape Current => QueryKitMetadata.Of<T>();

    internal override Step? Test(in BoundClause clause)
        => clause.Value is null && !typeof(T).IsValueType ? NullTests.Step<Itself>(clause.Operator) : null;

    internal override MethodCallExpression Any(Expression items, Expression test, ParameterExpression item) => ItemCalls<T>.Any(items, test, item);

    internal override MethodCallExpression All(Expression items, Expression test, ParameterExpression item) => ItemCalls<T>.All(items, test, item);

    internal override MethodCallExpression Count(Expression items) => ItemCalls<T>.Count(items);

    internal override MethodCallExpression Contains(Expression list, Expression item) => ItemCalls<T>.Contains(list, item);

    internal override object Parse(ReadOnlySpan<char> text, bool inList)
        => Read is { } read && read(text, out var value) ? value! : ValueReaders.Read(typeof(T), text, inList);

    internal override bool HasTextConstructor => FromText is not null;

    internal override object Construct(string text) => FromText!.Create(text)!;

    internal override Expression Construct(Expression text) => FromText!.On(text);

    internal override Expression ToExpression(object? value, bool asParameter)
        => asParameter ? ValueTrees<T>.Parameter((T)value!) : ValueTrees<T>.Literal(value);

    internal override IList NewList() => new List<T>();

    internal override Expression ToListExpression(IList items, bool asParameter)
        => asParameter ? ValueTrees<List<T>>.Parameter((List<T>)items) : Expression.Constant(new InListValues<T>((List<T>)items));

    internal override Expression ToArrayExpression(IList items) => ArrayTrees<T>.Create((List<T>)items);

    // Two libraries can be built against different versions of the assembly that declares T. The shape with the most members
    // gives the order. A member that two shapes have stays twice, because only one of them can fit the loaded version.
    internal static TypeShape<T> Merge(Func<TypeShape<T>>[] factories)
    {
        if (factories.Length == 1)
        {
            return factories[0]();
        }

        var shapes = factories.Select(create => create()).OrderByDescending(shape => shape.Members.Length).ToArray();
        var merged = shapes[0];
        merged.Members = [.. shapes.SelectMany(shape => shape.Members)];
        merged.FromText = shapes.Select(shape => shape.FromText).FirstOrDefault(fromText => fromText is not null);
        merged.Read = shapes.Select(shape => shape.Read).FirstOrDefault(read => read is not null);
        merged._operators = [.. shapes.SelectMany(shape => shape.Operators)];
        return merged;
    }
}

/// <summary>A value that clauses compare.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class ValueShape<V, TKind>(
    MemberShape[] members,
    TextConstructor<V>? fromText = null,
    ValueReader<V>? read = null,
    UserOperator[]? operators = null) : TypeShape<V>(members, fromText, read, operators)
    where V : struct where TKind : struct, IValueKind<V>
{
    internal override Type OrNull => typeof(V?);

    internal override Step? Test(in BoundClause clause) => TKind.Step(new InnerStepMaker<V, V, Same<V>>(), clause.Operator, (V)clause.Value!);
}

/// <summary>A <c>V?</c>. Its members are <c>HasValue</c> and <c>Value</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class NullableShape<V, TKind>() : TypeShape<V?>(
[
    new InnerMember<V?, bool, EqualOnly<bool>, HasValue>("HasValue", static () => x => x.HasValue),
    new InnerMember<V?, V, TKind, Value>("Value", static () => x => x!.Value)
])
    where V : struct where TKind : struct, IValueKind<V>
{
    private protected override TypeShape Current => this;

    internal override TypeShape NotNull => QueryKitMetadata.Of<V>();

    internal override Expression ToExpression(object? value, bool asParameter)
        => asParameter ? base.ToExpression(value, asParameter) : NullableTrees<V>.Literal(value);

    internal override Step? Test(in BoundClause clause)
        => clause.Value is null
            ? new InnerNullableStep<V?, V, Same<V?>, Never<V>>(default, NullTests.OfNull(clause.Operator), NullTests.OfValue(clause.Operator))
            : TKind.Step(new InnerNullableStepMaker<V?, V, Same<V?>>(NullTests.OfValue(clause.Operator)), clause.Operator, (V)clause.Value);

    private readonly struct HasValue : IInnerGet<V?, bool> { public static bool Get(in V? owner) => owner.HasValue; }
    private readonly struct Value : IInnerGet<V?, V> { public static V Get(in V? owner) => owner!.Value; }
}

/// <summary>An <c>IEnumerable&lt;TItem&gt;</c> other than a string. Its members are the members of the collection type itself.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class CollectionShape<TCollection, TItem>(
    MemberShape[] members,
    TextConstructor<TCollection>? fromText = null,
    ValueReader<TCollection>? read = null,
    UserOperator[]? operators = null) : TypeShape<TCollection>(members, fromText, read, operators)
    where TCollection : IEnumerable<TItem>
{
    public override TypeShape Item => QueryKitMetadata.Of<TItem>();
}

/// <summary>Reads a value from a filter. Returns false when the text is not a value of the type.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public delegate bool ValueReader<T>(ReadOnlySpan<char> text, out T value);

/// <summary>The public constructor of <typeparamref name="T"/> that takes one string, for a tree and for a direct call.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class TextConstructor<T>(Func<Expression<Func<string, T>>> template, Func<string, T> create)
{
    private NewExpression? _body;

    internal Expression On(Expression text) => (_body ??= (NewExpression)template().Body).Update([text]);

    internal T Create(string text) => create(text);
}

/// <summary>An operator that a type declares, such as <c>Money + Money</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class UserOperator
{
    private protected UserOperator(ExpressionType kind, Type left, Type right)
    {
        Kind = kind;
        Left = left;
        Right = right;
    }

    internal ExpressionType Kind { get; }

    internal Type Left { get; }

    internal Type Right { get; }

    internal abstract Expression On(Expression left, Expression right);

    internal abstract object? Call(object? left, object? right);
}

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class UserOperator<TLeft, TRight, TResult>(
    ExpressionType kind,
    Func<Expression<Func<TLeft, TRight, TResult>>> template,
    Func<TLeft, TRight, TResult> call) : UserOperator(kind, typeof(TLeft), typeof(TRight))
{
    private BinaryExpression? _body;

    // The operator itself goes into the tree, so a V? operand lifts it as in C#, and nothing looks it up by its name.
    internal override Expression On(Expression left, Expression right)
        => Expression.MakeBinary(Kind, left, right, liftToNull: false, (_body ??= (BinaryExpression)template().Body).Method);

    internal override object? Call(object? left, object? right) => call((TLeft)left!, (TRight)right!);
}
