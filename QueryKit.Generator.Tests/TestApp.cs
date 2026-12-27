namespace QueryKit.Generator.Tests;

using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

/// <summary>One project of a consumer: its source, and the projects that it references.</summary>
internal sealed record TestApp(string Source)
{
    public const string File = "/app/App.cs";

    private const string Usings = """
        global using System;
        global using System.Collections.Generic;
        global using System.Linq;
        global using System.Linq.Expressions;
        global using QueryKit;
        global using QueryKit.Configuration;
        global using QueryKit.Generator.Tests;
        """;

    private static readonly string Folder = AppContext.BaseDirectory;

    public static readonly ImmutableArray<MetadataReference> Framework =
    [
        .. System.IO.File.ReadLines(Path.Combine(Folder, "references.txt")).Append(Path.Combine(Folder, "QueryKit.Generator.Tests.dll"))
            .Select(path => MetadataReference.CreateFromFile(path))
    ];

    /// <summary>An app with these types, whose Main method has these statements.</summary>
    public static TestApp Of(string types, string main) => new($"{types}\nstatic class App\n{{\nstatic void Main()\n{{\n{main}\n}}\n}}");

    public string Name { get; init; } = "App";

    public ImmutableArray<BuiltApp> References { get; init; } = [];

    /// <summary>Source that another generator adds, such as the code of a Razor component.</summary>
    public string? Generated { get; init; }

    /// <summary>Source of a file that the compiler gets before the others.</summary>
    public string FirstFile { get; init; } = "";

    public bool RunsGenerator { get; init; } = true;

    public LanguageVersion Language { get; init; } = LanguageVersion.CSharp14;

    public string Version { get; init; } = "1.0.0.0";

    /// <summary>Compiles the project with every warning as an error, and then runs the analyzer.</summary>
    public BuiltApp Build()
    {
        var parse = new CSharpParseOptions(Language);
        var isExecutable = Source.Contains("static void Main", StringComparison.Ordinal);
        var usings = Language >= LanguageVersion.CSharp10 ? Usings : "";
        Compilation compilation = CSharpCompilation.Create(
            Name,
            [
                Parse(FirstFile, "/app/First.cs"),
                Parse(usings + $"[assembly: System.Reflection.AssemblyVersion(\"{Version}\")]", "/app/Usings.cs"),
                Parse(Source, File)
            ],
            [.. Framework, .. References.SelectMany(reference => reference.Aliases.IsEmpty ? [reference.Reference]
                // As MSBuild does it, each alias is a reference of its own, and "global" is a reference with no alias.
                : reference.Aliases.Select(alias => reference.Reference.WithAliases(alias == "global" ? [] : [alias])))],
            new CSharpCompilationOptions(
                isExecutable ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable,
                generalDiagnosticOption: ReportDiagnostic.Error,
                // The .NET SDK turns off these two for every project.
                specificDiagnosticOptions: [new("CS1701", ReportDiagnostic.Suppress), new("CS1702", ReportDiagnostic.Suppress)],
                warningLevel: 9999));
        ImmutableArray<Diagnostic> reports = [];
        if (RunsGenerator)
        {
            ISourceGenerator[] generators = [new QueryKitGenerator().AsSourceGenerator(), .. Generated is null ? [] : new[] { new OtherGenerator(Generated).AsSourceGenerator() }];
            CSharpGeneratorDriver.Create(generators, parseOptions: parse).RunGeneratorsAndUpdateCompilation(compilation, out compilation, out reports);
            reports = reports.AddRange(compilation.WithAnalyzers([new QueryKitAnalyzer()]).GetAnalyzerDiagnosticsAsync().GetAwaiter().GetResult());
        }

        var output = new MemoryStream();
        var emitted = compilation.Emit(output);
        reports = reports.AddRange(emitted.Diagnostics.Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        return new BuiltApp(Name, output.ToArray(), reports, References, compilation);

        SyntaxTree Parse(string text, string path) => CSharpSyntaxTree.ParseText(SourceText.From(text, System.Text.Encoding.UTF8), parse, path);
    }

    /// <summary>Builds the project, checks that nothing is reported, and returns the lines that it prints.</summary>
    public string[] Run()
    {
        var app = Build();
        Assert.True(app.Reports.IsEmpty, string.Join("\n", app.Reports));
        return app.Run();
    }

    private sealed class OtherGenerator(string source) : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context)
            => context.RegisterSourceOutput(context.CompilationProvider, (output, _) => output.AddSource("Other.g.cs", source));
    }
}

internal sealed record BuiltApp(
    string Name, byte[] Image, ImmutableArray<Diagnostic> Reports, ImmutableArray<BuiltApp> References, Compilation Compilation)
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    /// <summary>The extern aliases that a project gives to its reference to this one.</summary>
    public ImmutableArray<string> Aliases { get; init; } = [];

    public MetadataReference Reference { get; } = Image.Length == 0 ? null! : MetadataReference.CreateFromImage(Image);

    /// <summary>The reports as "QK001 App.cs(3): Hidden", with the text that the report underlines.</summary>
    public IEnumerable<string> Places => Reports.Select(report =>
    {
        var span = report.Location.GetLineSpan();
        return report.Location.SourceTree is { } tree
            ? $"{report.Id} {Path.GetFileName(span.Path)}({span.StartLinePosition.Line + 1}): {tree.GetText().ToString(report.Location.SourceSpan)}"
            : report.Id;
    });

    /// <summary>Runs the app in its own process, as a user does. <paramref name="with"/> replaces the references that it was built with.</summary>
    public string[] Run(params BuiltApp[] with)
    {
        Assert.NotEmpty(Image);
        var folder = Directory.CreateTempSubdirectory("querykit-");
        try
        {
            foreach (var app in References.SelectMany(All).Concat(with).Append(this))
            {
                File.WriteAllBytes(Path.Combine(folder.FullName, app.Name + ".dll"), app.Image);
            }

            foreach (var library in (string[])["QueryKit.dll", "QueryKit.Generator.Tests.dll"])
            {
                File.Copy(Path.Combine(AppContext.BaseDirectory, library), Path.Combine(folder.FullName, library));
            }

            var version = Environment.Version.ToString(2);
            File.WriteAllText(Path.Combine(folder.FullName, Name + ".runtimeconfig.json"),
                $$"""{"runtimeOptions":{"tfm":"net{{version}}","framework":{"name":"Microsoft.NETCore.App","version":"{{version}}.0"} } }""");
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet", [Path.Combine(folder.FullName, Name + ".dll")])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = Process.Start(start)!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(Limit))
            {
                process.Kill();
            }

            Assert.True(process.ExitCode == 0, string.Create(CultureInfo.InvariantCulture, $"exit code {process.ExitCode}\n{output}\n{errors.Result}"));
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static IEnumerable<BuiltApp> All(BuiltApp app) => app.References.SelectMany(All).Append(app);
}
