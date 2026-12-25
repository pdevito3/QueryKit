namespace QueryKit.Generator.Tests;

using Microsoft.CodeAnalysis;

/// <summary>How the generator finds the types that a project filters (section 3.3 of the design).</summary>
public class DiscoveryTests
{
    private const string Rows = """
        public class Order { public int Id { get; set; } = 1; }
        public class Item { public int Id { get; set; } = 1; }
        public class Stat { public int Id { get; set; } = 1; }
        public class Unused { public int Id { get; set; } = 1; }
        """;

    private const string Members = "Probe.Members<Order>(); Probe.Members<Item>(); Probe.Members<Stat>(); Probe.Members<Unused>();";

    private const string Missing = "QueryKitMetadataException: QueryKit has no metadata for ";

    [Theory]
    [InlineData("""new List<Order>().ApplyQueryKitFilter("Id == 1");""")]
    [InlineData("""new List<Order>().AsQueryable().ApplyQueryKitFilter("Id == 1");""")]
    [InlineData("""new List<Order>().ApplyQueryKitSort("Id");""")]
    [InlineData("""new List<Order>().AsQueryable().ApplyQueryKitSort("Id");""")]
    [InlineData("""new List<Order>().AsQueryable().ApplyQueryKit(new QueryKitData { Filters = "Id == 1" });""")]
    [InlineData("""FilterParser.ParseFilter<Order>("Id == 1");""")]
    [InlineData("""SortParser.ParseSort<Order>("Id");""")]
    [InlineData("""new QueryKitConfiguration(config => config.Property<Order>(x => x.Id));""")]
    [InlineData("""new QueryKitConfiguration(config => config.DerivedProperty<Order>(x => x.Id + 1));""")]
    [InlineData("""new QueryKitConfiguration(config => config.CustomOperation<Order>((x, op, value) => true));""")]
    [InlineData("""((Func<IEnumerable<Order>, string, QueryKitConfiguration?, IEnumerable<Order>>)QueryKitExtensions.ApplyQueryKitFilter)([], "Id == 1", null);""")]
    public void a_QueryKit_call_that_names_a_type(string call)
    {
        var lines = TestApp.Of(Rows, $"_ = {call} Probe.Members<Order>();").Run();

        lines.Should().Equal("members of Order -> Id");
    }

    [Fact]
    public void a_type_that_no_call_names_has_no_shape()
    {
        var lines = TestApp.Of(Rows, """_ = new List<Order>().ApplyQueryKitFilter("Id == 1"); Probe.Members<Unused>();""").Run();

        lines.Should().ContainSingle().Which.Should().StartWith("members of Unused -> " + Missing + "'Unused'")
            .And.EndWith("Add [assembly: QueryKit.QueryKitType(typeof(Unused))].");
    }

    [Fact]
    public void QueryKitType_names_a_type()
    {
        var lines = TestApp.Of("[assembly: QueryKitType(typeof(Order)), QueryKitType(typeof(List<Item>))]\n" + Rows, "Probe.Members<Order>(); Probe.Members<Item>();").Run();

        lines.Should().Equal("members of Order -> Id", "members of Item -> Id");
    }

    [Fact]
    public void a_generic_method_carries_the_type_of_each_caller()
    {
        var lines = TestApp.Of(Rows + """
            public static class Ext
            {
                public static int Search<T>(this IEnumerable<T> rows, string filter) where T : class => rows.Second(filter);
                private static int Second<TRow>(this IEnumerable<TRow> rows, string filter) where TRow : class => rows.ApplyQueryKitFilter(filter).Count();
                public static int Other<T>(this IEnumerable<T> rows) => rows.Count();
            }
            """, $$"""_ = new List<Order>().Search("Id == 1"); _ = Ext.Search<Item>([], "Id == 1"); _ = new List<Unused>().Other(); {{Members}}""").Run();

        lines[..2].Should().Equal("members of Order -> Id", "members of Item -> Id");
        lines[2].Should().Contain(Missing);
        lines[3].Should().Contain(Missing);
    }

