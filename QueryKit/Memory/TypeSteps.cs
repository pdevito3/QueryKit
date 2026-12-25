namespace QueryKit.Memory;

using System.Collections;
using System.Linq.Expressions;
using Binding;
using Generated;
using Operators;
using Trees;

/// <summary>Makes the steps, the operands, and the sort keys for one type. No caller sees the type argument.</summary>
internal abstract class TypeSteps
{
    /// <summary>Tests a value of the type itself, for example an item of a collection. Returns null when the type does not have the operator.</summary>
    public abstract Step? Test(in BoundClause clause);

    /// <summary>Compares two operands of the type or of its <c>V?</c>. Returns null when .NET does not have the operator for the type.</summary>
    public abstract PairStep? Compare(ComparisonOperator op, Operand left, Operand right);

    /// <summary>Reads the row itself, or the item of a collection.</summary>
    public abstract Operand Row { get; }

    public abstract Operand Constant(object? value);

    /// <summary>The items as an array, which an operator compares with an array property.</summary>
    public abstract Operand Array(IList items);

    /// <summary>Changes an <c>Operand&lt;V?&gt;</c> to an <c>Operand&lt;V&gt;</c>, and the operand of a class to an <c>Operand&lt;object&gt;</c>.</summary>
    public abstract Operand Normalize(Operand read);

    /// <summary>Compiles a user's lambda that gives a value of the type.</summary>
    public abstract Delegate Compile(Expression body, ParameterExpression row);

    /// <summary>Reads the result of a lambda from <see cref="Compile"/>.</summary>
    public abstract Operand Lambda(Delegate read);

    /// <summary>Gives the result of a lambda from <see cref="Compile"/> to a step.</summary>
    public abstract Step Through(Delegate read, Step next);

    public abstract SortKey SortKey(Delegate read);

    public abstract SortKey SortKey(Operand read);

    // For a collection with items of the type

    public abstract Step OverItems(Step item, bool all, bool? ofNull);

    public abstract int Count(object items);

    public abstract IEnumerable<object?> Items(object items);

    /// <summary>Finds a value of the type in a list that is a property.</summary>
    public abstract PairStep In(ComparisonOperator op, Operand value, Operand list);
}

internal abstract class TypeSteps<T> : TypeSteps
{
    public override Operand Array(IList items) => new ConstantOperand<object>(((List<T>)items).ToArray(), typeof(T[]));

    public override Step OverItems(Step item, bool all, bool? ofNull) => new ItemsStep<T>(item, all, ofNull);

    public override int Count(object items) => ((IEnumerable<T>)items).Count();

    public override IEnumerable<object?> Items(object items)
    {
        foreach (var item in (IEnumerable<T>)items)
        {
            yield return item;
        }
    }

    public override PairStep In(ComparisonOperator op, Operand value, Operand list)
        => list is Operand<object> items && list.Type.IsAssignableTo(typeof(ICollection<T>))
            ? new InPairStep<T>(this, value, items, op.IsNegative)
            : throw OperatorErrors.NeedsTexts(op, typeof(T), list.Type);

    /// <summary>Reads an operand of the type. Returns false for a null that the type does not have.</summary>
    public abstract bool TryRead(Operand value, object? row, out T read);
}

internal sealed class ValueSteps<V, TKind> : TypeSteps<V> where V : struct where TKind : struct, IValueKind<V>
{
    public static readonly ValueSteps<V, TKind> Instance = new();

    public override Operand Row => new RowOperand<V>(typeof(V));

    public override Step? Test(in BoundClause clause) => ValueTests.Step<V, TKind, InnerStepMaker<V, V, Same<V>>>(default, clause);

    public override PairStep? Compare(ComparisonOperator op, Operand left, Operand right)
        => (PairStep?)TKind.Step(new ValuePairMaker<V>((Operand<V>)left, (Operand<V>)right, op), op);

    public override Operand Constant(object? value) => new ConstantOperand<V>((V)value!, typeof(V));

    public override Operand Normalize(Operand read) => read;

    public override Delegate Compile(Expression body, ParameterExpression row) => UserLambda.Compile<V>(body, row);

    public override Operand Lambda(Delegate read) => new LambdaOperand<V>((Func<object?, V>)read, typeof(V));

    public override Step Through(Delegate read, Step next) => new LambdaStep<V>((Func<object?, V>)read, (InnerStep<V>)next);

