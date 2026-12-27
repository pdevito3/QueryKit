namespace QueryKit.Generator.Tests;

/// <summary>Shapes that come from more than one assembly (section 3.5 of the design).</summary>
public class AssemblyTests
{
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public void two_libraries_built_with_different_versions_of_an_entity(string first, string second)
    {
        var old = Contracts("1.0.0.0", "public int Id { get; set; } = 1; public int Gone { get; set; } = 1; public int Code { get; set; } = 1;");
        var current = Contracts("2.0.0.0", """
            public int Id { get; set; } = 1; public long Code { get; set; } = 7; public int Total { get; set; } = 1; public Address Address { get; set; } = new();
            } public class Address { public int Zip { get; set; } = 1;
            """);
        BuiltApp Library(string name, BuiltApp contracts) => new TestApp($$"""
            public static class {{name}} { public static int Run() => new[] { new Order() }.ApplyQueryKitFilter("Id == 1").Count(); }
            """) { Name = "Lib" + name, References = [contracts] }.Build();
        var app = (TestApp.Of("", $$"""
            {{first}}.Run();
            {{second}}.Run();
            Order[] rows = [new()];
            Probe.Members<Order>();
            Probe.Filter(rows, "Id", "==", 1);
            Probe.Filter(rows, "Total", "==", 1);
            Probe.Filter(rows, "Address.Zip", "==", 1);
            Probe.Filter(rows, "Code", "==", 7L);
            """) with { RunsGenerator = false, References = [Library("A", old), Library("B", current), current] }).Build();

        app.Reports.Should().BeEmpty();
        app.Run(current).Should().Equal("members of Order -> Id Code Total Address", "Id == 1 -> 1", "Total == 1 -> 1", "Address.Zip == 1 -> 1", "Code == 7 -> 1");
    }

    private static BuiltApp Contracts(string version, string members)
        => new TestApp($"public class Order {{ {members} }}") { Name = "Contracts", Version = version, RunsGenerator = false }.Build();

    [Theory]
    [InlineData("int Second() => 1;", "public interface IExtra;")]
    [InlineData("Extra? More { get; set; }", "public class Extra { public int Id { get; set; } }")]
    public void a_library_loads_when_the_entity_assembly_lost_a_type(string member, string type)
    {
        var full = Contracts("1.0.0.0", $"public int Id {{ get; set; }} = 1; public {member} }} {type} public class End {{");
        var small = Contracts("1.0.0.0", "public int Id { get; set; } = 1;");
        var library = new TestApp("""public static class A { public static int Run() => new[] { new Order() }.ApplyQueryKitFilter("Id == 1").Count(); }""")
            { Name = "LibA", References = [full] }.Build();
        var app = (TestApp.Of("", "A.Run(); Probe.Members<Order>();") with { RunsGenerator = false, References = [library, small] }).Build();

        app.Run(small).Should().Equal("members of Order -> Id");
    }

    [Fact]
    public void many_threads_register_and_read_the_same_types()
    {
        const int types = 200;
        var shapes = string.Concat(Enumerable.Range(0, types).Select(i => $"public class R{i} {{ public int A {{ get; set; }} = 1; public int B {{ get; set; }} = 1; }}\n"));
        var races = string.Concat(Enumerable.Range(0, types).Select(i => $"Race<R{i}>(x => x.A, x => x.B);\n"));
        var app = (TestApp.Of($$"""
            namespace QueryKit.Generator.Tests;
            using QueryKit.Generated;
            {{shapes}}
            """, $$"""
            var failures = 0;
            {{races}}
            Console.WriteLine($"{failures} failures");

            void Race<T>(Expression<Func<T, int>> a, Expression<Func<T, int>> b) where T : class
            {
                using var start = new System.Threading.Barrier(4);
                System.Threading.Tasks.Parallel.Invoke(new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 },
                    () => Add("A", a), () => Add("B", b), Read, Read);
                if (!Names().SequenceEqual(["A", "B"]))
                {
                    System.Threading.Interlocked.Increment(ref failures);
                }

                void Add(string name, Expression<Func<T, int>> read)
                {
                    start.SignalAndWait();
                    QueryKitMetadata.Register<T>(() => new TypeShape<T>([new ValueMember<T, int, Numbers<int>, Nothing>(name, () => read)]));
                }

                void Read()
                {
                    start.SignalAndWait();
                    try
                    {
                        _ = Names();
                    }
                    catch (QueryKit.Exceptions.QueryKitMetadataException)
                    {
                    }
                }

                static IEnumerable<string> Names() => Probe.Names<T>().Order();
            }
            }

            private readonly struct Nothing : IValueGet<int>
            {
                public static int Get(object row) => 0;
            """) with { RunsGenerator = false }).Build();

        app.Reports.Should().BeEmpty();
        app.Run().Should().Equal("0 failures");
    }

