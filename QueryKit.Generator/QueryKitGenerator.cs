namespace QueryKit.Generator;

using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

/// <summary>Writes the metadata of each type that the project filters or sorts.</summary>
[Generator]
public sealed class QueryKitGenerator : IIncrementalGenerator
{
    internal const string PlanStep = "Plan";
    internal const string TypeStep = "Type";
    internal const string RegistrationStep = "Registration";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // The names to look for grow while the search runs, so no per-node step can choose the nodes. The search is one step, and
        // its result holds no symbols. An edit that changes no result leaves every output as it is.
        var plans = context.CompilationProvider.Select(static (compilation, cancellation) => Read(compilation, cancellation))
            .WithTrackingName(PlanStep);
        var types = plans.SelectMany(static (plan, _) => plan is null ? [] : plan.Types.Select(type => (plan.Assembly, Type: type)))
            .WithTrackingName(TypeStep);
        context.RegisterImplementationSourceOutput(types, static (output, item) =>
            output.AddSource(item.Type.Id + ".g.cs", SourceText.From(ShapeEmitter.Write(item.Assembly, item.Type), Encoding.UTF8)));

        // The registrations name the types and do not depend on their members.
        var registrations = plans.Select(static (plan, _) => plan is null ? null : RegistrationEmitter.Write(plan)).WithTrackingName(RegistrationStep);
        context.RegisterImplementationSourceOutput(registrations, static (output, text) =>
        {
            if (text is not null)
            {
                output.AddSource("QueryKitShapes.g.cs", SourceText.From(text, Encoding.UTF8));
            }
        });
    }

    /// <summary>False for a version of QueryKit that takes no generated metadata, and for a C# version that cannot compile it.</summary>
    internal static bool IsActive(Compilation compilation)
        => TakesMetadata(compilation) && compilation is CSharpCompilation { LanguageVersion: >= LanguageVersion.CSharp11 };

    internal static bool TakesMetadata(Compilation compilation)
        => compilation.AssemblyName != "QueryKit" && compilation.GetTypeByMetadataName("QueryKit.Generated.QueryKitMetadata") is not null;

    private static Plan? Read(Compilation compilation, CancellationToken cancellation)
    {
        if (!IsActive(compilation))
        {
            return null;
        }

        var discovery = Discovery.Run(compilation, cancellation);
        var types = TypeDescriber.Run(compilation, discovery.Roots, cancellation).Types.Select(type => type.Model);
        var names = new TypeNames(compilation);
        var methods = SoundsLikeTypes.Of(compilation, Discovery.NamedTypes(compilation.Assembly, cancellation), cancellation)
            .Where(method => !method.ContainingType.Variables().Any() && names.Problem(method.ContainingType) is null && names.Problem(method.ReturnType) is null)
            .Select(method => new SoundsLikeModel(names.Of(method.ContainingType), names.Of(method.ReturnType)));
        return new Plan(
            Identifier(compilation.AssemblyName ?? "App"),
            new(types.OrderBy(type => type.Key, StringComparer.Ordinal)),
            new(discovery.Exports.Select(export => export.Id)),
            new(methods.OrderBy(method => method.Context, StringComparer.Ordinal)),
            new(Sources(compilation)));
    }

    // Two assemblies can have the same class name, such as My.App and My_App. C# cannot name either class then.
    private static IEnumerable<string> Sources(Compilation compilation)
        => compilation.SourceModule.ReferencedAssemblySymbols
            .Where(assembly => compilation.GetTypeByMetadataName($"QueryKit.Generated.{Identifier(assembly.Name)}Shapes") is { } shapes && shapes.ContainingAssembly.Is(assembly))
            .Select(assembly => Identifier(assembly.Name))
            .OrderBy(name => name, StringComparer.Ordinal);

    internal static string Identifier(string assembly)
    {
        var name = string.Concat(assembly.Select(c => SyntaxFacts.IsIdentifierPartCharacter(c) ? c : '_'));
        return SyntaxFacts.IsIdentifierStartCharacter(name[0]) ? name : "_" + name;
    }
}
