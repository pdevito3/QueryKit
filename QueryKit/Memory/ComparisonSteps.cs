namespace QueryKit.Memory;

using System.Collections;
using Binding;
using Configuration;
using Exceptions;
using Generated;
using Operators;
using Trees;

/// <summary>Picks the step of one comparison. It checks the two sides in the order of <c>ComparisonTrees</c>, so the errors are the same.</summary>
internal readonly ref struct ComparisonSteps(ComparisonOperator op, ref readonly LeftSide left, CaseInsensitiveMode mode, Type? dbContextType)
{
    private readonly ref readonly LeftSide _left = ref left;

    /// <param name="value">The value of the filter. It counts only when <paramref name="right"/> is null.</param>
    /// <param name="right">A property or arithmetic.</param>
    public Step Create(in BoundValue value, Operand? right)
    {
        if (op.TakesList)
        {
            if (right is null ? value.Kind != BoundValueKind.List : right.Type == typeof(string) || !right.Type.IsAssignableTo(typeof(IEnumerable)))
            {
                throw OperatorErrors.NeedsList(op);
            }

            return _left.Type.IsCollection ? OnItems(value, right) : OnValue(value, right);
        }

        if (op.IsCountOperator())
        {
            return Count(right ?? Constant(value));
        }

        if (op.Value is OperatorValue.SoundsLike or OperatorValue.DoesNotSoundLike)
        {
            return SoundsLike(right ?? Constant(value));
        }

        if (right is null && value is { Kind: BoundValueKind.Value, Value: null } && op.NeedsText(value.Shape.Type == typeof(string)))
        {
            throw OperatorErrors.RefusesNull(op);
        }

        // A null of the type of the collection compares the collection and not its items
        if (_left.Type.IsCollection && value.Kind != BoundValueKind.NullCollection && (right ?? Constant(value)).Type != _left.CollectionType)
        {
            return OnItems(value, right);
        }

        return op.Value is OperatorValue.Has or OperatorValue.DoesNotHave ? throw OperatorErrors.NeedsCollection(op) : OnValue(value, right);
    }

    private static Operand Constant(in BoundValue value)
        => value.Kind == BoundValueKind.List ? value.Shape.InMemory.Array((IList)value.Value!) : value.Shape.InMemory.Constant(value.Value);

    private Step OnValue(in BoundValue value, Operand? right)
    {
        var compares = op.IsEquality && _left.IsObject;
        if (right is null && !compares && (value.Kind == BoundValueKind.NullCollection || HasTypeOfLeft(value) && !HasNullableOperator(op)))
        {
            return _left.Test(new BoundClause(op, value.Value, mode), all: false) ?? throw NotDefined(value);
        }

        var a = _left.Read();
        var b = right ?? Constant(value);
        if (right is not null && a.NotNullType != b.NotNullType)
        {
            (a, b) = Arithmetic.Convert(a, b, NumberTypes.ForComparisonInMemory(a.Number.Type, b.Number.Type));
        }

        if (op.TakesList)
        {
            return _left.Type.Shape.InMemory.In(op, a, b);
        }

        if (IsText(op, a, b))
        {
            return new TextPairStep((Operand<object>)a, (Operand<object>)b, op, mode);
        }

        // Only a bool can compare after the conversion back
        if (compares)
        {
            a = new UnboxedBoolOperand((Operand<object>)a);
        }

        (a, b) = Arithmetic.Convert(a, b, NumberTypes.ForComparison(a.NotNullType, b.NotNullType));
        (a, b) = Arithmetic.ToBigInteger(a, b);
        return Pairs.Compare(op, a, b, a.NotNullType == b.NotNullType);
    }

    // A negative operator is the opposite of the positive one on all the items. "Some item is not a" is the opposite of "all are a".
    private Step OnItems(in BoundValue value, Operand? right)
    {
        var positive = Positive();
        var all = op.UsesAll != (op.Value == OperatorValue.NotEqual);
        var step = right is null && HasTypeOfLeft(value) && !HasNullableOperator(positive)
            ? _left.Test(new BoundClause(positive, value.Value, op.TakesList ? mode : CaseInsensitiveMode.Lower, IsOnItem: true), all) ?? throw NotDefined(value)
            : OnItems(positive, right ?? Constant(value), all);
        return op.IsNegative ? new NotStep(step) : step;
    }

    private ItemPairsStep OnItems(ComparisonOperator positive, Operand right, bool all)
    {
        var items = _left.ReadItems();
        var item = items.Value;
        if (positive.TakesList)
        {
            return new ItemPairsStep(items, _left.Type.Shape.InMemory.In(positive, item, right), all);
        }

        if (IsText(positive, item, right))
        {
            return new ItemPairsStep(items, new TextPairStep((Operand<object>)item, (Operand<object>)right, positive, CaseInsensitiveMode.Lower), all);
        }

        // An item keeps its type, so a number compares only with a number of the same type. A V compares with a V?.
        (item, right) = Arithmetic.ToBigInteger(item, right);
        var step = _left.Type.Shape.NotNull.Operators.Length == 0 || item.IsNullable == right.IsNullable ? null
            : BinaryTrees.UserOperator(positive.Kind, item.Type, right.Type)?.Call.Compare(item, right);
        return new ItemPairsStep(items, step ?? Pairs.Compare(positive, item, right, item.NotNullType == right.NotNullType), all);
    }

    private ComparisonOperator Positive()
    {
        var value = op.Value switch
        {
            OperatorValue.NotEqual or OperatorValue.Has or OperatorValue.DoesNotHave => OperatorValue.Equal,
            OperatorValue.NotContains => OperatorValue.Contains,
            OperatorValue.NotStartsWith => OperatorValue.StartsWith,
            OperatorValue.NotEndsWith => OperatorValue.EndsWith,
            OperatorValue.NotIn => OperatorValue.In,
            var same => same
        };
        return ComparisonOperator.Get(value, op.CaseInsensitive);
    }

    /// <summary>True for a text operator, and for an equality of two texts that ignores case.</summary>
    /// <exception cref="InvalidOperationException">A side of a text operator is not a text.</exception>
    private static bool IsText(ComparisonOperator op, Operand left, Operand right)
    {
        var areTexts = left.Type == typeof(string) && right.Type == typeof(string);
        return op.IsStringComparisonOperator()
            ? areTexts ? true : throw OperatorErrors.NeedsTexts(op, left.Type, right.Type)
            : areTexts && op is { CaseInsensitive: true, IsEquality: true };
    }

    private bool HasNullableOperator(ComparisonOperator comparison)
        => _left.Type.Shape is var shape && shape.NotNull != shape && !comparison.TakesList && !comparison.IsStringComparisonOperator()
            && BinaryTrees.HasNullableOperator(comparison.Kind, shape.NotNull);

    private bool HasTypeOfLeft(in BoundValue value)
        => value.Shape.Type == _left.Type.Shape.Type && (value.Kind != BoundValueKind.List || op.TakesList);

    private InvalidOperationException NotDefined(in BoundValue value)
        => op.IsStringComparisonOperator()
            ? OperatorErrors.NeedsTexts(op, _left.Type.Shape.Type, value.Shape.Type)
            : OperatorErrors.NotDefined(op.Kind, _left.Type.Shape.Type, value.Shape.Type);

    private Step Count(Operand right)
    {
        if (!_left.Type.IsCollection)
        {
            throw OperatorErrors.CountNeedsCollection();
        }

        return right is Operand<int> { IsNullable: false }
            ? Pairs.Compare(ComparisonOperator.Get(op.Value - OperatorValue.CountEqual), new CountOperand(_left.ReadItems()), right, areSameType: true)
            : throw OperatorErrors.CountNeedsNumber();
    }

    private SoundsLikeStep SoundsLike(Operand right)
    {
        if (dbContextType is null)
        {
            throw OperatorErrors.NeedsDbContext(op);
        }

        var function = QueryKitMetadata.SoundsLike(dbContextType) ?? throw new SoundsLikeNotImplementedException(dbContextType.FullName!);
        return !_left.Type.IsCollection && _left.Read() is var text && text.Type == typeof(string) && right.Type == typeof(string)
            ? new SoundsLikeStep(function, (Operand<object>)text, (Operand<object>)right, op.IsNegative)
            : throw OperatorErrors.NeedsTexts(op, _left.Type.Shape.Type, right.Type);
    }
}
