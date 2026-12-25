namespace QueryKit.Memory;

using System.Linq.Expressions;
using Binding;
using Generated;

/// <summary>The left side of a comparison: a path, or the result of arithmetic.</summary>
internal readonly struct LeftSide
{
    private readonly TypeShape? _row;
    private readonly BoundPath _path;
    private readonly bool _asText;
    private readonly Operand? _result;

    public LeftSide(TypeShape row, in BoundPath path, bool asText)
    {
        _row = row;
        _path = path;
        _asText = asText;
        Type = asText ? OperandType.Of(QueryKitMetadata.Of<string>()) : path.Type;
    }

    public LeftSide(Operand result)
    {
        _result = result;
        Type = OperandType.Of(QueryKitMetadata.Of(result.Type));
    }

    public OperandType Type { get; }

    /// <summary>The type of the collection itself. Null when the path only reads values from the items of one.</summary>
    public Type? CollectionType => _path.ReadsItems ? null : _path.Body?.Type ?? _path.Last.Shape.Type;

    /// <summary>True when the selector of a derived property gives an object.</summary>
    public bool IsObject => _path.Body is { NodeType: ExpressionType.Convert } body && body.Type == typeof(object);

    public Operand Read() => _result ?? Paths.Read(_row!, _path, _asText);

    public ItemPath ReadItems() => Paths.ReadItems(_row!, _path);

    /// <summary>Makes the step for a clause with one value. Returns null when the type does not have the operator.</summary>
    /// <param name="clause">The clause on the value, or on each item.</param>
    /// <param name="all">True when every item must match.</param>
    public Step? Test(in BoundClause clause, bool all)
    {
        if (_result is not null)
        {
            return null;
        }

        var withText = clause with { AsText = _asText || _path.ReadsItemsAsText };
        return _path.Body is null ? Paths.Test(_path, withText, all) : Paths.TestLambda(_path, withText, all);
    }
}

/// <summary>Reads the members of a path one after the other.</summary>
internal static class Paths
{
    public static Operand Read(TypeShape row, in BoundPath path, bool asText)
    {
        Operand read;
        if (path.Body is { } body)
        {
            var lambda = UserLambda.Of(body, path.Row!);
            read = path.Type.IsCollection ? new LambdaOperand<object?>((Func<object?, object?>)lambda, body.Type)! : path.Type.Shape.InMemory.Lambda(lambda);
        }
        else
        {
            read = row.InMemory.Row;
            foreach (var parent in path.Parents)
            {
                read = parent.Read(read);
            }

            read = path.Last.Read(read);
        }

        return asText ? new GuidTextOperand((Operand<Guid>)read) : read;
    }

    /// <summary>Reads the items of a path that is a collection or that goes through one.</summary>
    public static ItemPath ReadItems(TypeShape row, in BoundPath path)
        => path.Body is not null
            ? new ItemPath((Operand<object>)Read(row, path, asText: false), path.Type.Shape.InMemory)
            : ReadItems(row.InMemory.Row, [.. path.Parents, path.Last], path.ReadsItemsAsText);

    private static ItemPath ReadItems(Operand owner, ReadOnlySpan<MemberShape> path, bool asText)
    {
        var i = 0;
        for (; path[i].Shape.Item is null; i++)
        {
            owner = path[i].Read(owner);
        }

        var collection = (Operand<object>)path[i].Read(owner);
        var items = path[i].Shape.Item!.InMemory;
        var rest = path[(i + 1)..];
        if (rest.IsEmpty)
        {
            return new ItemPath(collection, items);
        }

        foreach (var member in rest)
        {
            if (member.Shape.Item is not null)
            {
                return new ItemPath(collection, items, ReadItems(items.Row, rest, asText));
            }
        }

        var value = items.Row;
        foreach (var member in rest)
        {
            value = member.Read(value);
        }

        return new ItemPath(collection, items, value: asText ? new GuidTextOperand((Operand<Guid>)value) : value);
    }

    public static Step? Test(in BoundPath path, in BoundClause clause, bool all)
    {
        var last = path.Last;
        var isItems = clause.IsOnItem && last.Shape.Item is not null;
        if ((isItems ? last.Shape.Item!.InMemory.Test(clause) : last.Test(clause)) is not { } step)
        {
            return null;
        }

        var parents = path.Parents;
        if (isItems)
        {
            step = last.Through(OverItems(last.Shape.Item!, step, parents));
        }

        for (var i = parents.Length - 1; i >= 0; i--)
        {
            step = parents[i].Through(parents[i].Shape.Item is { } item ? OverItems(item, step, parents[..i]) : step);
        }

        return step;

        Step OverItems(TypeShape item, Step next, ReadOnlySpan<MemberShape> before) => item.InMemory.OverItems(next, all, HasCollection(before));
    }

    public static Step? TestLambda(in BoundPath path, in BoundClause clause, bool all)
    {
        var steps = path.Type.Shape.InMemory;
        var lambda = UserLambda.Of(path.Body!, path.Row!);
        if (!path.Type.IsCollection)
        {
            return steps.Test(clause) is { } next ? steps.Through(lambda, next) : null;
        }

        // Only a null is compared with the collection itself
        var step = clause.IsOnItem ? steps.Test(clause) is { } item ? steps.OverItems(item, all, isNested: false) : null : new NullStep(clause.Operator.IsNegative);
        return step is null ? null : new LambdaStep((Func<object?, object?>)lambda, step);
    }

    private static bool HasCollection(ReadOnlySpan<MemberShape> path)
    {
        foreach (var member in path)
        {
            if (member.Shape.Item is not null)
            {
                return true;
            }
        }

        return false;
    }
}
