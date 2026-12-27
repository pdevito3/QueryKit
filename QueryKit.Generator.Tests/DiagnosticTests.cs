namespace QueryKit.Generator.Tests;

using Microsoft.CodeAnalysis.CSharp;

/// <summary>What the analyzer reports, and where (section 3.7 of the design).</summary>
public class DiagnosticTests
{
    private const string Search = """public static class Ext { public static int Search<T>(this IEnumerable<T> rows) where T : class => rows.ApplyQueryKitFilter("Id == 1").Count(); }""";

    [Theory]
    [InlineData("private class Hidden { public int Id { get; set; } }", "new List<Hidden>()", "'App.Hidden', because generated code cannot name it: it is private")]
    [InlineData("private class Outer { public class Hidden { public int Id { get; set; } } }", "new List<Outer.Hidden>()", "'App.Outer.Hidden', because generated code cannot name it: it is nested in a type that is private")]
    [InlineData("protected class Hidden { public int Id { get; set; } }", "new List<Hidden>()", "'App.Hidden', because generated code cannot name it: it is protected")]
    [InlineData("} file class Hidden { public int Id { get; set; }", "new List<Hidden>()", "'Hidden', because generated code cannot name it: it is a file type")]
    [InlineData("private class Hidden { public int Id { get; set; } } public class Row<T>;", "new List<Row<Hidden>>()", "'App.Row<App.Hidden>', because generated code cannot name it: it is private")]
    [InlineData("private class Hidden { public int Id { get; set; } }", "new[] { 1 }.Select(x => new { Kid = new Hidden() })", "'new { App.Hidden Kid; }', because generated code cannot name it: it is private")]
    public void QK001_a_call_names_a_type_that_generated_code_cannot_name(string type, string rows, string message)
    {
        var app = new TestApp($$"""
            class App
            {
            static void Main() { _ = {{rows}}
                .ApplyQueryKitFilter("Id == 1"); }
            {{type}}
            }
            """).Build();

        app.Places.Should().Equal("QK001 App.cs(4): ApplyQueryKitFilter");
        app.Reports[0].GetMessage(null).Should().Contain(message);
    }

    [Fact]
    public void QK002_no_constructor_can_make_the_value_of_a_filter()
    {
        var app = TestApp.Of("""
            public class Plain { public int Id { get; set; } }
            public class Email(string value) { public string Value => value; }
            public struct Code { public Code(int value) => Value = value; public int Value; }
            public class Named { public Named(string name) => Name = name; public required string Name { get; set; } }
            public enum Size { Small }
            public class Row
            {
                public Plain Plain { get; set; } = new(); public Email Email { get; set; } = new(""); public Code? Code { get; set; }
                public Named? Named { get; set; } public Size Size { get; set; } public int Id { get; set; } public DateTime? Made { get; set; }
            }
            """, """
            _ = new QueryKitConfiguration(config =>
            {
                config.Property<Row>(x => x.Plain).HasConversion<string>();
                config.Property<Row>(x => x.Email).HasConversion<string>();
                config.Property<Row>(x => x.Code!).HasQueryName("code")
                    .HasConversion<string>();
                config.Property<Row>(x => x.Named!).HasConversion<string>();
                config.Property<Row>(x => x.Size).HasConversion<string>();
                config.Property<Row>(x => x.Id).HasConversion<string>();
                config.Property<Row>(x => x.Made!).HasConversion<string>();
            });
            """).Build();

        app.Places.Should().Equal("QK002 App.cs(17): HasConversion<string>", "QK002 App.cs(20): HasConversion<string>", "QK002 App.cs(21): HasConversion<string>");
        app.Reports.Select(report => report.GetMessage(null)).Should().SatisfyRespectively(
            plain => plain.Should().Contain("'Plain'"), code => code.Should().Contain("'Code'"), named => named.Should().Contain("'Named'"));
    }

    [Fact]
    public void QK003_a_type_that_grows_without_end()
    {
        var app = TestApp.Of("public class Grow<T> { public int Id { get; set; } = 1; public Grow<Grow<T>>? Next { get; set; } }", """
            Grow<int>[] rows = [new() { Next = new() { Next = new() { Next = new() { Next = new() { Next = new() } } } } }];
            _ = rows.ApplyQueryKitFilter("Id == 1");
            Probe.Filter(rows, "Next.Next.Next.Next.Next.Id", "==", 1);
            """).Build();

        app.Places.Should().Equal("QK003 App.cs(7): ApplyQueryKitFilter");
        app.Run().Should().Equal("Next.Next.Next.Next.Next.Id == 1 -> 1");
    }

