namespace QueryKit.Binding;

using System.Runtime.CompilerServices;
using Configuration;
using Exceptions;
using Generated;
using Operators;
using Syntax;

/// <summary>Walks the nodes of a filter, resolves its names, converts its values, and calls a builder for each clause.</summary>
internal readonly ref struct FilterBinder<TClause, TBuilder> where TBuilder : struct, IFilterBuilder<TClause>
{
    private readonly ReadOnlySpan<char> _filter;
    private readonly ref readonly SyntaxBuffer _nodes;
    private readonly IQueryKitConfiguration? _config;
    private readonly IgnoredClauseBehavior _ignored;
    private readonly PathBinder _paths;
    private readonly ValueBinder _values;
    private readonly TBuilder _builder;

    private FilterBinder(ReadOnlySpan<char> filter, ref readonly SyntaxBuffer nodes, TypeShape row, IQueryKitConfiguration? config, TBuilder builder)
    {
        _filter = filter;
        _nodes = ref nodes;
        _config = config;
        var behavior = config as IQueryKitFilterBehavior;
        _ignored = behavior?.IgnoredClauseBehavior ?? IgnoredClauseBehavior.Remove;
        _paths = new PathBinder(row, config);
        _values = new ValueBinder(filter, in nodes, behavior?.DateTimeKindForValuesWithoutOffset ?? DateTimeKind.Utc);
        _builder = builder;
    }

    /// <exception cref="QueryKitException">The filter is not valid for the type of the row.</exception>
    public static TClause Bind(ReadOnlySpan<char> filter, TypeShape row, IQueryKitConfiguration? config, TBuilder builder)
    {
        var nodes = new SyntaxBuffer();
        try
        {
            var root = FilterReader.Read(filter, config, ref nodes);
            var binder = new FilterBinder<TClause, TBuilder>(filter, in nodes, row, config, builder);
            return binder.TryBind(root, out var clause) ? clause : builder.True();
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or FormatException or OverflowException)
        {
            // The operator, the type, and the value do not fit together
            throw new ParsingException(e);
        }
        finally
        {
            nodes.Dispose();
        }
    }

    private bool MayRemove => _config?.AllowUnknownProperties == true && _ignored != IgnoredClauseBehavior.Throw;

    // Returns false when the configuration removes the clause. An operator then keeps only its other side.
    private bool TryBind(int index, out TClause clause)
    {
        ref readonly var node = ref _nodes[index];
        if (node.Kind == NodeKind.Compare)
        {
            return TryCompare(node, out clause);
        }

        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw new ParsingException(new InvalidOperationException("The filter is nested too deep."));
        }

        clause = default!;
        var hasClause = false;
        for (var i = node.First; i >= 0; i = _nodes[i].Next)
        {
            if (TryBind(i, out var next))
            {
                clause = hasClause ? _builder.Join(node.Kind == NodeKind.And, clause, next) : next;
                hasClause = true;
            }
        }

        return hasClause;
    }

    private bool TryCompare(in SyntaxNode node, out TClause clause)
    {
        var op = ComparisonOperator.Get(
            node.Operator, (node.Flags & NodeFlags.CaseInsensitive) != 0, (node.Flags & NodeFlags.UsesAll) != 0);
        ref readonly var left = ref _nodes[node.First];
        return left.Kind switch
        {
            NodeKind.Name => TryCompareName(left.Text, op, _nodes[left.Next], out clause),
            NodeKind.PropertyList => TryCompareNames(left, op, _nodes[left.Next], out clause),
            _ => TryCompareArithmetic(node.First, op, out clause)
        };
    }

    private bool TryCompareName(TextSpan name, ComparisonOperator op, in SyntaxNode value, out TClause clause)
    {
        var property = _paths.Resolve(name.In(_filter));
        if (property.Kind == PropertyKind.Unknown && _config?.AllowUnknownProperties != true)
        {
            throw new UnknownFilterPropertyException(property.UnknownSegment!);
        }

        if (property.Kind == PropertyKind.Unknown || !property.CanFilter)
        {
            return Ignore(property, name, out clause);
        }

        if (property.Kind == PropertyKind.CustomOperation)
        {
            clause = _builder.CustomOperation(property.Mapping!, op, _values.BindUntyped(value));
            return true;
        }

        if (_config is not null)
        {
            property = _paths.InsideConversion(property);
        }

        var path = property.Path;
        if (value.Kind == NodeKind.Bare && IsPropertyName(value))
        {
            var right = _paths.ResolveOnRight(value.Text.In(_filter));
            if (!right.CanFilter)
            {
                return Ignore(right, value.Text, out clause);
            }

            if (right.Kind == PropertyKind.Member && right.Path.IsPlainProperty)
            {
                clause = CompareProperties(property, op, right.Path);
                return true;
            }

            if (value.Text.In(_filter).Contains('.'))
            {
                // A path through a collection is a member, but it is not one value to compare with
                throw new UnknownFilterPropertyException(right.UnknownSegment ?? value.Text.In(_filter).ToString());
            }
        }

        clause = CompareValue(property, name, op, value, property.Path.ReadsItems ? null : property.MemberPath);
        return true;
    }

    // One word is a property only when the row has it. A path with a '.' is always one.
    private bool IsPropertyName(in SyntaxNode value)
    {
        var text = _values.TextOf(value);
        return value.Text.In(_filter).Contains('.') || !bool.TryParse(text, out _) && _paths.IsProperty(text);
    }

    private TClause CompareProperties(in BoundProperty left, ComparisonOperator op, BoundPath right)
        => _builder.Compare(new BoundComparison
        {
            Operator = op,
            Left = left.Path,
            Right = right,
            LeftAsText = op.IsStringComparisonOperator() && IsGuid(left.Path.Type),
            RightAsText = op.IsStringComparisonOperator() && IsGuid(right.Type),
            CaseMode = CaseMode(op, left.Path.ReadsItems ? null : left.MemberPath),
            DbContextType = _config?.DbContextType
        });

    private TClause CompareValue(in BoundProperty property, TextSpan name, ComparisonOperator op, in SyntaxNode value, string? casePath)
    {
        var path = property.Path;
        return _builder.Compare(new BoundComparison
        {
            Operator = op,
            Left = path,
            LeftAsText = op.IsStringComparisonOperator() && IsGuid(path.Type),
            Value = IsWholeCollection(path, op, value) ? BindNullCollection(path, op)
                : _values.Bind(value, op, path.Type, name, property.Mapping),
            CaseMode = CaseMode(op, casePath),
            DbContextType = _config?.DbContextType
        });
    }

    // == null and != null on a collection compare the collection. On a path through a collection, they compare each item.
    private static bool IsWholeCollection(BoundPath path, ComparisonOperator op, in SyntaxNode value)
        => value is { Kind: NodeKind.Null, Flags: NodeFlags.None } && op.Value is OperatorValue.Equal or OperatorValue.NotEqual
            && path is { ReadsItems: false, Type.IsCollection: true, Body: null or System.Linq.Expressions.MemberExpression };

    private static BoundValue BindNullCollection(BoundPath path, ComparisonOperator op)
        => path.Body is not null || path.Last.AllowsNull
            ? new BoundValue(BoundValueKind.NullCollection, path.Type.Shape, null)
            : throw new QueryKitParsingException(
                $"The collection '{path.Last.Name}' cannot be null. To find an empty collection, use '#== 0'.",
                QueryKitParsingReason.RefusesNull,
                op.Operator());

    private bool TryCompareNames(in SyntaxNode list, ComparisonOperator op, in SyntaxNode value, out TClause clause)
    {
        clause = default!;
        var hasClause = false;
        for (var i = list.First; i >= 0; i = _nodes[i].Next)
        {
            var name = _nodes[i].Text;
            var property = _paths.Resolve(name.In(_filter));
            if (!property.CanFilter)
            {
                ThrowIfIgnoringThrows(property, name);
                continue;
            }

            if (property.Kind is PropertyKind.Unknown or PropertyKind.CustomOperation)
            {
                if (MayRemove)
                {
                    continue;
                }

                throw new UnknownFilterPropertyException(property.UnknownSegment!);
            }

            var casePath = property.Kind == PropertyKind.Derived ? name.In(_filter).ToString() : property.MemberPath;
            var next = CompareValue(property, name, op, value, casePath);

            // A negative operator must hold for every property
            clause = hasClause ? _builder.Join(op.IsNegative, clause, next) : next;
            hasClause = true;
        }

        if (hasClause || _ignored == IgnoredClauseBehavior.Remove)
        {
            return hasClause;
        }

        clause = _builder.True();
        return true;
    }

    private bool TryCompareArithmetic(int left, ComparisonOperator op, out TClause clause)
    {
        var arithmetic = new ArithmeticBinder(_filter, in _nodes, _paths, _values);
        var right = _nodes[left].Next;
        arithmetic.ThrowIfNoNumber(right);
        var canCompare = arithmetic.TryAdd(left, MayRemove, _ignored) & arithmetic.TryAdd(right, MayRemove, _ignored);
        if (!canCompare)
        {
            return ReplaceIgnored(out clause);
        }

        clause = _builder.CompareArithmetic(op, arithmetic.Terms, _config?.DbContextType);
        return true;
    }

    private bool Ignore(in BoundProperty property, TextSpan name, out TClause clause)
    {
        ThrowIfIgnoringThrows(property, name);
        return ReplaceIgnored(out clause);
    }

    private bool ReplaceIgnored(out TClause clause)
    {
        clause = _ignored == IgnoredClauseBehavior.Remove ? default! : _builder.Ignored();
        return _ignored != IgnoredClauseBehavior.Remove;
    }

    private void ThrowIfIgnoringThrows(in BoundProperty property, TextSpan name)
    {
        if (_ignored == IgnoredClauseBehavior.Throw)
        {
            throw property.Kind == PropertyKind.Unknown
                ? new UnknownFilterPropertyException(property.UnknownSegment!)
                : PreventedPropertyException.ForFilter(name.In(_filter).ToString());
        }
    }

    private CaseInsensitiveMode CaseMode(ComparisonOperator op, string? memberPath)
        => op.CaseInsensitive ? _paths.CaseMode(memberPath) : CaseInsensitiveMode.Lower;

    private static bool IsGuid(OperandType type) => type.Shape.NotNull.Type == typeof(Guid);
}