    [Fact]
    public void a_filter_sees_what_a_later_registration_adds_to_the_type_of_a_member()
    {
        var app = (TestApp.Of("""
            namespace QueryKit.Generator.Tests;
            using QueryKit.Generated;
            public class Order { public Tag Tag { get; set; } = new("a"); }
            public class Tag(string text) { public string Text => text; }
            """, """
            Order[] rows = [new()];
            var config = new QueryKitConfiguration(settings => settings.Property<Order>(x => x.Tag).HasConversion<string>());
            QueryKitMetadata.Register<Order>(() => new TypeShape<Order>([new ObjectMember<Order, Tag, GetTag>("Tag", false, () => x => x.Tag)]));
            QueryKitMetadata.Register<Tag>(() => new TypeShape<Tag>([]));
            Run();
            QueryKitMetadata.Register<Tag>(() => new TypeShape<Tag>([], new TextConstructor<Tag>(() => x => new Tag(x), x => new Tag(x))));
            Run();

            void Run()
            {
                try
                {
                    Console.WriteLine(rows.ApplyQueryKitFilter("Tag != \"b\"", config).Count());
                }
                catch (QueryKit.Exceptions.ParsingException)
                {
                    Console.WriteLine("no constructor");
                }
            }
            }

            private readonly struct GetTag : IObjectGet
            {
                public static object? Get(object row) => ((Order)row).Tag;
            """) with { RunsGenerator = false }).Build();

        app.Reports.Should().BeEmpty();
        app.Run().Should().Equal("no constructor", "1");
    }

    [Fact]
    public void a_shared_project_holds_the_shapes_and_the_app_calls_nothing_in_it()
    {
        var domain = new TestApp("public class Order { public int Id { get; set; } = 1; } public class Db { public static string SoundsLike(string text) => text; }")
            { Name = "Domain", RunsGenerator = false }.Build();
        var shared = new TestApp("[assembly: QueryKitType(typeof(Order)), QueryKitType(typeof(Db))] public class Shared;") { Name = "My.Shared-1", References = [domain] }.Build();
        var app = TestApp.Of("public class Local { public int Id { get; set; } }", """
            _ = new List<Local>().ApplyQueryKitFilter("Id == 1");
            Probe.Filter([new Order()], "Id", "==", 1);
            """) with { References = [domain, shared] };

        app.Run().Should().Equal("Id == 1 -> 1");
    }

    [Fact]
    public void one_public_method_loads_the_shapes_of_a_project()
    {
        var domain = new TestApp("public class Order { public int Id { get; set; } = 1; }") { Name = "Domain", RunsGenerator = false }.Build();
        var shared = new TestApp("[assembly: QueryKitType(typeof(Order))]") { Name = "1Shop.Shared-x", References = [domain] }.Build();
        TestApp App(string call) => TestApp.Of("", call + "Probe.Filter([new Order()], \"Id\", \"==\", 1);") with { RunsGenerator = false, References = [domain, shared] };

        App("QueryKit.Generated._1Shop_Shared_xShapes.Load();").Run().Should().Equal("Id == 1 -> 1");
        App("").Run().Should().ContainSingle().Which.Should().Contain("QueryKitMetadataException: QueryKit has no metadata for 'Order'");
    }