    [Fact]
    public void QK004_a_member_that_the_shape_leaves_out()
    {
        var app = TestApp.Of("""
            public class Row
            {
                public int Id { get; set; }
                public int Secret { private get; set; }
                public ref int Reference => ref _id;
                public ReadOnlySpan<char> Text => "";
                internal int Internal { get; set; }
                private int _id;
            }
            """, """_ = new List<Row>().ApplyQueryKitFilter("Id == 1");""").Build();

        app.Places.Should().Equal("QK004 App.cs(4): Secret", "QK004 App.cs(5): Reference", "QK004 App.cs(6): Text");
        app.Reports.Select(report => report.Severity).Should().AllBeEquivalentTo(Microsoft.CodeAnalysis.DiagnosticSeverity.Info);
    }

    [Theory]
    [InlineData("public System.Reflection.MethodInfo? Member { get; set; }", "its type is a reflection type. ")]
    [InlineData("public INumber<int>? Member { get; set; }", "its type is an interface with a static abstract member, and C# allows no such type argument. ")]
    public void QK011_a_member_whose_type_generated_code_cannot_use(string member, string reason)
    {
        var app = TestApp.Of($$"""
            public class Row { public int Id { get; set; } {{member}} }
            public interface INumber<T> { static abstract T Zero { get; } }
            """, """_ = new List<Row>().ApplyQueryKitFilter("Id == 1");""").Build();

        app.Places.Should().Equal("QK011 App.cs(1): Member");
        app.Reports[0].GetMessage(null).Should().StartWith("A filter cannot find 'Row.Member', because " + reason);
    }

    [Fact]
    public void QK011_a_collection_whose_item_type_generated_code_cannot_name()
    {
        var app = TestApp.Of("""
            public class Order { public int Id { get; set; } = 1; public History Log { get; set; } = new(); public Inner Inner { get; set; } }
            public struct Inner { public int Id => 2; public History Log => new(); }
            public class History : IEnumerable<History.Entry>
            {
                public int Id => 3;
                private class Entry;
                IEnumerator<Entry> IEnumerable<Entry>.GetEnumerator() => throw new NotImplementedException();
                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => throw new NotImplementedException();
            }
            """, """
            Console.WriteLine(new[] { new Order() }.ApplyQueryKitFilter("Id == 1 && Inner.Id == 2").Count());
            Console.WriteLine(new[] { new History() }.ApplyQueryKitFilter("Id == 3").Count());
            Console.WriteLine(new[] { new { Log = new History(), Id = 4 } }.ApplyQueryKitFilter("Id == 4").Count());
            """).Build();

        app.Places.Should().Equal("QK011 App.cs(1): Log", "QK011 App.cs(16): Log", "QK011 App.cs(2): Log");
        app.Reports[0].GetMessage(null).Should().Be("A filter cannot find 'Order.Log', because its item type is private. Make it internal or public.");
        app.Run().Should().Equal("1", "1", "1");
    }

    [Fact]
    public void QK005_a_SoundsLike_method_that_generated_code_cannot_call()
    {
        var app = TestApp.Of("""
            [assembly: QueryKitType(typeof(Closed<int>))]
            public class Outer { private class Hidden { public static string SoundsLike(string text) => text; } }
            public class Closed<T> { public static string SoundsLike(string text) => text; }
            public class Open<T> { public static string SoundsLike(string text) => text; }
            public class Row { public int Id { get; set; } }
            """, """_ = new List<Row>().ApplyQueryKitFilter("Id == 1");""").Build();

        app.Places.Should().Equal("QK005 App.cs(2): SoundsLike", "QK005 App.cs(4): SoundsLike");
        app.Reports[0].GetMessage(null).Should().Contain("the type is private").And.Contain("Make it internal or public");
        app.Reports[1].GetMessage(null).Should().Contain("[assembly: QueryKit.QueryKitType(typeof(Open<int>))]");
    }

