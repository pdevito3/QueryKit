namespace QueryKit.Memory;

using System.Linq.Expressions;
using Binding;
using Generated;

/// <summary>The left side of a comparison: a path, or the result of arithmetic.</summary>
internal readonly struct LeftSide
{
    private readonly TypeShape? _row;
    private readonly BoundPath? _path;
    private readonly bool _asText;
    private readonly Operand? _result;

    public LeftSide(TypeShape row, BoundPath path, bool asText)
    {
        _row = row;
        _path = path;
        _asText = asText;
        Type = path.Type.WithText(asText);
    }

    public LeftSide(Operand result)
    {
        _result = result;
        Type = OperandType.Of(QueryKitMetadata.Of(result.Type));
    }

    public OperandType Type { get; }

    /// <summary>The type of the collection itself. Null when the path only reads values from the items of one.</summary>
    public Type? CollectionType => _path!.ReadsItems ? null : _path.Body?.Type ?? _path.Last.Shape.Type;

    /// <summary>True when the selector of a derived property gives an object.</summary>
    public bool IsObject => _path?.Body is { NodeType: ExpressionType.Convert } body && body.Type == typeof(object);

    public Operand Read() => _result ?? Paths.Read(_row!, _path!, _asText);

    public ItemPath ReadItems() => Paths.ReadItems(_row!, _path!, _asText);

    /// <summary>Makes the step for a clause with one value. Returns null when the type does not have the operator.</summary>
    /// <param name="clause">The clause on the value, or on each item.</param>
    /// <param name="all">True when every item must match.</param>
    public Step? Test(in BoundClause clause, bool all)
    {
        if (_path is null)
        {
            return null;
        }

        var withText = clause with { AsText = _asText };
        return _path.Body is null ? Paths.Test(_path, withText, all) : Paths.TestLambda(_path, withText, all);
    }
}

/// <summary>Reads the members of a path one after the other.</summary>
internal static class Paths
{
    public static Operand Read(TypeShape row, BoundPath path, bool asText)
    {
        Operand read;
        if (path.Body is { } body)
        {
            var lambda = UserLambda.Of(body, path.Row!);
            read = path.Type.IsCollection ? new LambdaOperand<object?>((Func<object?, object?>)lambda, body.Type)! : path.Type.Shape.InMemory.Lambda(lambda);
        }
        else
        {
            read = path.Last.Read(Read(new FilterRowOperand(row.Type), path.Parents));
        }

        return asText ? TextOf(read) : read;
    }

    /// <summary>Reads the members of an owner one after the other.</summary>
    public static Operand Read(Operand owner, ReadOnlySpan<MemberShape> path)
    {
        StackGuard.Reserve(path.Length);
        for (var i = 0; i < path.Length; i++)
        {
            owner = path[i].Read(owner);
            if ((i + 1) % StackGuard.Interval == 0)
            {
                owner = owner.Guarded();
            }
        }

        return owner;
    }

    /// <summary>Reads the items of a path that is a collection or that goes through one.</summary>
    public static ItemPath ReadItems(TypeShape row, BoundPath path, bool asText)
    {
        StackGuard.Reserve(path.Parents.Length);
        return path.Body is not null
            ? new ItemPath((Operand<object>)Read(row, path, asText: false), path.Type.Shape.InMemory, value: asText ? TextOf(path.Type.Shape.InMemory.Row) : null)
            : ReadItems(new FilterRowOperand(row.Type), [.. path.Parents, path.Last], asText, level: 1);
    }

    // Each collection reads the one inside it
    private static ItemPath ReadItems(Operand owner, ReadOnlySpan<MemberShape> path, bool asText, int level)
    {
        var i = 0;
        while (path[i].Shape.Item is null)
        {
            i++;
        }

        var read = path[i].Read(Read(owner, path[..i]));
        if (level % StackGuard.Interval == 0)
        {
            read = read.Guarded();
        }

        var collection = (Operand<object>)read;
        var items = path[i].Shape.Item!.InMemory;
        var rest = path[(i + 1)..];
        if (rest.IsEmpty)
        {
            return new ItemPath(collection, items, value: asText ? TextOf(items.Row) : null);
        }

        foreach (var member in rest)
        {
            if (member.Shape.Item is not null)
            {
                return new ItemPath(collection, items, ReadItems(items.Row, rest, asText, level + 1));
            }
        }

        var value = Read(items.Row, rest);
        return new ItemPath(collection, items, value: asText ? TextOf(value) : value);
    }

    private static GuidTextOperand TextOf(Operand guid) => new((Operand<Guid>)guid);

    public static Step? Test(BoundPath path, in BoundClause clause, bool all)
    {
        var last = path.Last;
        var isItems = clause.IsOnItem && last.Shape.Item is not null;
        if ((isItems ? last.Shape.Item!.InMemory.Test(clause) : last.Test(clause)) is not { } step)
        {
            return null;
        }

        // A null on the path is a null value, and a null collection has no items
        var parents = path.Parents;
        var ofNull = IsHasValue(path) ? step.Test(null) : new NullTest(clause).Is();
        if (isItems)
        {
            step = last.Through(last.Shape.Item!.InMemory.OverItems(step, all, ofNull: null), all);
            ofNull = all;
        }

        StackGuard.Reserve(parents.Length);
        var unguarded = 0;
        for (var i = parents.Length - 1; i >= 0; i--)
        {
            var shape = parents[i].Shape;
            if (shape.Item is not null)
            {
                step = shape.Item.InMemory.OverItems(step, all, ofNull);
                ofNull = all;
            }

            // A struct needs an InnerStep, and the next class on the path takes the guard
            if (++unguarded >= StackGuard.Interval && (shape.Item is not null || !shape.Type.IsValueType))
            {
                step = new GuardedStep(step);
                unguarded = 0;
            }

            step = parents[i].Through(step, ofNull);
        }

        return step;
    }

    // HasValue of a null is false, and not null
    private static bool IsHasValue(BoundPath path)
        => path.Last.Name == "HasValue" && !path.Parents.IsEmpty && OperandType.Of(path.Parents[^1].Shape).Shape is var owner && owner.NotNull != owner;

    public static Step? TestLambda(BoundPath path, in BoundClause clause, bool all)
    {
        var steps = path.Type.Shape.InMemory;
        var lambda = UserLambda.Of(path.Body!, path.Row!);
        if (!path.Type.IsCollection)
        {
            return steps.Test(clause) is { } next ? steps.Through(lambda, next) : null;
        }

        // Only a null is compared with the collection itself
        var step = clause.IsOnItem ? steps.Test(clause) is { } item ? steps.OverItems(item, all, ofNull: null) : null : new NullStep(clause.Operator.IsNegative);
        return step is null ? null : new LambdaStep((Func<object?, object?>)lambda, step);
    }
}
