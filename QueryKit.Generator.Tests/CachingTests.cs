namespace QueryKit.Generator.Tests;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>An edit runs only the steps that it can change (section 3.4 of the design).</summary>
public class CachingTests
{
    private const string Search = "public static class Ext { extension<T>(IEnumerable<T> rows) where T : class { public int Search() => rows.ApplyQueryKitFilter(\"Id == 1\").Count(); } }";

    private static readonly CSharpParseOptions Parse = new(LanguageVersion.CSharp14);

    [Fact]
    public void an_unrelated_edit_leaves_every_output_cached()
    {
        var app = Start();

        var steps = app.Edit("Other.cs", "public class Other { public int Run() => 2; }");

        steps.Types.Should().HaveCountGreaterThan(3).And.AllBeEquivalentTo(IncrementalStepRunReason.Cached);
        steps.Registration.Should().Equal(IncrementalStepRunReason.Cached);
        steps.Outputs.Should().NotBeEmpty().And.AllBeEquivalentTo(IncrementalStepRunReason.Cached);
    }

    [Fact]
    public void a_new_member_writes_the_file_of_its_type_again_and_no_other()
    {
        var app = Start();

        var steps = app.Edit("Order.cs", "public class Order { public int Id { get; set; } public int Extra { get; set; } }");

        steps.Types.Count(reason => reason == IncrementalStepRunReason.Modified).Should().Be(1);
        steps.Outputs.Count(reason => reason == IncrementalStepRunReason.Modified).Should().Be(1);
        steps.Registration.Should().Equal(IncrementalStepRunReason.Unchanged);
        steps.Text.Should().Contain("Extra");
    }

    [Fact]
    public void a_new_call_adds_the_file_of_its_type()
    {
        var app = Start();

        var steps = app.Edit("Other.cs", "public class New { public int Id { get; set; } } public class Other { public int Run() => new List<New>().Search(); }");

        steps.Outputs.Count(reason => reason == IncrementalStepRunReason.New).Should().Be(1);
        steps.Registration.Should().Equal(IncrementalStepRunReason.Modified);
        steps.Text.Should().Contain("Register<global::New>");
    }

    private static Session Start() => new(new()
    {
        ["Usings.cs"] = "global using System; global using System.Collections.Generic; global using System.Linq; global using System.Linq.Expressions; global using QueryKit; global using QueryKit.Configuration;",
        ["Ext.cs"] = Search,
        ["Order.cs"] = "public class Order { public int Id { get; set; } }",
        ["Person.cs"] = "public enum Size { Small } public class Kid { public int Age { get; set; } } public class Person { public List<Kid> Kids { get; set; } = []; }",
        ["Calls.cs"] = """
            public static class Calls
            {
                public static object[] Run() =>
                [
                    new List<Order>().Search(), new[] { 1 }.Select(x => new { Id = x }).Search(),
                    new QueryKitConfiguration(config => config.DerivedProperty<Person>(x => x.Kids.Count > 1 ? Size.Small : Size.Small))
                ];
            }
            """,
        ["Other.cs"] = "public class Other { public int Run() => 1; }"
    });

    private sealed class Session
    {
        private Compilation _compilation;
        private GeneratorDriver _driver;

        public Session(Dictionary<string, string> files)
        {
            _compilation = CSharpCompilation.Create("App", files.Select(file => CSharpSyntaxTree.ParseText(file.Value, Parse, file.Key)), TestApp.Framework,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            _compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
            _driver = CSharpGeneratorDriver.Create(
                [new QueryKitGenerator().AsSourceGenerator()], parseOptions: Parse,
                driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true))
                .RunGenerators(_compilation);
        }

        public Steps Edit(string file, string source)
        {
            var tree = _compilation.SyntaxTrees.Single(tree => tree.FilePath == file);
            _compilation = _compilation.ReplaceSyntaxTree(tree, CSharpSyntaxTree.ParseText(source, Parse, file));
            _driver = _driver.RunGenerators(_compilation);
            var result = _driver.GetRunResult().Results.Single();
            return new Steps(
                Reasons(result.TrackedSteps, QueryKitGenerator.TypeStep), Reasons(result.TrackedSteps, QueryKitGenerator.RegistrationStep),
                [.. result.TrackedOutputSteps.Values.SelectMany(runs => runs).SelectMany(run => run.Outputs).Select(output => output.Reason)],
                string.Concat(result.GeneratedSources.Select(generated => generated.SourceText)));
        }

        private static IncrementalStepRunReason[] Reasons(IReadOnlyDictionary<string, System.Collections.Immutable.ImmutableArray<IncrementalGeneratorRunStep>> steps, string name)
            => [.. steps[name].SelectMany(run => run.Outputs).Select(output => output.Reason)];
    }

    private sealed record Steps(IncrementalStepRunReason[] Types, IncrementalStepRunReason[] Registration, IncrementalStepRunReason[] Outputs, string Text);
}