    [Fact]
    public void QK006_the_language_version_is_too_old()
    {
        const string code = """
            using System.Collections.Generic; using QueryKit;
            public class Row { public int Id { get; set; } }
            """;
        TestApp Old(string main) => TestApp.Of(code, main) with { Language = LanguageVersion.CSharp10 };

        Old("""_ = new List<Row>().ApplyQueryKitFilter("Id == 1");""").Build().Places.Should().Equal("QK006 App.cs(7): ApplyQueryKitFilter");
        Old("_ = new List<Row>();").Build().Reports.Should().BeEmpty();
    }

    [Fact]
    public void QK007_a_call_that_another_generator_made()
    {
        const string types = "namespace Shop { public class Order { public int Id { get; set; } = 1; } }";
        const string call = """public static class Made { public static int Run() => new List<Shop.Order> { new() }.ApplyQueryKitFilter("Id == 1").Count(); }""";
        var app = (TestApp.Of(types, "Made.Run();") with { Generated = call }).Build();

        app.Places.Should().Equal("QK007 Other.g.cs(1): ApplyQueryKitFilter");
        const string line = "[assembly: QueryKit.QueryKitType(typeof(global::Shop.Order))]";
        app.Reports[0].GetMessage(null).Should().Contain(line);

        var repaired = TestApp.Of(line + types, "Console.WriteLine(Made.Run()); Probe.Members<Shop.Order>();") with { Generated = call };
        repaired.Run().Should().Equal("1", "members of Order -> Id");
    }

    [Fact]
    public void QK007_gives_another_fix_when_no_attribute_can_name_the_type()
    {
        var app = (TestApp.Of("", "Made.Run();") with
        {
            Generated = """
                public class Order { public int Id { get; set; } = 1; }
                public static class Made
                {
                    public static void Run()
                    {
                        _ = new List<Order>().ApplyQueryKitFilter("Id == 1");
                        _ = new[] { 1 }.Select(x => new { Id = x }).ApplyQueryKitFilter("Id == 1");
                    }
                }
                """
        }).Build();

        app.Places.Should().Equal("QK007 Other.g.cs(6): ApplyQueryKitFilter", "QK007 Other.g.cs(7): ApplyQueryKitFilter");
        app.Reports[0].GetMessage(null).Should().Contain("Move the type to a project that this one references");
        app.Reports[1].GetMessage(null).Should().Contain("Move the call to a .cs file");
    }

    [Fact]
    public void QK008_a_carrier_that_another_generator_uses()
    {
        var app = (TestApp.Of(Search + "public class Order { public int Id { get; set; } = 1; }", "Made.Run();") with
        {
            Generated = "public static class Made { public static int Run() => new List<Order> { new() }.Search(); }"
        }).Build();

        app.Places.Should().Equal("QK008 Other.g.cs(1): Search");
        app.Reports[0].GetMessage(null).Should().Contain("[assembly: QueryKit.QueryKitType(typeof(global::Order))]");
    }

    [Fact]
    public void QK008_a_library_whose_own_carrier_another_generator_made()
    {
        const string carrier = """public class Grid<TRow> where TRow : class { public int Run(List<TRow> rows) => rows.ApplyQueryKitFilter("Id == 1").Count(); }""";
        var library = (new TestApp("public class Other;") { Name = "Lib", Generated = carrier }).Build();

        library.Places.Should().Equal("QK008 Other.g.cs(1): Grid");
        const string line = "[assembly: QueryKit.Generated.QueryKitCarrier(\"T:Grid`1#0\")]";
        library.Reports[0].GetMessage(null).Should().Contain(line);

        var repaired = (new TestApp(line) { Name = "Lib", Generated = carrier }).Build();
        repaired.Reports.Should().BeEmpty();
        var app = TestApp.Of("public class Order { public int Id { get; set; } = 1; }", "Console.WriteLine(new Grid<Order>().Run([new()])); Probe.Members<Order>();");
        (app with { References = [repaired] }).Run().Should().Equal("1", "members of Order -> Id");
    }

