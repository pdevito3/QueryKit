namespace QueryKit.Binding;

using Configuration;
using Exceptions;
using Syntax;
using System.Linq.Expressions;

/// <summary>Binds the arithmetic on both sides of a comparison.</summary>
internal readonly ref struct ArithmeticBinder(ReadOnlySpan<char> filter, ref readonly SyntaxBuffer nodes, PathBinder paths, ValueBinder values)
{
    private readonly ReadOnlySpan<char> _filter = filter;
    private readonly ref readonly SyntaxBuffer _nodes = ref nodes;
    private readonly PathBinder _paths = paths;
    private readonly ValueBinder _values = values;

    public List<BoundTerm> Terms { get; } = [];

    /// <summary>Adds one side. Returns false when it has a property that the configuration ignores.</summary>
    public bool TryAdd(int root, bool mayIgnoreUnknown, IgnoredClauseBehavior ignored)
    {
        if (IsValue(_nodes[root]))
        {
            return ValueBinder.ReadNumber(_values.TextOf(_nodes[root])) is { } number
                ? Add(number)
                : TryAddProperty(_nodes[root].Text, mayIgnoreUnknown, ignored);
        }

        // The reader adds the operands of an operator before the operator, so the nodes of a side are next to each other in
        // postfix order. A long sum is a deep tree, so the binder does not walk down the tree.
        var first = root;
        while (_nodes[first].First >= 0)
        {
            first = _nodes[first].First;
        }

        var canCompare = true;
        for (var i = first; i <= root; i++)
        {
            ref readonly var node = ref _nodes[i];
            canCompare &= node.Kind switch
            {
                NodeKind.Name => TryAddProperty(node.Text, mayIgnoreUnknown, ignored),
                NodeKind.Number => Add(ValueBinder.ReadNumber(node.Text.In(_filter))!),
                _ => Add(node.Kind)
            };
        }

        return canCompare;
    }

    /// <summary>Refuses a value that is not a number and not the name of a property.</summary>
    public void ThrowIfNoNumber(int root)
    {
        ref readonly var node = ref _nodes[root];
        if (!IsValue(node))
        {
            return;
        }

        var text = _values.TextOf(node);
        if (ValueBinder.ReadNumber(text) is null && !(node.Kind is NodeKind.Bare or NodeKind.Text && IsPropertyName(text)))
        {
            throw new InvalidOperationException($"'{text}' is not a property or a number.");
        }
    }

    private static bool IsValue(in SyntaxNode node)
        => node.Kind is NodeKind.Bare or > NodeKind.PropertyList and < NodeKind.Add and not NodeKind.Name;

    // v1 also reads a quoted property name on the right side of arithmetic
    private static bool IsPropertyName(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || !char.IsLetter(text[0]) || text is "null")
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!char.IsLetterOrDigit(c) && c is not ('_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private bool TryAddProperty(TextSpan name, bool mayIgnoreUnknown, IgnoredClauseBehavior ignored)
    {
        var property = _paths.Resolve(name.In(_filter));
        if (property.Kind != PropertyKind.Member)
        {
            // Arithmetic supports only members, so a derived property or a custom operation is unknown here
            return mayIgnoreUnknown ? false : throw new UnknownFilterPropertyException(property.UnknownSegment!);
        }

        if (!property.CanFilter)
        {
            return ignored == IgnoredClauseBehavior.Throw ? throw PreventedPropertyException.ForFilter(name.In(_filter).ToString()) : false;
        }

        if (!property.Path.IsPlainProperty)
        {
            throw new InvalidOperationException($"'{name.In(_filter)}' is not one value that arithmetic can use.");
        }

        Terms.Add(new BoundTerm(property.Path, null, default));
        return true;
    }

    private bool Add(object number)
    {
        Terms.Add(new BoundTerm(null, number, default));
        return true;
    }

    private bool Add(NodeKind kind)
    {
        Terms.Add(new BoundTerm(null, null, kind switch
        {
            NodeKind.Add => ExpressionType.Add,
            NodeKind.Subtract => ExpressionType.Subtract,
            NodeKind.Multiply => ExpressionType.Multiply,
            NodeKind.Divide => ExpressionType.Divide,
            _ => ExpressionType.Modulo
        }));
        return true;
    }
}
