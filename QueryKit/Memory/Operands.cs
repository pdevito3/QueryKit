namespace QueryKit.Memory;

using System.Diagnostics.CodeAnalysis;
using Binding;
using Generated;

/// <summary>
/// One side of a comparison that is not one member with one value: a property that is compared with a property, arithmetic, or a
/// sort key with a path.
/// </summary>
/// <param name="type">The declared type, which can be a <c>V?</c>.</param>
internal abstract class Operand(Type type)
{
    public Type Type { get; } = type;

    /// <summary>The type without the question mark.</summary>
    public Type NotNullType => Nullable.GetUnderlyingType(Type) ?? Type;

    /// <summary>What picks the type of the next operator.</summary>
    public virtual NumberKind Number => NumberKind.Of(NotNullType);

    public bool IsNullable => Nullable.GetUnderlyingType(Type) is not null;

    /// <summary>Reads <c>HasValue</c> of a <c>V?</c>.</summary>
    public abstract Operand HasValue();

    /// <summary>Reads <c>Value</c> of a <c>V?</c>.</summary>
    public abstract Operand Value();

    /// <summary>Checks the stack before each read.</summary>
    public abstract Operand Guarded();
}

/// <typeparam name="V">A struct without its question mark, or <c>object</c> for every other type.</typeparam>
internal abstract class Operand<V>(Type type) : Operand(type)
{
    /// <summary>Returns false for null.</summary>
    public abstract bool TryRead(object? row, [MaybeNullWhen(false)] out V value);

    public override Operand HasValue() => new HasValueOperand<V>(this);

    public override Operand Value() => new ValueOperand<V>(this);

    public override Operand Guarded() => new GuardedOperand<V>(this);
}

/// <summary>The row of a filter. A null in the list of rows is an error in the app, and not a null value.</summary>
internal sealed class FilterRowOperand(Type type) : Operand<object>(type)
{
    public override bool TryRead(object? row, out object value)
    {
        value = row ?? throw new NullReferenceException();
        return true;
    }
}

/// <summary>The row of a sort, or the item of a collection.</summary>
internal sealed class RowOperand<V>(Type type) : Operand<V>(type)
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value)
    {
        value = row is null ? default : (V)row;
        return row is not null;
    }
}

internal sealed class ConstantOperand<V>(V constant, Type type) : Operand<V>(type)
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value)
    {
        value = constant;
        return value is not null;
    }
}

/// <summary>A user's lambda.</summary>
internal sealed class LambdaOperand<V>(Func<object?, V> read, Type type) : Operand<V>(type)
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value)
    {
        value = read(row);
        return value is not null;
    }
}

/// <summary>Reads a <c>V?</c> that arrives as one value, for example the result of a user's lambda.</summary>
internal sealed class UnwrappedOperand<V>(Operand<V?> inner) : Operand<V>(typeof(V?)) where V : struct
{
    public override bool TryRead(object? row, out V value)
    {
        inner.TryRead(row, out var wrapped);
        value = wrapped.GetValueOrDefault();
        return wrapped.HasValue;
    }
}

/// <summary>Reads a class as an object.</summary>
internal sealed class ObjectOperand<T>(Operand<T> inner) : Operand<object>(typeof(T))
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out object value)
    {
        var hasValue = inner.TryRead(row, out var read);
        value = read;
        return hasValue;
    }
}

/// <summary>Reads a collection that is a struct, because the operand of each collection gives an object.</summary>
internal sealed class UnboxedOperand<TStruct>(Operand<object> inner) : Operand<TStruct>(typeof(TStruct))
{
    public static Operand<TStruct> Of(Operand owner) => owner as Operand<TStruct> ?? new UnboxedOperand<TStruct>((Operand<object>)owner);

    public override bool TryRead(object? row, [MaybeNullWhen(false)] out TStruct value)
    {
        var hasValue = inner.TryRead(row, out var boxed);
        value = hasValue ? (TStruct)boxed! : default;
        return hasValue;
    }
}

// The member of a null owner is null, so the operand can be null when the type of the member does not allow it.

internal sealed class ValueMemberOperand<V, TGet>(Operand<object> owner) : Operand<V>(typeof(V))
    where V : struct where TGet : struct, IValueGet<V>
{
    public override bool TryRead(object? row, out V value)
    {
        var hasOwner = owner.TryRead(row, out var from);
        value = hasOwner ? TGet.Get(from!) : default;
        return hasOwner;
    }
}

internal sealed class NullableMemberOperand<V, TGet>(Operand<object> owner) : Operand<V>(typeof(V?))
    where V : struct where TGet : struct, INullableGet<V>
{
    public override bool TryRead(object? row, out V value)
    {
        var read = owner.TryRead(row, out var from) ? TGet.Get(from) : null;
        value = read.GetValueOrDefault();
        return read.HasValue;
    }
}

internal sealed class ObjectMemberOperand<TGet>(Operand<object> owner, Type type) : Operand<object>(type)
    where TGet : struct, IObjectGet
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out object value)
    {
        value = owner.TryRead(row, out var from) ? TGet.Get(from) : null;
        return value is not null;
    }
}

/// <summary>A member of a struct. <typeparamref name="V"/> can be a <c>V?</c>, which <see cref="TypeSteps.Normalize"/> then unwraps.</summary>
internal sealed class InnerMemberOperand<TOwner, V, TGet>(Operand<TOwner> owner, Type type) : Operand<V>(type)
    where TGet : struct, IInnerGet<TOwner, V>
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value)
    {
        if (!owner.TryRead(row, out var from))
        {
            value = default;
            return false;
        }

        value = TGet.Get(in from);
        return value is not null;
    }
}

internal sealed class HasValueOperand<V>(Operand<V> owner) : Operand<bool>(typeof(bool))
{
    public override bool TryRead(object? row, out bool value)
    {
        value = owner.TryRead(row, out _);
        return true;
    }
}

internal sealed class ValueOperand<V>(Operand<V> owner) : Operand<V>(owner.NotNullType)
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value) => owner.TryRead(row, out value);
}

/// <summary>The text of a Guid, for the text operators.</summary>
internal sealed class GuidTextOperand(Operand<Guid> guid) : Operand<object>(typeof(string))
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out object value)
    {
        value = guid.TryRead(row, out var read) ? read.ToString() : null;
        return value is not null;
    }
}