    [Fact]
    public void two_referenced_assemblies_with_one_type_name()
    {
        BuiltApp Library(string name) => (new TestApp("namespace Shared { public class Order { public int Id { get; set; } = 1; } }") { Name = name, RunsGenerator = false }).Build();
        var (first, second) = (Library("LibA"), Library("LibB"));
        var holder = new TestApp("public class Holder { public int Id { get; set; } = 1; public Shared.Order Order { get; set; } = new(); }")
        {
            Name = "LibC", RunsGenerator = false, References = [first]
        }.Build();
        BuiltApp App(BuiltApp other) => (TestApp.Of("", """
            _ = new List<Holder>().ApplyQueryKitFilter("Id == 1");
            Probe.Members<Holder>();
            """) with { References = [first, other, holder] }).Build();

        var app = App(second);
        app.Places.Should().Equal("QK011 App.cs(6): ApplyQueryKitFilter");
        app.Reports[0].GetMessage(null).Should().Be(
            "A filter cannot find 'Holder.Order', because its type is in more than one referenced assembly. Give the reference to the other assembly an extern alias.");
        app.Run().Should().Equal("members of Holder -> Id");

        var repaired = App(second with { Aliases = ["other"] });
        repaired.Reports.Should().BeEmpty();
        repaired.Run().Should().Equal("members of Holder -> Id Order");
    }

    [Fact]
    public void a_file_that_the_app_and_a_reference_both_compile()
    {
        const string file = "public enum Status { New } ";
        var domain = new TestApp(file + "public class Order { public int Id { get; set; } = 1; public Status Status { get; set; } }") { Name = "Domain", RunsGenerator = false }.Build();
        BuiltApp App(string types) => (TestApp.Of(types, """
            _ = new List<Order>().ApplyQueryKitFilter("Id == 1");
            Probe.Members<Order>();
            """) with { References = [domain] }).Build();

        var app = App(file);
        app.Reports.Select(report => report.GetMessage(null)).Should().Equal(
            "A filter cannot find 'Order.Status', because its type is also declared in this project. Remove it from this project, or give one of the two another name.");
        app.Run().Should().Equal("members of Order -> Id");

        var repaired = App("");
        repaired.Reports.Should().BeEmpty();
        repaired.Run().Should().Equal("members of Order -> Id Status");
    }

    [Fact]
    public void a_type_behind_an_extern_alias_whose_name_another_assembly_has()
    {
        BuiltApp Library(string name) => new TestApp($"public enum Status {{ New }} public class {name} {{ public int Id {{ get; set; }} = 1; public Status Status {{ get; set; }} }}")
            { Name = "Lib" + name, RunsGenerator = false }.Build();
        var app = (TestApp.Of("extern alias other; public class Row { public int Id { get; set; } public other::Status Status { get; set; } }", """_ = new List<Row>().ApplyQueryKitFilter("Id == 1");""")
            with { References = [Library("A"), Library("B") with { Aliases = ["other"] }] }).Build();

        app.Reports.Select(report => report.GetMessage(null)).Should().Equal(
            "A filter cannot find 'Row.Status', because its type is in an assembly that has only an extern alias, and another assembly has a type with this name. Give one of the two another name.");
    }

    [Theory]
    [InlineData("App")]
    [InlineData("Other")]
    public void an_internal_type_of_another_assembly_with_the_same_name(string friend)
    {
        var domain = new TestApp("namespace Shared; public enum Status { New, Done } public class Order { public int Id { get; set; } public Status Status { get; set; } }") { Name = "Domain", RunsGenerator = false }.Build();
        var client = new TestApp($"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{friend}\")] namespace Shared {{ internal enum Status {{ New }} }}")
            { Name = "Client", RunsGenerator = false }.Build();
        var app = (TestApp.Of("", """
            _ = new List<Shared.Order>().ApplyQueryKitFilter("Id == 1");
            Probe.Members<Shared.Order>();
            """) with { References = [domain, client] }).Build();

        // C# lets a friend see both types, so the name is of use to no one.
        app.Places.Should().Equal(friend == "App" ? ["QK011 App.cs(6): ApplyQueryKitFilter"] : []);
        app.Run().Should().Equal(friend == "App" ? "members of Order -> Id" : "members of Order -> Id Status");
    }

