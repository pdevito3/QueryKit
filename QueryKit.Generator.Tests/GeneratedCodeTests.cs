namespace QueryKit.Generator.Tests;

using Generated;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public class GeneratedCodeTests
{
    [Fact]
    public void uses_no_reflection()
    {
        var app = TestApp.Of("""
            public enum Size { Small }
            public readonly record struct Money(decimal Amount) { public static Money operator +(Money a, Money b) => a; }
            public class Kid { public int Age { get; set; } public Kid(string text) { } }
            public class Db { public static string SoundsLike(string text) => text; }
            public class Row { public Money Price { get; set; } public Size? Size { get; set; } public List<Kid> Kids { get; set; } = []; public Uri? Link { get; set; } public (int, int) Pair { get; set; } public Type? Type { get; set; } }
            """, """
            _ = new List<Row>().ApplyQueryKitFilter("Price.Amount == 1");
            _ = new[] { 1 }.Select(x => new { Id = x, Kid = new { x } }).ApplyQueryKitFilter("Id == 1");
            """).Build();

        app.Reports.Should().BeEmpty();
        var generated = app.Compilation.SyntaxTrees.Where(tree => !tree.FilePath.StartsWith("/app/", StringComparison.Ordinal)).ToArray();
        generated.Should().HaveCountGreaterThan(10);
        generated.SelectMany(tree => Symbols(app.Compilation.GetSemanticModel(tree)))
            .Where(IsReflection)
            .Should().BeEmpty();

        // A row can have a Type, so its properties are allowed.
        static bool IsReflection(ISymbol symbol)
            => symbol.ContainingNamespace?.ToDisplayString().StartsWith("System.Reflection", StringComparison.Ordinal) == true
               || symbol is IMethodSymbol && symbol.ContainingType.ToDisplayString() is "System.Type" or "System.Activator";

        static IEnumerable<ISymbol> Symbols(SemanticModel model)
            => model.SyntaxTree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>().Select(name => model.GetSymbolInfo(name).Symbol).OfType<ISymbol>();
    }

    [Fact]
    public void compiles_for_unusual_names_and_types()
    {
        var lines = TestApp.Of("""
            global using Step = System.Int32;
            global using Numbers = System.String;
            namespace Shop.System { public class Order { public int Id { get; set; } } }
            namespace @class.@event { public class @record { public int @field { get; set; } public int @await { get; set; } public int été { get; set; } } }
            public struct Operators
            {
                public int A;
                public static Operators operator +(in Operators a, in Operators b) => a;
                public static bool operator ==(Operators a, Operators b) => a.A == b.A;
                public static bool operator !=(Operators a, Operators b) => a.A != b.A;
                public static bool operator ==(Operators a, int b) => true;
                public static bool operator !=(Operators a, int b) => false;
                public override bool Equals(object? other) => true;
                public override int GetHashCode() => 1;
            }
            public class Checked
            {
                public static Checked operator checked +(Checked a, Checked b) => a;
                public static Checked operator +(Checked a, Checked b) => b;
                public static Checked operator +(Checked a, Operators b) => a;
            }
            public class Outer<T> where T : struct
            {
                public class Inner<U> where U : class, new()
                {
                    public T A { get; set; }
                    public U B { get; set; } = new();
                    public U[]? D { get; set; }
                    public Deep E;
                    public struct Deep { public T X; }
                }
            }
            public abstract class Shape { public abstract object Tag { get; } }
            public class Circle : Shape { public override string Tag => "c"; }
            public class Kid { public int Id { get; set; } }
            public class Base<T> { public T Item { get; set; } = default!; public int Hidden => 1; }
            public class Child : Base<List<Kid>> { public new int Hidden => 2; }
            [global::System.Runtime.CompilerServices.InlineArray(3)] public struct Buffer { private int _first; }
            public class Row
            {
                public global::Shop.System.Order Order { get; set; } = new();
                public @class.@event.@record Record { get; set; } = new();
                public Operators Operators { get; set; }
                public Checked Checked { get; set; } = new();
                public Outer<int>.Inner<Kid> Inner { get; set; } = new();
                public Circle Circle { get; set; } = new();
                public Child Child { get; set; } = new();
                public Buffer Buffer { get; set; }
                public dynamic? Dynamic { get; set; }
                public List<dynamic>? Dynamics { get; set; }
                public int[,]? Grid { get; set; }
                public int[][,]? Mixed { get; set; }
                public (int A, (string B, int?) C)? Tuple { get; set; }
                public (int, int, int, int, int, int, int, int, int) Long { get; set; }
                public Dictionary<string, List<Kid>> Dictionary { get; set; } = [];
                public Func<int, Kid>? Function { get; set; }
                public nint? Native { get; set; }
                public ValueType? Value { get; set; }
                public ReadOnlyMemory<byte> Memory { get; set; }
                public global::System.Collections.ArrayList? Untyped { get; set; }
                public global::System.Collections.Immutable.ImmutableArray<Kid>? Immutable { get; set; }
                public DateTime?[]? Dates { get; set; }
                public Type? Type { get; set; }
                public global::System.Net.IPAddress? Address { get; set; }
                public int Trimmed { [global::System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("x")] get => 1; }
            }
            """, """
            Row[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("Order.Id == 0");
            Probe.Filter(rows, "Child.Hidden", "==", 2);
            Probe.Filter(rows, "Child.Item", "==", null);
            Probe.Filter(rows, "Circle.Tag", "==", "c");
            Probe.Filter(rows, "Long.Rest.Item2", "==", 0);
            Probe.Filter(rows, "Inner.E.X", "==", 0);
            Probe.Filter(rows, "Operators", "==", new Operators());
            Probe.Filter(rows, "Record.été", "==", 0);
            Probe.Filter(rows, "Record.field", "==", 0);
            Probe.Filter(rows, "Trimmed", "==", 1);
            """).Run();

        lines.Should().OnlyContain(line => line.EndsWith("-> 1")).And.HaveCount(9);
    }

    [Fact]
    public void a_member_that_is_a_native_integer()
        => TestApp.Of("public class Row { public nint Offset { get; set; } = 3; public nuint Size { get; set; } = 3; public nuint? Limit { get; set; } }", """
            Row[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("Size == Size");
            Probe.Filter(rows, "Offset", "==", (nint)3);
            Probe.Filter(rows, "Size", "==", (nuint)3);
            Probe.Filter(rows, "Limit", "==", null);
            """).Run().Should().Equal("Offset == 3 -> 1", "Size == 3 -> 1", "Limit == null -> 1");

    [Fact]
    public void a_built_in_shape_has_each_member_that_its_type_has()
    {
        var framework = CSharpCompilation.Create("Framework", references: TestApp.Framework);
        foreach (var type in BuiltInShapes.Types.Where(type => Nullable.GetUnderlyingType(type) is null))
        {
            var symbol = framework.GetTypeByMetadataName(type.FullName!)!;
            var expected = symbol.GetMembers()
                .Where(member => !member.IsStatic && member.DeclaredAccessibility == Accessibility.Public)
                .Where(member => member is IPropertySymbol { IsIndexer: false } or IFieldSymbol)
                .Select(member => member.Name);

            BuiltInShapes.Find(type)!.Members.Select(member => member.Name).Should().BeEquivalentTo(expected, "{0} has them", type);
        }
    }

    [Fact]
    public void a_file_type_in_the_first_file_does_not_hide_the_operators_of_a_type_with_the_same_name()
        => (TestApp.Of("""
            public class Money { public int V { get; set; } public static Money operator +(Money a, Money b) => new() { V = a.V + b.V }; public static bool operator >(Money a, Money b) => a.V > b.V; public static bool operator <(Money a, Money b) => a.V < b.V; }
            public class Order { public Money Price { get; set; } = new() { V = 1 }; }
            """, """
            Order[] rows = [new()];
            Console.WriteLine(rows.ApplyQueryKitFilter("(Price + Price) > Price").Count());
            """) with { FirstFile = "file class Money { }" }).Run().Should().Equal("1");
}
