namespace QueryKit.Generator.Tests;

using Microsoft.CodeAnalysis;

/// <summary>An app whose projects hold the entity, the open interface, its implementation, and the start of the app (section 3.3 of the design).</summary>
public class ArchitectureTests
{
    private const string Repository = "public interface IRepository<T> where T : class { int Count(string filter); }";

    private const string Service = "public class Service(IRepository<Order> orders) { public int Run() => orders.Count(\"Id == 1\"); }";

    // The use is only in a method body, and Order is in no signature.
    private const string HiddenUse = "public class Service(IServiceProvider all) { public int Run() => ((IRepository<Order>)all.GetService(typeof(IRepository<Order>))!).Count(\"Id == 1\"); }";

    private const string Infrastructure = """
        public class Repository<T> : IRepository<T>, IServiceProvider where T : class, new()
        {
            public int Count(string filter) => new[] { new T() }.ApplyQueryKitFilter(filter).Count();
            public object GetService(Type type) => this;
        }
        """;

    private const string Main = "Probe.Members<Order>();";

    private static readonly BuiltApp Domain =
        new TestApp("public class Order { public int Id { get; set; } = 1; }") { Name = "Domain", RunsGenerator = false }.Build();

    private static BuiltApp Application(string source) => new TestApp(source) { Name = "Application", RunsGenerator = false, References = [Domain] }.Build();

    private static TestApp App(BuiltApp application, string types = "", string main = Main, params string[] reports)
    {
        var infrastructure = new TestApp(Infrastructure) { Name = "Infrastructure", References = [application, Domain] }.Build();
        infrastructure.Places.Should().Equal(reports);
        return TestApp.Of(types, main) with { References = [Domain, application, infrastructure] };
    }

    [Theory]
    [InlineData(Service)]
    [InlineData("public class Service { public int Run(string filter, Func<IRepository<Order>[]> orders) => 1; }")]
    [InlineData("public class Service { public IRepository<Order>? Orders { get; set; } }")]
    [InlineData("public abstract class Service { protected IRepository<Order>? Orders; }")]
    [InlineData("internal class Service { public Service(IRepository<Order> orders) => orders.Count(\"Id == 1\"); }")]
    [InlineData("public static class Service { public static IRepository<Order>? Get() => null; }")]
    [InlineData("public interface IOrders : IRepository<Order>;")]
    [InlineData("public abstract class Base<T>; public abstract class Orders : Base<IRepository<Order>>;")]
    [InlineData("public class Service<T> where T : IRepository<Order>;")]
    [InlineData("public class Outer { public class Service(IRepository<Order> orders) { public object Get() => orders; } }")]
    public void a_signature_of_another_project_names_the_type(string use)
        => App(Application(Repository + use)).Run().Should().Equal("members of Order -> Id");

    [Fact]
    public void a_signature_of_a_project_that_does_not_have_the_interface()
    {
        var contracts = new TestApp(Repository) { Name = "Contracts", RunsGenerator = false }.Build();
        var services = new TestApp(Service) { Name = "Services", RunsGenerator = false, References = [contracts, Domain] }.Build();
        var app = App(contracts);

        (app with { References = app.References.Add(services) }).Run().Should().Equal("members of Order -> Id");
    }

    [Fact]
    public void a_use_in_a_method_body_of_another_project()
    {
        var application = Application(Repository + HiddenUse);
        const string main = "Console.WriteLine(new Service(new Repository<Order>()).Run());";
        const string hidden = "Console.WriteLine(new Service((IServiceProvider)Activator.CreateInstance(typeof(Repository<>).MakeGenericType(typeof(Order)))!).Run());";

        App(application, main: main).Run().Should().Equal("1");

        var app = App(application, main: hidden).Build();
        app.Places.Should().Equal("QK013");
        app.Reports[0].GetMessage(null).Should().Contain("'Infrastructure' filters or sorts the types that 'IRepository<T>' gets").And.Contain("[assembly: QueryKit.QueryKitType(typeof(YourType))]");

        App(application, "[assembly: QueryKitType(typeof(Order))]", hidden).Run().Should().Equal("1");
    }

    [Fact]
    public void a_generic_method_of_an_interface_in_another_project()
    {
        var application = Application("""
            public interface ILister { int Count<T>(IEnumerable<T> rows) where T : class; }
            public class Service(ILister lister) { public int Run() => lister.Count([new Order()]); }
            """);
        const string lister = "public class Lister : ILister { public int Count<T>(IEnumerable<T> rows) where T : class => rows.ApplyQueryKitFilter(\"Id == 1\").Count(); }";
        TestApp App(string types) => TestApp.Of(types + lister, "Console.WriteLine(new Service(new Lister()).Run());") with { References = [Domain, application] };

        App("").Build().Places.Should().Equal("QK013 App.cs(1): Count");
        App("[assembly: QueryKitType(typeof(Order))]").Run().Should().Equal("1");
    }

    [Fact]
    public void a_signature_names_a_type_that_generated_code_cannot_name()
    {
        var application = Application(Repository + "internal class Hidden { public int Id { get; set; } } internal class Service(IRepository<Hidden> rows) { public object Get() => rows; }");
        var app = App(application, reports: "QK008").Build();

        app.Places.Should().Equal("QK008");
        app.Reports[0].GetMessage(null).Should().Be(
            "The assembly 'Application' can filter or sort 'Hidden', but generated code cannot name it: it is internal to another assembly. Make it public, or make it internal and use InternalsVisibleTo.");
    }