    [Fact]
    public void a_namespace_with_the_name_of_a_keyword()
    {
        var domain = new TestApp("namespace acme.@internal.@event; public class Order { public int Id { get; set; } = 1; }") { Name = "Domain", RunsGenerator = false }.Build();

        (TestApp.Of("public class Row { public acme.@internal.@event.Order Order { get; set; } = new(); }", """
            _ = new List<Row>().ApplyQueryKitFilter("Order.Id == 1");
            Probe.Filter([new Row()], "Order.Id", "==", 1);
            """) with { References = [domain] }).Run().Should().Equal("Order.Id == 1 -> 1");
    }

    [Fact]
    public void an_assembly_that_the_app_does_not_reference()
    {
        var deep = new TestApp("""
            namespace Deep;
            public class Audited { public DateTime Created { get; set; } }
            public class Extra { public int Id { get; set; } }
            public enum Kind { A, B }
            """) { Name = "Deep", RunsGenerator = false }.Build();
        var domain = new TestApp("""
            using Deep;
            public class Order : Audited { public int Id { get; set; } = 1; public Kind Kind { get; set; } public Extra[] Extras { get; set; } = []; public Email? Email { get; set; } public Money Money { get; set; } }
            public class Email { public Email(string text) { } public Email(Extra extra) { } public int Id { get; set; } }
            public readonly record struct Money(int V) { public static Money operator +(Money a, Kind b) => a; }
            """) { Name = "Domain", RunsGenerator = false, References = [deep] }.Build();
        BuiltApp App(params BuiltApp[] references) => (TestApp.Of("", """
            _ = new List<Order>().ApplyQueryKitFilter("Id == 1", new QueryKitConfiguration(config => config.Property<Order>(x => x.Email!).HasConversion<string>()));
            Probe.Members<Order>();
            Probe.Members<Money>();
            """) with { References = [.. references] }).Build();

        var app = App(domain);
        app.Places.Distinct().Should().BeEquivalentTo("QK002 App.cs(6): HasConversion<string>", "QK011 App.cs(6): ApplyQueryKitFilter");
        app.Reports.Select(report => report.GetMessage(null)).Should().BeEquivalentTo(
            "QueryKit cannot make a 'Email' from the text of a filter, because another constructor has a parameter whose type is in the assembly 'Deep', which this project does not reference. A comparison with a value throws. Add a reference to 'Deep'.",
            "A filter cannot find the members that 'Order' inherits, because its base type 'Audited' is in the assembly 'Deep', which this project does not reference. Add a reference to 'Deep'.",
            "A filter cannot find 'Order.Kind', because its type is in the assembly 'Deep', which this project does not reference. Add a reference to 'Deep'.",
            "A filter cannot find 'Order.Extras', because its type is in the assembly 'Deep', which this project does not reference. Add a reference to 'Deep'.");

        var repaired = App(domain, deep);
        repaired.Reports.Should().BeEmpty();
        repaired.Run().Should().Equal("members of Order -> Id Kind Extras Email Money Created", "members of Money -> V");
    }