    [Fact]
    public void a_generic_type_carries_the_type_that_a_user_gives_it()
    {
        var lines = TestApp.Of(Rows + """
            public class Repo<T> where T : class { public int Count(IEnumerable<T> rows, string filter) => rows.ApplyQueryKitFilter(filter).Count(); }
            public class OrderRepo : Repo<Order>;
            public interface IQuery<TResult>;
            public record ListQuery<T>(string Filter) : IQuery<List<T>>;
            public interface IHandler<TQuery, TResult> { TResult Handle(TQuery query); }
            public class Handler<T> : IHandler<ListQuery<T>, List<T>> where T : class
            {
                public List<T> Handle(ListQuery<T> query) => new List<T>().ApplyQueryKitFilter(query.Filter).ToList();
            }
            """, $"_ = new OrderRepo(); _ = new Repo<Stat>(); _ = new ListQuery<Item>(\"Id == 1\"); {Members}").Run();

        lines[..3].Should().Equal("members of Order -> Id", "members of Item -> Id", "members of Stat -> Id");
        lines[3].Should().Contain(Missing);
    }

    [Fact]
    public void a_call_through_an_interface_or_a_base_method()
    {
        var lines = TestApp.Of(Rows + """
            public interface ISearch { int Search<T>(IEnumerable<T> rows, string filter) where T : class; }
            public class Search : ISearch { int ISearch.Search<TRow>(IEnumerable<TRow> rows, string filter) => rows.ApplyQueryKitFilter(filter).Count(); }
            public abstract class Finder { public abstract int Find<T>(IEnumerable<T> rows) where T : class; }
            public class RealFinder : Finder { public override int Find<TRow>(IEnumerable<TRow> rows) => rows.ApplyQueryKitFilter("Id == 1").Count(); }
            """, $"_ = ((ISearch)new Search()).Search(new List<Order>(), \"Id == 1\"); Finder finder = new RealFinder(); _ = finder.Find(new List<Item>()); {Members}").Run();

        lines[..2].Should().Equal("members of Order -> Id", "members of Item -> Id");
        lines[2].Should().Contain(Missing);
    }

    [Fact]
    public void a_wrapper_that_filters_a_generic_type_of_its_own()
    {
        var lines = TestApp.Of(Rows + """
            public class Row<T> { public T Value { get; set; } = default!; }
            public static class Ext { public static int Search<T>(IEnumerable<Row<T>> rows) => rows.ApplyQueryKitFilter("Value.Id == 1").Count(); }
            """, "Row<Order>[] rows = [new() { Value = new() }]; _ = Ext.Search(rows); Probe.Filter(rows, \"Value.Id\", \"==\", 1);").Run();

        lines.Should().Equal("Value.Id == 1 -> 1");
    }