    public override SortKey SortKey(Delegate read) => new ReadKey<V>((Func<object, V>)read);

    // The key is null for a null on the path
    public override SortKey SortKey(Operand read) => new OperandKey<V>((Operand<V>)read);

    public override bool TryRead(Operand value, object? row, out V read) => ((Operand<V>)value).TryRead(row, out read);
}

internal sealed class NullableSteps<V, TKind> : TypeSteps<V?> where V : struct where TKind : struct, IValueKind<V>
{
    public static readonly NullableSteps<V, TKind> Instance = new();

    public override Operand Row => new RowOperand<V>(typeof(V?));

    public override Step? Test(in BoundClause clause)
        => ValueTests.Step<V, TKind, InnerNullableStepMaker<V?, V, Same<V?>>>(new(new NullTest(clause)), clause);

    public override PairStep? Compare(ComparisonOperator op, Operand left, Operand right) => ValueSteps<V, TKind>.Instance.Compare(op, left, right);

    public override Operand Constant(object? value) => Normalize(new ConstantOperand<V?>((V?)value, typeof(V?)));

    public override Operand Normalize(Operand read) => new UnwrappedOperand<V>((Operand<V?>)read);

    public override Delegate Compile(Expression body, ParameterExpression row) => UserLambda.Compile<V?>(body, row);

    public override Operand Lambda(Delegate read) => Normalize(new LambdaOperand<V?>((Func<object?, V?>)read, typeof(V?)));

    public override Step Through(Delegate read, Step next) => new LambdaStep<V?>((Func<object?, V?>)read, (InnerStep<V?>)next);

    public override SortKey SortKey(Delegate read) => new ReadKey<V?>((Func<object, V?>)read);

    public override SortKey SortKey(Operand read) => new OperandKey<V>((Operand<V>)read);

    public override bool TryRead(Operand value, object? row, out V? read)
    {
        read = ((Operand<V>)value).TryRead(row, out var item) ? item : null;
        return true;
    }
}

/// <summary>A class, an interface, or a collection. A collection that is a struct is boxed.</summary>
internal class ObjectSteps<T> : TypeSteps<T>
{
    public static readonly ObjectSteps<T> Instance = new();

    public override Operand Row => new RowOperand<object>(typeof(T));

    public override Step? Test(in BoundClause clause)
    {
        var op = clause.Operator;
        if (op.IsStringComparisonOperator())
        {
            return null;
        }

        if (op.TakesList)
        {
            return new ObjectListStep<T>((List<T>)clause.Value!, op.IsNegative);
        }

        return clause.Value is null && op.IsEquality && BinaryTrees.UserOperator(op.Kind, typeof(T), typeof(T), isNullCheck: true) is null
            ? new NullStep(isNegative: op.IsNegative)
            : Pairs.Compare(op, Row, Constant(clause.Value), areSameType: true);
    }

    public override PairStep? Compare(ComparisonOperator op, Operand left, Operand right) => null;

    public override Operand Constant(object? value) => new ConstantOperand<object?>(value, typeof(T))!;

    public override Operand Normalize(Operand read) => read as Operand<object> ?? new ObjectOperand<T>((Operand<T>)read);

    public override Delegate Compile(Expression body, ParameterExpression row) => UserLambda.CompileObject(body, row);

    public override Operand Lambda(Delegate read) => new LambdaOperand<object?>((Func<object?, object?>)read, typeof(T))!;

    public override Step Through(Delegate read, Step next) => new LambdaStep((Func<object?, object?>)read, next);

    public override SortKey SortKey(Delegate read) => new ReadKey<object?>((Func<object, object?>)read);

    public override SortKey SortKey(Operand read) => new OperandObjectKey((Operand<object>)read);

    public override bool TryRead(Operand value, object? row, out T read)
    {
        ((Operand<object>)value).TryRead(row, out var item);
        read = (T)item!;
        return true;
    }
}

internal sealed class StringSteps : ObjectSteps<string>
{
    public static new readonly StringSteps Instance = new();

    public override Step? Test(in BoundClause clause) => TextTests.Step(new TextStepMaker<Itself>(), clause);

    public override PairStep? Compare(ComparisonOperator op, Operand left, Operand right)
        => op.IsEquality ? new TextEqualsPairStep((Operand<object>)left, (Operand<object>)right, op.IsNegative) : null;
}
