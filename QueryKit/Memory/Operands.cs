namespace QueryKit.Memory;

using System.Diagnostics.CodeAnalysis;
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

    public bool IsNullable => Nullable.GetUnderlyingType(Type) is not null;

    /// <summary>Reads the value only for the exception that a null on the path throws.</summary>
    public abstract void Touch(object? row);

    /// <summary>Reads <c>HasValue</c> of a <c>V?</c>.</summary>
    public abstract Operand HasValue(bool nullGivesNull);

    /// <summary>Reads <c>Value</c> of a <c>V?</c>.</summary>
    public abstract Operand Value(bool nullGivesNull);

    /// <summary>Checks the stack before each read.</summary>
    public abstract Operand Guarded();
}

/// <typeparam name="V">A struct without its question mark, or <c>object</c> for every other type.</typeparam>
internal abstract class Operand<V>(Type type) : Operand(type)
{
    /// <summary>Returns false for null.</summary>
    public abstract bool TryRead(object? row, [MaybeNullWhen(false)] out V value);

    public sealed override void Touch(object? row) => TryRead(row, out _);

    public override Operand HasValue(bool nullGivesNull) => new HasValueOperand<V>(this, nullGivesNull);

    public override Operand Value(bool nullGivesNull) => new ValueOperand<V>(this, nullGivesNull);

    public override Operand Guarded() => new GuardedOperand<V>(this);
}

/// <summary>The row itself, or the item of a collection.</summary>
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

// A null owner reaches the getter, which throws NullReferenceException. A sort does not read the member of a null owner, and its
// key is null.

internal sealed class ValueMemberOperand<V, TGet>(Operand<object> owner, bool nullGivesNull) : Operand<V>(typeof(V))
    where V : struct where TGet : struct, IValueGet<V>
{
    public override bool TryRead(object? row, out V value)
    {
        if (!owner.TryRead(row, out var from) && nullGivesNull)
        {
            value = default;
            return false;
        }

        value = TGet.Get(from!);
        return true;
    }
}

internal sealed class NullableMemberOperand<V, TGet>(Operand<object> owner, bool nullGivesNull) : Operand<V>(typeof(V?))
    where V : struct where TGet : struct, INullableGet<V>
{
    public override bool TryRead(object? row, out V value)
    {
        var read = owner.TryRead(row, out var from) || !nullGivesNull ? TGet.Get(from!) : null;
        value = read.GetValueOrDefault();
        return read.HasValue;
    }
}

internal sealed class ObjectMemberOperand<TGet>(Operand<object> owner, bool nullGivesNull, Type type) : Operand<object>(type)
    where TGet : struct, IObjectGet
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out object value)
    {
        value = owner.TryRead(row, out var from) || !nullGivesNull ? TGet.Get(from!) : null;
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

internal sealed class HasValueOperand<V>(Operand<V> owner, bool nullGivesNull) : Operand<bool>(typeof(bool))
{
    public override bool TryRead(object? row, out bool value)
    {
        value = owner.TryRead(row, out _);
        return value || !nullGivesNull;
    }
}

internal sealed class ValueOperand<V>(Operand<V> owner, bool nullGivesNull) : Operand<V>(owner.NotNullType)
{
    public override bool TryRead(object? row, [MaybeNullWhen(false)] out V value)
        => owner.TryRead(row, out value) || (nullGivesNull ? false : throw new InvalidOperationException("Nullable object must have a value."));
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