    [Theory]
    [InlineData("public static class Rows { internal class Row<T>", "'Lib.Rows.Row<Order>', but generated code cannot name it: it is internal to another assembly. Make it public, or make it internal and use InternalsVisibleTo.")]
    [InlineData("public static class Rows { private class Row<T>", "'Lib.Rows.Row<Order>', but generated code cannot name it: it is private. Make it public, or make it internal and use InternalsVisibleTo.")]
    public void QK008_a_library_that_filters_its_own_hidden_type(string row, string message)
    {
        var library = (new TestApp($$"""
            namespace Lib;
            {{row}} { public T Value { get; set; } = default!; }
            public static int Find<T>(IEnumerable<T> rows) => rows.Select(x => new Row<T> { Value = x }).ApplyQueryKitFilter("Value != null").Count(); }
            """) { Name = "Lib" }).Build();
        library.Reports.Should().BeEmpty();
        var app = (TestApp.Of("public class Order;", "_ = Lib.Rows.Find([new Order()]);") with { References = [library] }).Build();

        app.Places.Should().Equal("QK008 App.cs(6): Find");
        app.Reports[0].GetMessage(null).Should().Contain(message);
    }

    [Theory]
    [InlineData("foo")]
    [InlineData("foo,bar")]
    public void QK001_a_type_behind_an_extern_alias(string aliases)
    {
        var library = (new TestApp("public class Order { public int Id { get; set; } = 1; }") { Name = "Lib", RunsGenerator = false }).Build();
        TestApp App(string all) => TestApp.Of("extern alias foo;", """Console.WriteLine(new[] { new foo::Order() }.ApplyQueryKitFilter("Id == 1").Count());""")
            with { References = [library with { Aliases = [.. all.Split(',')] }] };

        var app = App(aliases).Build();

        app.Places.Should().Equal("QK001 App.cs(6): ApplyQueryKitFilter");
        app.Reports[0].GetMessage(null).Should().Contain($"it is in an assembly that has only an extern alias. Add the alias 'global' to the reference: Aliases=\"global,{aliases}\".");
        App("global," + aliases).Run().Should().Equal("1");
    }

    [Fact]
    public void QK009_a_member_that_another_generator_makes()
    {
        const string half = "public partial class Order { public partial int Size { get => 3; set { } } public int Extra => 1; }";
        var app = (TestApp.Of("public partial class Order { public int Id { get; set; } = 1; public partial int Size { get; set; } }",
            """_ = new List<Order>().ApplyQueryKitFilter("Id == 1"); Probe.Filter([new Order()], "Size", "==", 3);""") with { Generated = half }).Build();

        app.Places.Should().Equal("QK009 App.cs(1): Order");
        app.Reports[0].GetMessage(null).Should().Contain("'Extra'").And.NotContain("Size");
        app.Run().Should().Equal("Size == 3 -> 1");
    }

    [Fact]
    public void QK009_is_an_information_for_a_type_that_only_an_operator_gives()
    {
        var app = (TestApp.Of("""
            public partial class Total { public int V => 1; }
            public class Money { public static Total operator +(Money a, Money b) => new(); }
            public class Order { public int Id { get; set; } = 1; public Money Price { get; set; } = new(); }
            """, """_ = new List<Order>().ApplyQueryKitFilter("Id == 1");""") with { Generated = "public partial class Total { public int Extra => 1; }" }).Build();

        app.Reports.Select(report => $"{report.Severity} {report.Id}").Should().Equal("Info QK009");
    }

    [Fact]
    public void QK010_a_carrier_names_a_private_type()
    {
        var app = new TestApp($$"""
            class App
            {
                private class Hidden { public int Id { get; set; } }
                static void Main() => _ = new List<Hidden>().Search();
            }
            {{Search}}
            """).Build();

        app.Places.Should().Equal("QK010 App.cs(4): Search");
        app.Reports[0].Severity.Should().Be(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, "a warning is an error in this app, and an information is not");
    }

    [Fact]
    public void a_shape_that_a_reference_has_gives_no_report()
    {
        var domain = new TestApp("public class Order { public int Id { get; set; } = 1; }") { Name = "Domain", RunsGenerator = false }.Build();
        var shared = new TestApp("[assembly: QueryKitType(typeof(Order))]") { Name = "Shared", References = [domain] }.Build();
        var app = TestApp.Of("", "Console.WriteLine(Made.Run());") with
        {
            References = [domain, shared],
            Generated = """public static class Made { public static int Run() => new List<Order> { new() }.ApplyQueryKitFilter("Id == 1").Count(); }"""
        };

        app.Run().Should().Equal("1");
    }
}
