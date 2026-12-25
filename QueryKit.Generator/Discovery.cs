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
    Derived,

    /// <summary>As <see cref="Carrier"/>, but the filter can get another type: for <c>IHandler&lt;ListQuery&lt;T&gt;, Page&lt;T&gt;&gt;</c>, a use of <c>Page&lt;T&gt;</c>.</summary>
    Mention
}

/// <param name="Site">The use in the source. Null when an attribute of a reference or the signature in <paramref name="In"/> names the type.</param>
internal sealed record Root(ITypeSymbol Type, SyntaxNode? Site, RootKind Kind, IAssemblySymbol? In = null);

/// <summary>A generic member of <paramref name="Trigger"/>'s assembly that <paramref name="Filter"/> filters, and whose users are out of sight.</summary>
internal sealed record Unseen(ISymbol Trigger, IAssemblySymbol Filter, ITypeSymbol Pattern);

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
    private readonly Queue<Root> _mentions = new();
    private readonly Dictionary<ISymbol, List<Carrier>> _carriers = new(SymbolEqualityComparer.Default);
    private readonly Dictionary<ITypeSymbol, IAssemblySymbol> _exporters = new(SymbolEqualityComparer.Default);
    private readonly List<(ITypeSymbol Pattern, ITypeSymbol Type)> _closings = [];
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

    /// <summary>The carriers of anonymous types that another project can use. No id can name such a type.</summary>
    public IEnumerable<Carrier> Unnamable
        => _carriers.Values.SelectMany(carriers => carriers).Where(carrier => _finder.IsForCallers(carrier) && carrier.Pattern.AnonymousTypes().Any());

    /// <summary>Each <c>HasConversion&lt;string&gt;</c>, with the type of its property.</summary>
    public List<(ITypeSymbol Type, SyntaxNode Site)> TextConversions { get; } = [];

    /// <summary>The derived properties whose lambda no source shows, and the calls on <c>dynamic</c> rows.</summary>
    public List<(SyntaxNode Site, bool IsDynamic)> Untyped { get; } = [];

    /// <summary>The types that a reference filters and that hold a type the compiler does not know.</summary>
    public List<Root> Unknown { get; } = [];

    /// <summary>
    /// The interfaces and base types that a filter in another assembly implements, when no use of them is in sight. A method body in a
    /// project without QueryKit can still have one.
    /// </summary>
    public IEnumerable<Unseen> Unseen
    {
        get
        {
            var closed = new HashSet<ITypeSymbol>(_closings.Select(closing => closing.Type).Where(type => !type.Variables().Any()), SymbolEqualityComparer.Default);
            while (_closings.Count(closing => closed.Contains(closing.Type) && closed.Add(closing.Pattern)) > 0)
            {
            }

            return _carriers.Values.SelectMany(carriers => carriers)
                .GroupBy(carrier => carrier.Trigger.OriginalDefinition, SymbolEqualityComparer.Default)
                .Where(uses => !uses.Any(carrier => closed.Contains(carrier.Source)))
                .Select(uses => uses.Select(carrier => new Unseen(uses.Key!, Filter(carrier.Source), carrier.Source))
                    .FirstOrDefault(unseen => !unseen.Filter.Is(unseen.Trigger.ContainingAssembly)))
                .OfType<Unseen>();
        }
    }

    // The assembly whose code filters the type parameters of a pattern.
    private IAssemblySymbol Filter(ITypeSymbol pattern) => _exporters.TryGetValue(pattern, out var exporter) ? exporter : pattern.Variables().First().ContainingAssembly;

    public static Discovery Run(Compilation compilation, CancellationToken cancellation)
    {
        var discovery = new Discovery(compilation, cancellation);
        discovery.Run();
        return discovery;
    }

    private void Run()
    {
        foreach (var type in NamedTypes(_compilation.Assembly, _cancellation))
        {
            _work.Enqueue(type);
        }

        foreach (var (pattern, exporter) in _finder.Imported())
        {
            _exporters[pattern] = exporter;
            _work.Enqueue(new Root(pattern, null, RootKind.Carrier));
        }

        foreach (var name in Calls)
        {
            Read(name);
        }

        // A pattern is read once, so one that a mention gives waits until no stronger use can give it.
        while (_work.Count + _mentions.Count > 0)
        {
            _cancellation.ThrowIfCancellationRequested();
            var next = (_work.Count > 0 ? _work : _mentions).Dequeue();
            if (next.Type.Unknown() is not null)
            {
                Unknown.Add(next);
                continue;
            }

            if (!next.Type.Variables().Any())
            {
                if (!_roots.TryGetValue(next.Type, out var known) || next.Kind < known.Kind)
                {
                    _roots[next.Type] = next;
                }
            }
            else if (next.Type.Depth() <= MaxOpenDepth && _patterns.Add(next.Type))
            {
                foreach (var carrier in _finder.Of(next.Type))
                {
                    Add(next.Kind == RootKind.Mention ? carrier with { IsMention = true } : carrier);
                }
            }
        }
    }

    /// <summary>The types that <c>QueryKitType</c> names in an assembly.</summary>
    public static IEnumerable<Root> NamedTypes(IAssemblySymbol assembly, CancellationToken cancellation)
        => assembly.GetAttributes()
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

        if (key is INamedTypeSymbol { IsExtension: false } type && !type.ContainingAssembly.Is(_compilation.Assembly))
        {
            foreach (var (use, assembly) in SignatureUses.Of(type, _compilation, _cancellation))
            {
                Apply(carrier, use, null, assembly);
            }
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
                switch (LateBound(info, node) ?? info.Symbol ?? info.CandidateSymbols.FirstOrDefault())
                {
                    case IMethodSymbol method when IsQueryKitCall(method) && method.TypeArguments[0].Is(method.OriginalDefinition.TypeParameters[0]):
                        Untyped.Add((node, true));
                        break;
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

    // C# gives no type arguments to a call with a dynamic argument, also when only the filter is dynamic.
    private IMethodSymbol? LateBound(SymbolInfo info, SimpleNameSyntax node)
        => info.CandidateReason == CandidateReason.LateBound && node is not GenericNameSyntax && _derived.RowsOf(node) is { } rows
            ? info.CandidateSymbols.Append(info.Symbol).OfType<IMethodSymbol>().Select(method => method.ReduceExtensionMethod(rows)).FirstOrDefault(method => method is not null)
            : null;

    private static bool IsQueryKitCall(IMethodSymbol method)
        => method is { IsGenericMethod: true, ContainingAssembly.Name: "QueryKit" } && Calls.Contains(method.Name);

    private void ReadCall(IMethodSymbol method, SimpleNameSyntax node)
    {
        var type = method.TypeArguments[0];
        if (method.Name != "HasConversion")
        {
            _work.Enqueue(new Root(type, node, RootKind.Call));
            ReadLambdas(node, method.Name);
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

    private void Apply(Carrier carrier, ISymbol use, SyntaxNode? site, IAssemblySymbol? assembly = null)
    {
        var map = new Dictionary<ITypeParameterSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
        if (Symbols.Match(carrier.Trigger, use, map) && map.Count > 0)
        {
            var type = carrier.Pattern.With(map, _compilation);
            _closings.Add((carrier.Source, type));
            (carrier.IsMention ? _mentions : _work).Enqueue(new Root(type, site, carrier.IsMention ? RootKind.Mention : RootKind.Carrier, assembly));
            if (site is not null)
            {
                ReadLambdas(site, name: null);
            }
        }
    }

    /// <param name="name">The name of the QueryKit method. Null for a call that can pass its lambda on to a derived property.</param>
    private void ReadLambdas(SyntaxNode site, string? name)
    {
        if (!_readCalls.Add(site))
        {
            return;
        }

        var isComplete = true;
        foreach (var type in name is null or "DerivedProperty" ? _derived.OfDerivedProperty(site, out isComplete) : _derived.OfCall(site))
        {
            _work.Enqueue(new Root(type, site, RootKind.Derived));
        }

        if (name is not null && !isComplete)
        {
            Untyped.Add((site, false));
        }
    }
}
