namespace QueryKit.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>How a type comes to a filter. The first one that applies is kept, so the order matters.</summary>
internal enum RootKind
{
    /// <summary>A QueryKit call or a <c>QueryKitType</c> attribute names the type.</summary>
    Call,

    /// <summary>A method or a type that can filter it names the type.</summary>
    Carrier,

    /// <summary>A derived property returns the type.</summary>
    Derived
}

internal sealed record Root(ITypeSymbol Type, SyntaxNode? Site, RootKind Kind);

/// <summary>Finds the types that the project filters. The generator and the analyzer both run it.</summary>
internal sealed class Discovery
{
    // Each step down a chain of generic methods can wrap the type once more. Past this depth the chain calls itself.
    private const int MaxOpenDepth = 8;

    private static readonly string[] Calls =
    [
        "ApplyQueryKit", "ApplyQueryKitFilter", "ApplyQueryKitSort", "ParseFilter", "ParseSort", "Property", "DerivedProperty",
        "CustomOperation", "HasConversion"
    ];

    private readonly Compilation _compilation;
    private readonly CancellationToken _cancellation;
    private readonly Carriers _finder;
    private readonly DerivedTypes _derived;
    private readonly (SyntaxTree Tree, NameIndex Names)[] _files;
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<SyntaxNode> _readCalls = [];
    private readonly HashSet<ITypeSymbol> _patterns = new(SymbolEqualityComparer.Default);
    private readonly Queue<Root> _work = new();
    private readonly Dictionary<ISymbol, List<Carrier>> _carriers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ISymbol, List<(ISymbol Symbol, SyntaxNode Site)>> _uses = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, Root> _roots = new(SymbolEqualityComparer.Default);

    private Discovery(Compilation compilation, CancellationToken cancellation)
    {
        _compilation = compilation;
        _cancellation = cancellation;
        _finder = new Carriers(compilation);
        _derived = new DerivedTypes(compilation, cancellation);
        _files = [.. compilation.SyntaxTrees.Select(tree => (tree, NameIndex.Of(tree)))];
    }

    public IEnumerable<Root> Roots => _roots.Values;

    /// <summary>The ids of the carriers that a project that references this one needs, with the place of each.</summary>
    public IEnumerable<(string Id, ISymbol Trigger)> Exports
        => _carriers.Values.SelectMany(carriers => carriers)
            .Select(carrier => (Id: _finder.Export(carrier), carrier.Trigger))
            .Where(export => export.Id is not null)
            .GroupBy(export => export.Id!, StringComparer.Ordinal)
            .Select(group => (group.Key, group.First().Trigger))
            .OrderBy(export => export.Key, StringComparer.Ordinal);

    /// <summary>Each <c>HasConversion&lt;string&gt;</c>, with the type of its property.</summary>
    public List<(ITypeSymbol Type, SyntaxNode Site)> TextConversions { get; } = [];

    public static Discovery Run(Compilation compilation, CancellationToken cancellation)
    {
        var discovery = new Discovery(compilation, cancellation);
        discovery.Run();
        return discovery;
    }

    private void Run()
    {
        foreach (var type in NamedTypes(_compilation, _cancellation))
        {
            _work.Enqueue(type);
        }

        foreach (var pattern in _finder.Imported())
        {
            _work.Enqueue(new Root(pattern, null, RootKind.Carrier));
        }

        foreach (var name in Calls)
        {
            Read(name);
        }

        while (_work.Count > 0)
        {
            _cancellation.ThrowIfCancellationRequested();
            var next = _work.Dequeue();
            if (next.Type.HasError())
            {
                continue;
            }

            if (!next.Type.Variables().Any())
            {
                if (!_roots.TryGetValue(next.Type, out var known) || next.Kind < known.Kind)
                {
                    _roots[next.Type] = next;
                }
            }
            else if (next.Type.Depth() <= MaxOpenDepth && !next.Type.AnonymousTypes().Any() && _patterns.Add(next.Type))
            {
                foreach (var carrier in _finder.Of(next.Type))
                {
                    Add(carrier);
                }
            }
        }
    }