    private const string Block = """
        public static class Ext
        {
            extension<T>(IEnumerable<T> rows) where T : class
            {
                public int Search(string filter) => rows.ApplyQueryKitFilter(filter).Count();
                public int Cheap => rows.ApplyQueryKitFilter("Id < 2").Count();
                public int Both<TOther>(IEnumerable<TOther> others) where TOther : class => others.ApplyQueryKitFilter("Id < 2").Count();
            }
        }
        """;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void an_extension_block(bool isInLibrary)
    {
        const string use = "_ = new List<Order>().Search(\"Id == 1\"); _ = new List<Item>().Cheap; _ = Ext.Both(new List<Order>(), new List<Stat>()); " + Members;
        var app = isInLibrary
            ? TestApp.Of(Rows, use) with { References = [new TestApp(Block) { Name = "Lib" }.Build()] }
            : TestApp.Of(Rows + Block, use);

        var lines = app.Run();

        lines[..3].Should().Equal("members of Order -> Id", "members of Item -> Id", "members of Stat -> Id");
        lines[3].Should().Contain(Missing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_library_tells_its_callers_what_it_filters(bool hasGenerator)
    {
        var library = new TestApp("""
            namespace Lib;
            public static class Ext
            {
                public static int Search<T>(this IEnumerable<T> rows, string filter) where T : class => rows.ApplyQueryKitFilter(filter).Count();
                public static int Plain<T>(this IEnumerable<T> rows) => rows.Count();
            }
            public class Repo<T> where T : class { public int Count(IEnumerable<T> rows) => rows.ApplyQueryKitFilter("Id == 1").Count(); }
            public class Row<T> { public T Value { get; set; } = default!; public int Id { get; set; } }
            public static class Rows { public static int Find<T>(IEnumerable<Row<T>> rows) => rows.ApplyQueryKitFilter("Id == 1").Count(); }
            """) { Name = "Lib", RunsGenerator = hasGenerator }.Build();
        library.Reports.Should().BeEmpty();

        // Without the generator, the library exports only that Find has a type argument, so Row<Stat> needs a QueryKitType
        var find = hasGenerator ? "_ = " : "Func<int> find = () => ";
        var app = (TestApp.Of("using Lib;\n" + Rows, $"""
            _ = new List<Order>().Search("Id == 1"); _ = new Repo<Item>(); {find}Rows.Find(new List<Row<Stat>>()); _ = new List<Unused>().Plain();
            {Members}
            """) with { References = [library] }).Build();
        app.Places.Should().Equal(hasGenerator ? [] : ["QK014"]);
        var lines = app.Run();

        lines[..3].Should().Equal("members of Order -> Id", "members of Item -> Id", "members of Stat -> Id");
        lines[3].Should().Contain(hasGenerator ? Missing : "members of Unused -> Id");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_library_tells_its_friends_what_its_internal_code_filters(bool hasGenerator)
    {
        var library = new TestApp("""
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("App")]
            namespace Lib;
            internal static class Ext
            {
                internal static int Search<T>(this IEnumerable<T> rows) where T : class => rows.ApplyQueryKitFilter("Id == 1").Count();
            }
            internal class Repo<T> where T : class { public int Count(IEnumerable<T> rows) => rows.ApplyQueryKitFilter("Id == 1").Count(); }
            public class Rows { private protected static int Find<T>(IEnumerable<T> rows) where T : class => rows.ApplyQueryKitFilter("Id == 1").Count(); }
            """) { Name = "Lib", RunsGenerator = hasGenerator }.Build();
        library.Reports.Should().BeEmpty();

        var app = (TestApp.Of("using Lib;\nclass Stats : Lib.Rows { public static int Count() => Find([new Stat()]); }" + Rows, $$"""
            Console.WriteLine(new List<Order> { new() }.Search() + new Repo<Item>().Count([new()]) + Stats.Count());
            {{Members}}
            """) with { References = [library] }).Build();
        app.Places.Should().Equal(hasGenerator ? [] : ["QK014"]);
        var lines = app.Run();

        lines[..4].Should().Equal("3", "members of Order -> Id", "members of Item -> Id", "members of Stat -> Id");
        lines[4].Should().Contain(Missing);
    }

    [Fact]
    public void the_types_that_derived_properties_return()
    {
        var lines = TestApp.Of("""
            public enum Size { Small, Large }
            public enum Day { Monday }
            public enum Level { Low }
            public class Box { public int Width { get; set; } }
            public class Kid { public int Age { get; set; } }
            public class Person { public List<Kid> Kids { get; set; } = []; public List<Box> Boxes { get; set; } = []; }
            public static class Ext { public static void Map<T>(this QueryKitSettings config, Expression<Func<T, object>> map) => config.DerivedProperty(map!); }
            """, """
            Expression<Func<Person, object>> variable = x => x.Kids.Count > 0 ? Day.Monday : Day.Monday;
            _ = new QueryKitConfiguration(config =>
            {
                config.DerivedProperty<Person>(x => x.Kids.Count > 1 ? Size.Large : Size.Small);
                config.DerivedProperty<Person>(x => x.Kids.Where(kid => kid.Age > 9));
                config.DerivedProperty<Person>(variable!);
                config.Map<Person>(x => x.Kids.Count > 0 ? Level.Low : Level.Low);
            });
            Probe.Read<Size>("Large");
            Probe.Read<Day>("Monday");
            Probe.Read<Level>("Low");
            Probe.Members(typeof(IEnumerable<Kid>));
            """).Run();

        lines.Should().Equal("read 'Large' -> Large", "read 'Monday' -> Monday", "read 'Low' -> Low", "members of IEnumerable`1 ->");
    }

    [Theory]
    [InlineData("Rules.Method()", "public static Expression<Func<Row, object>> Method() => x => x.Id > 0 ? Level.High : Level.Low;")]
    [InlineData("Rules.Method(1)", "public static Expression<Func<Row, object>> Method(int n) { return x => x.Id > n ? Level.High : Level.Low; }")]
    [InlineData("Rules.Getter", "public static Expression<Func<Row, object>> Getter { get { return x => x.Id > 0 ? Level.High : Level.Low; } }")]
    [InlineData("Rules.All[0]", "public static List<Expression<Func<Row, object>>> All = [x => x.Id > 0 ? Level.High : Level.Low];")]
    [InlineData("Rules.Late", "public static Expression<Func<Row, object>> Late = null!; static Rules() => Late = x => x.Id > 0 ? Level.High : Level.Low;")]
    public void a_derived_property_whose_lambda_is_not_in_the_call(string rule, string member)
        => TestApp.Of($$"""
            public enum Level { Low, High }
            public class Row { public int Id { get; set; } }
            public static class Rules { {{member}} }
            """, $"""
            _ = new QueryKitConfiguration(config => config.DerivedProperty<Row>({rule}!));
            Probe.Read<Level>("High");
            """).Run().Should().Equal("read 'High' -> High");

    [Fact]
    public void a_derived_property_whose_lambda_is_in_no_source()
    {
        var rules = new TestApp("""
            public enum Level { Low, High }
            public class Row { public int Id { get; set; } }
            public static class Rules { public static Expression<Func<Row, object>> Level() => x => x.Id > 0 ? global::Level.High : global::Level.Low; }
            """) { Name = "Rules", RunsGenerator = false }.Build();
        TestApp App(string types) => TestApp.Of(types, "_ = new QueryKitConfiguration(config => config.DerivedProperty<Row>(Rules.Level()!));") with { References = [rules] };

        var app = App("").Build();

        app.Places.Should().Equal("QK012 App.cs(6): DerivedProperty<Row>");
        app.Reports[0].GetMessage(null).Should().Contain("the lambda of this derived property").And.Contain("Write the lambda in this project");
    }

    [Theory]
    [InlineData("Rules.Level")]
    [InlineData("(Rules.Level!)")]
    [InlineData("Own.Level")]
    [InlineData("Own.Get()")]
    [InlineData("Own.Block()")]
    [InlineData("Environment.ProcessId > 0 ? Rules.Level : x => x.Id")]
    [InlineData("null ?? Rules.Level")]
    [InlineData("Environment.ProcessId switch { 1 => x => x.Id, _ => Rules.Level }")]
    [InlineData("""Rules.All["level"]""")]
    [InlineData("Rules.All.Values.First()")]
    [InlineData("Own.All.Values.First()")]
    [InlineData("local")]
    [InlineData("each")]
    public void a_lambda_of_another_assembly_beside_a_lambda_of_the_same_row(string rule)
    {
        var rules = new TestApp("""
            public enum Level { Low, High }
            public class Row { public int Id { get; set; } = 1; }
            public static class Rules
            {
                public static Expression<Func<Row, object>> Level => x => x.Id > 0 ? global::Level.High : global::Level.Low;
                public static readonly Dictionary<string, Expression<Func<Row, object>>> All = new() { ["level"] = Level };
            }
            """) { Name = "Rules", RunsGenerator = false }.Build();
        TestApp App(string types) => TestApp.Of(types + """
            public static class Own
            {
                public static Expression<Func<Row, object>> Level => Rules.Level;
                public static Expression<Func<Row, object>> Get() => Level;
                public static Expression<Func<Row, object>> Block() { Func<int> one = () => { return 1; }; return Rules.Level; }
                public static readonly Dictionary<string, Expression<Func<Row, object>>> All = Rules.All;
            }
            """, $$"""
            var local = Rules.Level;
            var config = new QueryKitConfiguration(config =>
            {
                config.DerivedProperty<Row>(x => x.Id * 2).HasQueryName("twice");
                foreach (var each in Rules.All.Values)
                {
                    config.DerivedProperty<Row>({{rule}}).HasQueryName("level");
                }
            });
            Console.WriteLine(new[] { new Row() }.ApplyQueryKitFilter("level == High && twice == 2", config).Count());
            """) with { References = [rules] };

        App("").Build().Reports.Select(report => (report.Id, report.Severity)).Should().Equal(("QK012", DiagnosticSeverity.Info));
        App("[assembly: QueryKitType(typeof(Level))]").Build().Run().Should().Equal("1");
    }

    [Fact]
    public void a_library_that_passes_a_lambda_of_its_caller_on()
    {
        var library = new TestApp("""
            public static class Ext { public static void Map<T>(this QueryKitSettings settings, Expression<Func<T, object>> map) => settings.DerivedProperty(map).HasQueryName("size"); }
            public abstract class Map<T>
            {
                public abstract void Configure(QueryKitSettings settings);
                protected void Add(QueryKitSettings settings, Expression<Func<T, object>> map) => settings.DerivedProperty(map).HasQueryName("size");
            }
            """) { Name = "Lib" }.Build();
        library.Reports.Should().BeEmpty();

        (TestApp.Of("""
            public enum Size { Small, Big }
            public enum Width { Small, Big }
            public class Person { public int Age { get; set; } = 5; }
            public class PersonMap : Map<Person> { public override void Configure(QueryKitSettings settings) => Add(settings, x => x.Age > 1 ? Width.Big : Width.Small); }
            """, """
            foreach (var config in new[] { new QueryKitConfiguration(new PersonMap().Configure), new(settings => settings.Map<Person>(x => x.Age > 1 ? Size.Big : Size.Small)) })
            {
                Console.WriteLine(new[] { new Person() }.ApplyQueryKitFilter("size == Big", config).Count());
            }
            """) with { References = [library] }).Run().Should().Equal("1", "1");
    }

    [Fact]
    public void a_member_of_a_framework_type_that_is_an_enum()
        => TestApp.Of("public class Link { public Uri Site { get; set; } = new(\"https://a.example/b\"); public System.Text.Json.JsonElement Json { get; set; } }", """
            Link[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("Site.HostNameType == Dns");
            Probe.Filter(rows, "Site.HostNameType", "==", UriHostNameType.Dns);
            Probe.Filter(rows, "Json.ValueKind", "==", System.Text.Json.JsonValueKind.Undefined);
            """).Run().Should().Equal("Site.HostNameType == Dns -> 1", "Json.ValueKind == Undefined -> 1");

    [Fact]
    public void an_entity_with_ordinary_framework_members_has_no_report()
        => TestApp.Of("""
            public class Row
            {
                public int Id { get; set; } = 1;
                public Uri? Site { get; set; }
                public Version? Version { get; set; }
                public System.IO.Stream? Stream { get; set; }
                public Exception? Error { get; set; }
                public Type? Type { get; set; }
                public Func<int>? Function { get; set; }
                public System.Globalization.CultureInfo? Culture { get; set; }
                public System.Net.IPAddress? Address { get; set; }
                public System.Threading.Tasks.Task<Row>? Task { get; set; }
                public System.Text.Json.JsonDocument? Json { get; set; }
                public System.Security.Claims.ClaimsPrincipal? User { get; set; }
                public ReadOnlyMemory<byte> Memory { get; set; }
                public Dictionary<string, List<Row>>? Map { get; set; }
                public IQueryable<Row>? Query { get; set; }
                public System.Numerics.Vector3 Vector { get; set; }
                public Half Half { get; set; }
            }
            """, """Console.WriteLine(new[] { new Row() }.ApplyQueryKitFilter("Id == 1").Count());""").Run().Should().Equal("1");

    [Fact]
    public void the_walk_describes_a_framework_type_and_stops_at_its_members()
    {
        var lines = TestApp.Of("""
            public class Order { public int Id { get; set; } = 1; }
            public class Link { public Uri Site { get; set; } = new("https://a.example/b"); public Dictionary<string, Order> Orders { get; set; } = []; public System.Globalization.CultureInfo Culture { get; set; } = null!; }
            """, """
            Link[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("Site.Host == \"a\"");
            Probe.Filter(rows, "Site.Host", "==", "a.example");
            Probe.Filter(rows, "Site.Host.Length", "==", 9);
            Probe.Members<Order>();
            Probe.Members<System.Globalization.NumberFormatInfo>();
            """).Run();

        lines[..3].Should().Equal("Site.Host == a.example -> 1", "Site.Host.Length == 9 -> 1", "members of Order -> Id");
        lines[3].Should().Contain(Missing);
    }

    [Fact]
    public void a_generic_type_that_the_source_names_has_a_shape_at_any_depth()
    {
        var lines = TestApp.Of("""
            public class Leaf { public int Id { get; set; } = 1; }
            public class Node<T> where T : new() { public T V { get; set; } = new(); }
            """, """
            Node<Node<Node<Node<Node<Node<Node<Leaf>>>>>>>[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("V.V.V.V.V.V.V.Id == 1");
            Probe.Filter(rows, "V.V.V.V.V.V.V.Id", "==", 1);
            """).Run();

        lines.Should().Equal("V.V.V.V.V.V.V.Id == 1 -> 1");
    }

    [Fact]
    public void a_list_of_anonymous_objects()
    {
        var lines = TestApp.Of("public enum Size { Small, Large }", """
            var rows = new[] { 1, 9 }.Select(i => new { Age = i, Name = "n" + i, Size = (Size?)Size.Large, Kid = new { Tag = "t" + i }, Kids = new[] { new { Z = i } }.ToList() }).ToArray();
            _ = rows.ApplyQueryKitFilter("Age > 5");
            Probe.Filter(rows, "Age", ">", 5);
            Probe.Filter(rows, "Name", "==", "n1");
            Probe.Filter(rows, "Size", "==", Size.Large);
            Probe.Filter(rows, "Kid.Tag", "==", "t9");
            Probe.Filter(rows, "Kids.Z", ">", 5);
            Probe.Sort(rows, "Age");
            """).Run();

        lines.Should().Equal("Age > 5 -> 1", "Name == n1 -> 1", "Size == Large -> 2", "Kid.Tag == t9 -> 1", "Kids.Z > 5 -> 1", "sort Age -> 9 1");
    }

    [Fact]
    public void a_package_that_was_built_with_an_older_version_of_the_interface()
    {
        BuiltApp Contracts(string version) => new TestApp("public interface IRepository<T> where T : class { int Count(); }")
            { Name = "Contracts", Version = version, RunsGenerator = false }.Build();
        var current = Contracts("2.0.0.0");
        var package = new TestApp("""
            public class Order { public int Id { get; set; } = 1; }
            public class Orders(IRepository<Order> orders) { public int Count() => orders.Count(); }
            """) { Name = "Package", RunsGenerator = false, References = [Contracts("1.0.0.0")] }.Build();
        var infrastructure = new TestApp("""
            public class Repository<T> : IRepository<T> where T : class, new() { public int Count() => new[] { new T() }.ApplyQueryKitFilter("Id == 1").Count(); }
            """) { Name = "Infrastructure", References = [current] }.Build();
        var app = (TestApp.Of("", """
            var type = typeof(Orders).GetConstructors()[0].GetParameters()[0].ParameterType.GetGenericArguments();
            Console.WriteLine(((Orders)Activator.CreateInstance(typeof(Orders), Activator.CreateInstance(typeof(Repository<>).MakeGenericType(type)))!).Count());
            """) with { References = [current, infrastructure, package] }).Build();

        app.Reports.Should().BeEmpty();
        app.Run(current).Should().Equal("1");
    }

    [Fact]
    public void two_libraries_with_one_method_name_behind_extern_aliases()
    {
        BuiltApp Library(string name) => new TestApp($$"""
            [assembly: QueryKitType(typeof(Lib.{{name}}Own))]
            namespace Lib;
            public class {{name}}Own { public int Id { get; set; } = 1; }
            public static class Ext { public static int Search<T>(IEnumerable<T> rows) where T : class => rows.ApplyQueryKitFilter("Id == 1").Count(); }
            """) { Name = name }.Build() with { Aliases = [name] };
        var app = TestApp.Of("""
            extern alias One; extern alias Two;
            public class Order { public int Id { get; set; } = 1; }
            public class Item { public int Id { get; set; } = 1; }
            """, """
            Console.WriteLine(One::Lib.Ext.Search([new Order()]) + Two::Lib.Ext.Search([new Item()]));
            Probe.Members(typeof(One::Lib.OneOwn));
            """) with { References = [Library("One"), Library("Two")] };

        app.Run().Should().Equal("2", "members of OneOwn -> Id");
    }

    [Fact]
    public void an_open_type_parameter_that_no_caller_closes_has_no_report()
    {
        var library = new TestApp("""public static class Ext { public static int Search<T>(IEnumerable<T> rows) where T : class => rows.ApplyQueryKitFilter("Id == 1").Count(); }""") { Name = "Lib" }.Build();

        library.Reports.Should().BeEmpty();
    }
}
