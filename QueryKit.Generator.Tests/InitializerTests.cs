namespace QueryKit.Generator.Tests;

/// <summary>Lookups while the initializer of a referenced assembly still runs on another thread (section 3.5 of the design).</summary>
public class InitializerTests
{
    // The initializer that opens the gate goes on when the reader has an answer, or after two seconds, because a correct reader waits for it.
    private static readonly BuiltApp Gate = new TestApp("""
        using System.Threading;
        public static class Gate
        {
            private static readonly ManualResetEventSlim Opened = new();
            private static Thread? _reader;

            public static void Read(Action read)
            {
                _reader = new Thread(() => { Opened.Wait(); read(); });
                _reader.Start();
            }

            public static void Open()
            {
                Opened.Set();
                _reader!.Join(TimeSpan.FromSeconds(2));
            }

            public static void Finish() => _reader!.Join();
        }
        """) { Name = "Gate", RunsGenerator = false }.Build();

    [Fact]
    public void a_type_whose_registration_waits_for_an_initializer_that_filters()
    {
        var domain = new TestApp("""
            [assembly: QueryKitType(typeof(Seed))]
            public class Order { public int Id { get; set; } }
            public class Seed { public int Id { get; set; } }
            static class Startup
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Run()
                {
                    Probe.Members<Seed>();
                    Gate.Open();
                }
            }
            """) { Name = "Domain", References = [Gate] }.Build();
        var other = new TestApp("public class Zone { public int Id { get; set; } }") { Name = "Other", RunsGenerator = false }.Build();
        var shared = new TestApp("""
            [assembly: QueryKitType(typeof(Order)), QueryKitType(typeof(Zone))]
            public static class Shared { public static void Start() { } }
            """) { Name = "Shared", References = [domain, other] }.Build();
        var app = TestApp.Of("", """
            Gate.Read(() => Probe.Members<Zone>());
            Load();
            Gate.Finish();

            // The runtime can load Shared when it compiles the method that calls it.
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            static void Load() => Shared.Start();
            """) with { References = [Gate, domain, other, shared] };

        app.Run().Should().Equal("members of Seed -> Id", "members of Zone -> Id");
    }

    [Fact]
    public void a_source_that_the_initializer_of_another_source_has_not_added_yet()
    {
        var domain = new TestApp("public class Order { public int Id { get; set; } }") { Name = "Domain", RunsGenerator = false }.Build();
        var deep = new TestApp("[assembly: QueryKitType(typeof(Order))] public class Deep;") { Name = "Deep", References = [domain] }.Build();
        var shared = new TestApp("""
            [assembly: QueryKitType(typeof(Seed))]
            public class Seed { public int Id { get; set; } }
            public static class Shared { public static void Start() { } }
            static class Startup
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Run()
                {
                    Probe.Members<Seed>();
                    Gate.Open();
                }
            }
            """) { Name = "Shared", References = [Gate, deep] }.Build();
        var app = TestApp.Of("", """
            Gate.Read(() => Probe.Members<Order>());
            Load();
            Gate.Finish();

            // The runtime can load Shared when it compiles the method that calls it.
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            static void Load() => Shared.Start();
            """) with { References = [Gate, domain, shared] };

        app.Run().Should().Equal("members of Seed -> Id", "members of Order -> Id");
    }

    [Theory]
    [InlineData("", "members of Seed -> QueryKitMetadataException")]
    [InlineData("QueryKit.Generated.AppShapes.Load();", "members of Seed -> Id")]
    public void an_app_that_filters_in_its_own_initializer_loads_its_shapes_first(string first, string expected)
    {
        var app = TestApp.Of($$"""
            [assembly: QueryKitType(typeof(Seed))]
            public class Seed { public int Id { get; set; } }
            static class Startup
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Run() { {{first}} Probe.Members<Seed>(); }
            }
            """, "Probe.Members<Seed>();");

        var lines = app.Run();

        lines.Should().HaveCount(2).And.HaveElementAt(1, "members of Seed -> Id");
        lines[0].Should().StartWith(expected);
    }

    [Fact]
    public void two_threads_start_two_assemblies_that_wait_for_each_other()
    {
        var domain = new TestApp("""
            [assembly: QueryKitType(typeof(Seed))]
            public class Order { public int Id { get; set; } }
            public class Seed { public int Id { get; set; } }
            public static class Domain { public static void Start() { } }
            static class Startup
            {
                [System.Runtime.CompilerServices.ModuleInitializer]
                internal static void Run()
                {
                    Gate.Open();
                    Probe.Members<Seed>();
                    Probe.Members<Order>();
                }
            }
            """) { Name = "Domain", References = [Gate] }.Build();
        var shared = new TestApp("""
            [assembly: QueryKitType(typeof(Order))]
            public static class Shared { public static void Start() { } }
            """) { Name = "Shared", References = [domain] }.Build();

        // The static constructor in Shared registers Order, so it waits for Domain. The filter in Domain runs Shared as a source.
        // The runtime breaks this cycle, so the initializer goes on without the shape of Order.
        var app = TestApp.Of("", """
            Gate.Read(static () => Shared.Start());
            Load();
            Gate.Finish();
            Read();

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            static void Load() => Domain.Start();

            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            static void Read() => Probe.Members<Order>();
            """) with { References = [Gate, domain, shared] };

        var lines = app.Run();
        lines.Should().HaveCount(3).And.HaveElementAt(0, "members of Seed -> Id").And.HaveElementAt(2, "members of Order -> Id");
        lines[1].Should().StartWith("members of Order -> QueryKitMetadataException");
    }
}