    /// <summary>The types that <c>QueryKitType</c> names.</summary>
    public static IEnumerable<Root> NamedTypes(Compilation compilation, CancellationToken cancellation)
        => compilation.Assembly.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == "QueryKit.QueryKitTypeAttribute")
            .Where(attribute => attribute.ConstructorArguments.Length == 1
                                && attribute.ConstructorArguments[0].Value is ITypeSymbol and not INamedTypeSymbol { IsUnboundGenericType: true })
            .Select(attribute => new Root(
                (ITypeSymbol)attribute.ConstructorArguments[0].Value!, attribute.ApplicationSyntaxReference?.GetSyntax(cancellation), RootKind.Call));

    private void Add(Carrier carrier)
    {
        var key = carrier.Trigger.OriginalDefinition;
        if (_uses.TryGetValue(key, out var uses))
        {
            foreach (var (symbol, site) in uses)
            {
                Apply(carrier, symbol, site);
            }
        }

        if (!_carriers.TryGetValue(key, out var carriers))
        {
            _carriers.Add(key, carriers = []);
        }

        carriers.Add(carrier);
        foreach (var name in carrier.Names)
        {
            Read(name);
        }
    }

    // Binds each use of a name. Binding is the slow part, so a name that no carrier has is never bound.
    private void Read(string name)
    {
        if (!_names.Add(name))
        {
            return;
        }

        foreach (var (tree, names) in _files)
        {
            foreach (var node in names.Find(tree, name))
            {
                _cancellation.ThrowIfCancellationRequested();
                var info = _derived.Model(tree).GetSymbolInfo(node, _cancellation);
                switch (info.Symbol ?? info.CandidateSymbols.FirstOrDefault())
                {
                    case IMethodSymbol method when IsQueryKitCall(method):
                        ReadCall(method, node);
                        break;
                    case IMethodSymbol { ReducedFrom: { } full } reduced when full.Arity == reduced.TypeArguments.Length:
                        AddUse(full.Construct([.. reduced.TypeArguments]), node);
                        break;
                    case { } symbol:
                        AddUse(symbol, node);
                        break;
                }
            }
        }
    }

    private static bool IsQueryKitCall(IMethodSymbol method)
        => method is { IsGenericMethod: true, ContainingAssembly.Name: "QueryKit" } && Calls.Contains(method.Name);

    private void ReadCall(IMethodSymbol method, SimpleNameSyntax node)
    {
        var type = method.TypeArguments[0];
        if (method.Name != "HasConversion")
        {
            _work.Enqueue(new Root(type, node, RootKind.Call));
            ReadDerivedProperties(node, _work.Enqueue);
        }
        else if (type.SpecialType == SpecialType.System_String)
        {
            TextConversions.AddRange(_derived.OfMapping(node).Select(property => (property, (SyntaxNode)node)));
        }
        else if (type.TypeKind is TypeKind.Enum or TypeKind.TypeParameter || type.NullableValue() is not null)
        {
            _work.Enqueue(new Root(type, node, RootKind.Carrier));
        }
    }

    // A use of a member is also a use of the generic types that contain the member.
    private void AddUse(ISymbol symbol, SimpleNameSyntax node)
    {
        for (var used = symbol; used is not null and not INamespaceSymbol; used = used.ContainingType)
        {
            if (used is not (IMethodSymbol { IsGenericMethod: true } or INamedTypeSymbol { IsUnboundGenericType: false } or IMethodSymbol { ContainingType.IsGenericType: true }))
            {
                continue;
            }

            var key = used.OriginalDefinition;
            if (!_uses.TryGetValue(key, out var uses))
            {
                _uses.Add(key, uses = []);
            }

            uses.Add((used, node));
            if (_carriers.TryGetValue(key, out var carriers))
            {
                foreach (var carrier in carriers)
                {
                    Apply(carrier, used, node);
                }
            }
        }
    }

    private void Apply(Carrier carrier, ISymbol use, SyntaxNode site)
    {
        var map = new Dictionary<ITypeParameterSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
        if (Symbols.Match(carrier.Trigger, use, map) && map.Count > 0)
        {
            _work.Enqueue(new Root(carrier.Pattern.With(map, _compilation), site, RootKind.Carrier));
            ReadDerivedProperties(site, _work.Enqueue);
        }
    }

    private void ReadDerivedProperties(SyntaxNode site, Action<Root> add)
    {
        if (_readCalls.Add(site))
        {
            foreach (var type in _derived.OfCall(site))
            {
                add(new Root(type, site, RootKind.Derived));
            }
        }
    }
}
