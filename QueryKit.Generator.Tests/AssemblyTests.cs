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
        };
        var app = TestApp.Of("", """
            _ = new List<Holder>().ApplyQueryKitFilter("Id == 1");
            Probe.Members<Holder>();
            """) with { References = [first, second, holder.Build()] };

        app.Run().Should().Equal("members of Holder -> Id");
    }
}
