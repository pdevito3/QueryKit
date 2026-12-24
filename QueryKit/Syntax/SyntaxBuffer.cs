namespace QueryKit.Syntax;

using System.Buffers;

/// <summary>
/// The nodes of one parse, in an array from the shared pool. The owner must call Dispose, also when the parse throws.
/// </summary>
internal struct SyntaxBuffer : IDisposable
{
    private const int FirstCapacity = 32;

    private SyntaxNode[]? _nodes;

    public int Count { get; private set; }

    public readonly ref SyntaxNode this[int index] => ref _nodes![index];

    public int Add(SyntaxNode node)
    {
        if (_nodes is null || Count == _nodes.Length)
        {
            Grow();
        }

        _nodes![Count] = node;
        return Count++;
    }

    /// <summary>Removes the nodes from this index on, after a reading that did not succeed.</summary>
    public void Truncate(int count) => Count = count;

    public void Dispose()
    {
        if (_nodes is not null)
        {
            ArrayPool<SyntaxNode>.Shared.Return(_nodes);
        }

        _nodes = null;
        Count = 0;
    }

    private void Grow()
    {
        var larger = ArrayPool<SyntaxNode>.Shared.Rent(_nodes is null ? FirstCapacity : _nodes.Length * 2);
        if (_nodes is not null)
        {
            _nodes.AsSpan(0, Count).CopyTo(larger);
            ArrayPool<SyntaxNode>.Shared.Return(_nodes);
        }

        _nodes = larger;
    }
}