    // A handler gives the page back and filters the rows only.
    private const string Paged = """
        public interface IHandler<TRequest, TResponse> { TResponse Handle(TRequest request); }
        public record Page<T>(List<T> Items);
        public record ListQuery<T>(string Filter);
        """;

    private const string PagedHandler = """
        public class ListHandler<T> : IHandler<ListQuery<T>, Page<T>> where T : class, new()
        {
            public Page<T> Handle(ListQuery<T> query) => new([.. new[] { new T() }.ApplyQueryKitFilter(query.Filter)]);
        }
        """;

    [Fact]
    public void a_page_of_a_private_type_that_no_filter_gets()
    {
        var app = (TestApp.Of(Paged + PagedHandler + """
            public static class Endpoint
            {
                private record Response(int Id);
                public static int Map(Page<Order> page) => new Page<Response>([.. page.Items.Select(order => new Response(order.Id))]).Items.Count;
            }
            """, """Console.WriteLine(Endpoint.Map(new ListHandler<Order>().Handle(new("Id == 1"))));""") with { References = [Domain] }).Build();

        app.Places.Should().Equal("QK010 App.cs(9): Page<Response>");
        app.Reports[0].Severity.Should().Be(DiagnosticSeverity.Info);
        app.Run().Should().Equal("1");
    }

    [Fact]
    public void a_page_of_an_internal_type_in_a_signature_of_another_project()
    {
        var application = Application(Paged + "internal record Row(int Id); internal class Report { public Page<Row> Build() => new([new(1)]); }");
        var infrastructure = new TestApp(PagedHandler) { Name = "Infrastructure", References = [application, Domain] }.Build();
        var app = (TestApp.Of("", """Console.WriteLine(new ListHandler<Order>().Handle(new("Id == 1")).Items.Count);""")
            with { References = [Domain, application, infrastructure] }).Build();

        app.Reports.Select(report => (report.Id, report.Severity)).Should().Equal(("QK008", DiagnosticSeverity.Info));
        app.Run().Should().Equal("1");
    }

    [Fact]
    public void a_reference_has_the_shape_of_a_type_that_the_app_does_not_reference()
    {
        var application = Application(Repository + Service);
        var infrastructure = new TestApp(Infrastructure + "public static class Setup { public static int Run() => new Service(new Repository<Order>()).Run(); }")
            { Name = "Infrastructure", References = [application, Domain] }.Build();
        var app = (TestApp.Of("", "Console.WriteLine(Setup.Run());") with { References = [application, infrastructure] }).Build();

        app.Reports.Should().BeEmpty();
        app.Run(Domain).Should().Equal("1");
    }

    [Fact]
    public void an_app_that_does_not_use_the_repository_of_a_library()
    {
        var application = Application(Repository);
        var infrastructure = new TestApp(Infrastructure + "public class Clock { public int Year => 1970; }") { Name = "Infrastructure", References = [application] }.Build();
        var app = (TestApp.Of("", "Console.WriteLine(new Clock().Year);") with { References = [application, infrastructure] }).Build();

        app.Reports.Select(report => (report.Id, report.Severity)).Should().Equal(("QK013", DiagnosticSeverity.Info));
        app.Run().Should().Equal("1970");
    }

    [Fact]
    public void a_library_that_filters_an_anonymous_type_for_its_callers()
    {
        const string search = "public static class Ext { public static int Search<T>(IEnumerable<T> rows) => rows.Select(row => new { Row = row, Id = 1 }).ApplyQueryKitFilter(\"Id == 1\").Count(); }";
        var library = new TestApp(search) { Name = "Lib" }.Build();

        library.Places.Should().Equal("QK008 App.cs(1): Search");
        library.Reports[0].GetMessage(null).Should().Contain("A project that uses 'Search' can filter or sort").And.Contain("Use a record or a class in place of the anonymous type.");
        TestApp.Of(search, "Console.WriteLine(Ext.Search([1, 2]));").Run().Should().Equal("2");
    }

    [Theory]
    [InlineData("QueryKitExtensions.ApplyQueryKitFilter<Order>(rows, filter)")]
    [InlineData("QueryKitExtensions.ApplyQueryKitFilter(rows, filter)")]
    [InlineData("Ext.Search<Order>(rows, filter)")]
    [InlineData("Ext.Search(rows, filter)")]
    public void only_the_text_of_the_filter_is_dynamic(string call)
        => (TestApp.Of("public static class Ext { public static IEnumerable<T> Search<T>(this IEnumerable<T> rows, string filter) where T : class => rows.ApplyQueryKitFilter(filter); }", $"""
            dynamic filter = "Id == 1";
            List<Order> rows = [new()];
            Console.WriteLine(Enumerable.Count({call}));
            """) with { References = [Domain] }).Run().Should().Equal("1");

    [Fact]
    public void the_type_of_the_rows_is_dynamic()
        => TestApp.Of("public class Row { public int Id { get; set; } }", """
            dynamic rows = new List<Row>();
            _ = QueryKitExtensions.ApplyQueryKitFilter(rows, "Id == 1");
            """).Build().Places.Should().Equal("QK012 App.cs(7): ApplyQueryKitFilter");
}
