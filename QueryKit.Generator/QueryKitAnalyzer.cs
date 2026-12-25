namespace QueryKit.Generator;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Reports what the generator cannot serve. It runs the same search on the finished compilation, where the output of every
/// generator is present, and compares the result with the shapes that the project and its references have.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class QueryKitAnalyzer : DiagnosticAnalyzer
{
    private const string ShapeAttribute = "QueryKit.Generated.QueryKitShapeAttribute";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
    [
        Diagnostics.PrivateType, Diagnostics.NoTextConstructor, Diagnostics.TooDeep, Diagnostics.SkippedMember, Diagnostics.UnusableSoundsLike,
        Diagnostics.OldLanguage, Diagnostics.NoShape, Diagnostics.MaybeNoShape, Diagnostics.MissingMember, Diagnostics.MaybePrivateType,
        Diagnostics.LostMember, Diagnostics.UnknownType, Diagnostics.UnseenUse, Diagnostics.NoGenerator
    ];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationAction(static context => new Check(context).Run());
    }

    private sealed class Check(CompilationAnalysisContext context)
    {
        private readonly Compilation _compilation = context.Compilation;
        private readonly TypeNames _names = new(context.Compilation);

        public void Run()
        {
            if (!QueryKitGenerator.TakesMetadata(_compilation))
            {
                return;
            }

            var discovery = Discovery.Run(_compilation, context.CancellationToken);
            var roots = discovery.Roots.ToArray();
            if (!QueryKitGenerator.IsActive(_compilation))
            {
                if (roots.Length > 0)
                {
                    Report(Diagnostics.OldLanguage, roots[0].Site);
                }

                return;
            }

            var walk = TypeDescriber.Run(_compilation, roots, context.CancellationToken);
            var imported = Shapes(_compilation.SourceModule.ReferencedAssemblySymbols);
            var shapes = Shapes(_compilation.SourceModule.ReferencedAssemblySymbols.Add(_compilation.Assembly));
            ReportTypes(roots, walk, shapes);
            ReportMembers(walk, imported);
            ReportUnseenTypes(discovery, imported);
            ReportConversions(discovery);
            ReportSoundsLike();

            // An editor does not run the generator while the user types, and then every shape is absent.
            var exported = Carriers.Ids(_compilation.Assembly).ToArray();
            if (exported.Contains(""))
            {
                ReportMissingShapes(roots, shapes);
                ReportMissingMembers(walk, shapes);
                ReportMissingCarriers(discovery, exported);
            }
        }

        private void ReportTypes(Root[] roots, TypeDescriber walk, Dictionary<string, HashSet<string>> shapes)
        {
            foreach (var root in roots)
            {
                // A library can hold the shape of its own private type
                if (_names.Problem(root.Type) is { } problem && !shapes.ContainsKey(_names.Key(root.Type)))
                {
                    if (root.Kind != RootKind.Call && problem.IsHidden)
                    {
                        Report(Diagnostics.MaybeNoShape, root, User(root), _names.Key(root.Type), "generated code cannot name it: it is " + problem.Reason, problem.Fix);
                    }
                    else
                    {
                        Report(root.Kind == RootKind.Call ? Diagnostics.PrivateType : Diagnostics.MaybePrivateType, root, _names.Key(root.Type), problem.Reason, problem.Fix);
                    }
                }
            }

            foreach (var (type, root) in walk.TooDeep)
            {
                Report(Diagnostics.TooDeep, root, _names.Key(root.Type), _names.Key(type));
            }
        }

        // The build of a reference that has a shape of the type also made these reports.
        private void ReportMembers(TypeDescriber walk, Dictionary<string, HashSet<string>> imported)
        {
            foreach (var (member, type, root, reason, fix) in walk.Skipped.Where(skipped => !imported.ContainsKey(_names.Key(skipped.Of))))
            {
                if (fix is null)
                {
                    Report(Diagnostics.SkippedMember, member, $"{member.ContainingType.Name}.{member.Name}", reason);
                }
                else
                {
                    var name = member is ITypeSymbol ? $"the members that '{member.Name}' inherits" : $"'{member.ContainingType.Name}.{member.Name}'";
                    var location = member.Locations.FirstOrDefault(location => location.IsInSource) ?? root.Site?.GetLocation();
                    ReportAt(Diagnostics.LostMember, location, Level(Diagnostics.LostMember, root), name, reason, fix);
                }
            }
        }

        private void ReportUnseenTypes(Discovery discovery, Dictionary<string, HashSet<string>> imported)
        {
            foreach (var root in discovery.Unknown)
            {
                if (TypeProblem.OfUnknown(root.Type) is { } problem && !imported.ContainsKey(_names.Key(root.Type)))
                {
                    Report(Diagnostics.MaybeNoShape, root, User(root), root.Type.ToDisplayString(), "it is " + problem.Reason, problem.Fix);
                }
            }

            foreach (var (site, isDynamic) in discovery.Untyped)
            {
                Report(Diagnostics.UnknownType, site, isDynamic
                    ? ["the type of dynamic rows", "Cast the rows to a list or a query of their type, or add a QueryKitType attribute for the type."]
                    : ["the lambda of this derived property", "Write the lambda in this project, or add a QueryKitType attribute for the type that it returns."]);
            }

            foreach (var assembly in _compilation.SourceModule.ReferencedAssemblySymbols.Where(Carriers.LacksGenerator))
            {
                Report(Diagnostics.NoGenerator, site: null, assembly.Name);
            }

            // A library has callers that can hold the missing use.
            if (_compilation.Options.OutputKind == OutputKind.DynamicallyLinkedLibrary)
            {
                foreach (var (trigger, pattern, _) in discovery.Unnamable)
                {
                    Report(Diagnostics.MaybeNoShape, trigger, $"A project that uses '{trigger.Name}'", pattern.ToDisplayString(),
                        "it cannot see an anonymous type of this project", "Use a record or a class in place of the anonymous type.");
                }

                return;
            }

            var named = _compilation.SourceModule.ReferencedAssemblySymbols.Add(_compilation.Assembly)
                .SelectMany(assembly => Discovery.NamedTypes(assembly, context.CancellationToken)).Select(root => root.Type).ToArray();
            foreach (var (trigger, filter, pattern) in discovery.Unseen)
            {
                if (!named.Any(type => Symbols.Match(pattern, type, new(SymbolEqualityComparer.Default))))
                {
                    var owner = pattern.Variables().First().ContainingSymbol;
                    context.ReportDiagnostic(Diagnostic.Create(Diagnostics.UnseenUse,
                        owner.Locations.FirstOrDefault(location => location.IsInSource) ?? Location.None, filter.Name, trigger.ToDisplayString()));
                }
            }
        }

        private static string User(Root root) => root.In is { } assembly ? $"The assembly '{assembly.Name}'" : "This use";

        private void ReportConversions(Discovery discovery)
        {
            foreach (var (type, site) in discovery.TextConversions)
            {
                if ((type.NullableValue() ?? type) is INamedTypeSymbol { TypeKind: not TypeKind.Enum } value
                    && !ValueKindFinder.IsBuiltIn(value) && TypeDescriber.TextProblem(value) is { } problem)
                {
                    Report(Diagnostics.NoTextConstructor, site, _names.Key(value), problem.Reason, problem.Fix);
                }
            }
        }

        private void ReportSoundsLike()
        {
            var named = Discovery.NamedTypes(_compilation.Assembly, context.CancellationToken).ToArray();
            foreach (var method in SoundsLikeTypes.Of(_compilation, named, context.CancellationToken))
            {
                var type = method.ContainingType;
                if (SoundsLikeTypes.Problem(method, _names) is { } problem)
                {
                    Report(Diagnostics.UnusableSoundsLike, method, type.Name, problem.Reason, problem.Fix);
                    if (problem.LacksReference)
                    {
                        ReportAt(Diagnostics.UnusableSoundsLike, location: null, DiagnosticSeverity.Info, type.Name, problem.Reason, problem.Fix);
                    }
                }
                else if (type.Variables().Any() && !named.Any(root => root.Type.OriginalDefinition.Is(type)))
                {
                    Report(Diagnostics.UnusableSoundsLike, method, type.Name, "generic",
                        "Name the closed type that DbContextType has, for example [assembly: QueryKit.QueryKitType(typeof(" + type.Name + "<int>))].");
                }
            }
        }

        private void ReportMissingShapes(Root[] roots, Dictionary<string, HashSet<string>> shapes)
        {
            foreach (var root in roots)
            {
                if (TypeDescriber.NeedsShape(root.Type) && _names.Problem(root.Type) is null && !shapes.ContainsKey(_names.Key(root.Type)))
                {
                    var fix = root.Type.AnonymousTypes().Any() ? "The type is anonymous, so no attribute can name it. Move the call to a .cs file."
                        : IsGenerated(root.Type) ? "Another generator also declares the type. Move the type to a project that this one references."
                        : $"Add this line to a .cs file: [assembly: QueryKit.QueryKitType(typeof({_names.Of(root.Type)}))]";
                    if (root.Kind == RootKind.Call)
                    {
                        Report(Diagnostics.NoShape, root.Site, _names.Key(root.Type), fix);
                    }
                    else
                    {
                        Report(Diagnostics.MaybeNoShape, root, User(root), _names.Key(root.Type), Diagnostics.CannotSee, fix);
                    }
                }
            }
        }

        private void ReportMissingMembers(TypeDescriber walk, Dictionary<string, HashSet<string>> shapes)
        {
            foreach (var (type, root, model) in walk.Types)
            {
                if (shapes.TryGetValue(model.Key, out var known) && !type.IsAnonymousType
                    && model.Members.Select(member => member.Name).Where(name => !known.Contains(name)).ToArray() is { Length: > 0 } missing
                    && type.Locations.FirstOrDefault(location => location.IsInSource) is { } location)
                {
                    ReportAt(Diagnostics.MissingMember, location, Level(Diagnostics.MissingMember, root), "'" + string.Join("', '", missing) + "'", model.Key);
                }
            }
        }

        // An app has no callers that need to know its carriers.
        private void ReportMissingCarriers(Discovery discovery, string[] exported)
        {
            foreach (var (id, trigger) in _compilation.Options.OutputKind == OutputKind.DynamicallyLinkedLibrary ? discovery.Exports : [])
            {
                if (!exported.Contains(id))
                {
                    Report(Diagnostics.MaybeNoShape, trigger, "This use", trigger.Name, Diagnostics.CannotSee,
                        "A project that references this one gets no metadata for the types that it uses here. Add this line to a .cs file: "
                        + $"[assembly: QueryKit.Generated.QueryKitCarrier({ShapeEmitter.Literal(id)})]");
                }
            }
        }

        private Dictionary<string, HashSet<string>> Shapes(IEnumerable<IAssemblySymbol> assemblies)
        {
            var shapes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var attribute in assemblies.SelectMany(assembly => assembly.GetAttributes()))
            {
                if (attribute.ConstructorArguments.Length == 2 && attribute.AttributeClass?.ToDisplayString() == ShapeAttribute
                    && attribute.ConstructorArguments[0].Value is string type && attribute.ConstructorArguments[1].Value is string members)
                {
                    if (!shapes.TryGetValue(type, out var known))
                    {
                        shapes.Add(type, known = new HashSet<string>(StringComparer.Ordinal));
                    }

                    known.UnionWith(members.Split(','));
                }
            }

            return shapes;
        }

        private static bool IsGenerated(ITypeSymbol type)
            => type.DeclaringSyntaxReferences.Length > 0 && type.DeclaringSyntaxReferences.All(reference =>
                reference.SyntaxTree.FilePath.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
                || reference.SyntaxTree.FilePath.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase)
                || reference.SyntaxTree.GetText().ToString(new(0, Math.Min(500, reference.SyntaxTree.Length))).Contains("<auto-generated"));

        // A symbol of a reference has no place in the source, and its author sees the report.
        private void Report(DiagnosticDescriptor diagnostic, ISymbol symbol, params object[] arguments)
        {
            if (symbol.Locations.FirstOrDefault(location => location.IsInSource) is { } location)
            {
                context.ReportDiagnostic(Diagnostic.Create(diagnostic, location, arguments));
            }
        }

        private void Report(DiagnosticDescriptor diagnostic, SyntaxNode? site, params object[] arguments)
            => ReportAt(diagnostic, site?.GetLocation(), diagnostic.DefaultSeverity, arguments);

        private void Report(DiagnosticDescriptor diagnostic, Root root, params object[] arguments)
            => ReportAt(diagnostic, root.Site?.GetLocation(), Level(diagnostic, root), arguments);

        // A build with warnings as errors must accept a case that can be correct.
        private static DiagnosticSeverity Level(DiagnosticDescriptor diagnostic, Root root)
            => root.Kind == RootKind.Mention ? DiagnosticSeverity.Info : diagnostic.DefaultSeverity;

        private void ReportAt(DiagnosticDescriptor diagnostic, Location? location, DiagnosticSeverity level, params object[] arguments)
            => context.ReportDiagnostic(Diagnostic.Create(
                diagnostic, location ?? Location.None, level, additionalLocations: null, properties: null, arguments));
    }
}