    [Theory]
    [InlineData("public readonly record struct Id<T>(int V) where T : IDeep; public class Row : IDeep;", "Id<Row>", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public readonly record struct Id<T>(int V) where T : IDeep; public class Row : IDeep;", "Id<Row>?", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public readonly record struct Id<T>(int V) where T : IDeep; public class Row : IDeep;", "List<Id<Row>>", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public class Outer<T> where T : Base { public class Inner; } public class Row : Base;", "Outer<Row>.Inner", "'Order.Part', because its type is built on 'Base' from")]
    [InlineData("public interface IKey; public class Page<T> where T : IKey; public class Row : IKey, IDeep;", "Page<Row>", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public interface IKey : IDeep; public class Page<T> where T : IKey; public class Row : IKey;", "Page<Row>", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public class Known : Base; public class Page<T> where T : Known; public class Row : Known;", "Page<Row>", "")]
    [InlineData("public class Page<T> where T : class, new(); public class Row : Base, IDeep;", "Page<Row>", "")]
    [InlineData("public class Page<T> where T : IDeep; public class Low : Page<Row> { public int V => 1; } public class Row : IDeep;", "Low", "")]
    [InlineData("public class Page<T> where T : IDeep { public int V => 1; } public class Low : Page<Row>; public class Row : IDeep;", "Low", "'Page.V', because it comes from a base type that is built on 'IDeep' from")]
    [InlineData("public class Tags : List<int>, IDeep;", "Tags", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public class Tags : List<int>, ISeq<int>;", "Tags", "'Order.Part', because its type is built on 'ISeq' from")]
    [InlineData("public class Tags : IDeep;", "Tags[]", "")]
    [InlineData("public interface IRow : IDeep { int V => 1; }", "IRow", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public interface IRow : IDeep;", "IRow[]", "'Order.Part', because its type is built on 'IDeep' from")]
    [InlineData("public class Money : Base { public static bool operator <(Money a, Money b) => true; public static bool operator >(Money a, Money b) => true; }", "Money", "the members that 'Money' inherits, because its base type 'Base' is in")]
    [InlineData("public class Money : Base { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Extra b) => a; }", "Money", "the members that 'Money' inherits, because its base type 'Base' is in")]
    [InlineData("public class Money : IDeep { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Extra b) => a; }", "Money", "")]
    [InlineData("public class Factor : Base; public struct Sum { public static Sum operator *(Sum a, Factor b) => a; }", "Sum", "")]
    [InlineData("public class Unit : Base; public class Money { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Unit b) => a; }", "Money", "")]
    [InlineData("public class Unit : Base; public class Fee : Money; public class Money { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Unit b) => a; }", "Fee", "")]
    [InlineData("public class Unit : Base; public class Fee : Money { public static Fee operator +(Fee a, Unit b) => a; public static Fee operator +(Fee a, Fee b) => a; } public class Money { public static Money operator +(Money a, Money b) => a; }", "Fee", "")]
    [InlineData("public class Unit : Base; public class Money { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, int b) => a; public static implicit operator Unit(Money a) => null!; }", "Money", "")]
    [InlineData("public struct Sum : IDeep { public static Sum operator +(Sum a, Sum b) => a; public static Sum operator +(Sum a, Extra b) => a; public static implicit operator Sum(Extra o) => default; public static implicit operator Extra(Sum o) => null!; }", "Sum", "")]
    [InlineData("public class Invoice : Base; public class Fee { public static implicit operator Fee(Invoice a) => default!; } public class Money { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Fee b) => a; }", "Money", "")]
    [InlineData("public class Invoice : Base; public class Fee { public static implicit operator Invoice(Fee a) => default!; } public class Money { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Fee b) => a; }", "Money", "")]
    [InlineData("public class Invoice : Base; public struct Fee { public static implicit operator Fee(Invoice a) => default!; } public class Money { public static Money operator +(Money a, Money b) => a; public static Money operator +(Money a, Fee? b) => a; }", "Money", "")]
    [InlineData("public class Money { public static Money operator +(Money a, Money b) => a; } public class Fee : Base { public static Money operator +(Money a, Fee b) => a; }", "Fee", "the members that 'Fee' inherits, because its base type 'Base' is in")]
    public void a_member_whose_type_is_built_on_an_assembly_that_the_app_does_not_reference(string types, string part, string report)
    {
        var app = WithoutKernel(types, part);

        app.Places.Should().Equal(report.Length == 0 ? [] : ["QK011 App.cs(7): ApplyQueryKitFilter"]);
        app.Reports.Select(one => one.GetMessage(null)).Should().Equal(report.Length == 0 ? []
            : [$"A filter cannot find {report} the assembly 'Kernel', which this project does not reference. Add a reference to 'Kernel'."]);
    }

    [Fact]
    public void keeps_an_operator_beside_one_that_gives_a_type_that_the_app_cannot_read()
        => WithoutKernel("""
            public class Fee;
            public class Receipt : Base;
            public struct Money
            {
                public static Money operator +(Money a, Money b) => a;
                public static Receipt operator +(Money a, Fee b) => new();
                public static bool operator >(Money a, Money b) => true;
                public static bool operator <(Money a, Money b) => false;
            }
            """, "Money", "(Part + Part) > Part").Reports.Select(report => $"{report.Severity} {report.Id}").Should().Equal("Info QK011");

    [Fact]
    public void keeps_an_operator_with_an_operand_that_converts_from_a_type_that_the_app_cannot_read()
        => WithoutKernel("public class Line : Base; public class Rate { public static implicit operator Rate(Line a) => null!; } public class Money { public Rate Rate { get; set; } = new(); public static Money operator +(Money a, Rate b) => a; public static bool operator >(Money a, Money b) => true; public static bool operator <(Money a, Money b) => false; }",
            "Money", "(Part + Part.Rate) > Part").Reports.Should().BeEmpty();

    [Fact]
    public void a_lost_member_of_a_type_that_an_operator_and_a_path_give_is_a_warning()
    {
        var app = WithoutKernel("""
            public class Fee { public Page<Row> Page { get; set; } = null!; }
            public class Page<T> where T : IDeep;
            public class Row : IDeep;
            public class Wrap { public Fee Fee { get; set; } = null!; }
            public class Money { public static Fee operator +(Money a, Money b) => null!; public Wrap Wrap { get; set; } = null!; }
            """, "Money");

        // The test app makes an error of each warning.
        app.Reports.Select(report => $"{report.Severity} {report.Id}").Should().Equal("Error QK011");
    }

    [Theory]
    [InlineData("public static class Db { public static string SoundsLike(string s) => s; public static string SoundsLike(Extra e) => null!; }", "Extra")]
    [InlineData("public static class Db { public static string SoundsLike(string s) => s; public static string SoundsLike(string s, Extra? e = null) => null!; }", "Extra")]
    [InlineData("public static class Db { public static string SoundsLike(string s) => s; public static Extra SoundsLike(int i) => null!; }", "Extra")]
    [InlineData("public class Db : Base { public static string SoundsLike(string s) => s; }", "Base")]
    [InlineData("public class Db : IDeep { public static string SoundsLike(string s) => s; public static string SoundsLike(string s, Extra e) => null!; }", null)]
    public void a_SoundsLike_method_beside_a_type_that_the_app_does_not_reference(string db, string? needed)
    {
        var app = WithoutKernel(db, "int");

        app.Reports.Select(report => $"{report.Severity} {report.Id}: {report.GetMessage(null)}").Should().Equal(needed is null ? []
            : [$"Info QK005: QueryKit cannot call 'Db.SoundsLike', because the type is built on '{needed}' from the assembly 'Kernel', which this project does not reference. Add a reference to 'Kernel'."]);
    }

    // Domain is built on Kernel. The app has a reference to Domain, and it gets one to Kernel only for the second build.
    private static BuiltApp WithoutKernel(string types, string part, string filter = "Id == 1")
    {
        var kernel = new TestApp("""
            namespace Kernel;
            public interface IDeep;
            public interface ISeq<T> : IEnumerable<T>;
            public class Base { public int Hash => 1; }
            public class Extra;
            """) { Name = "Kernel", RunsGenerator = false }.Build();
        var domain = new TestApp($"using Kernel; {types} public class Order {{ public int Id {{ get; set; }} = 1; public {part} Part {{ get; set; }} = default!; }}")
            { Name = "Domain", RunsGenerator = false, References = [kernel] }.Build();
        BuiltApp App(params BuiltApp[] references) => (TestApp.Of("", $"""
            Order[] rows = [new()];
            Console.WriteLine(rows.ApplyQueryKitFilter("{filter}").Count());
            """) with { References = [.. references] }).Build();

        App(domain, kernel).Reports.Should().BeEmpty();
        var app = App(domain);
        app.Run(kernel).Should().Equal("1");
        return app;
    }
}
