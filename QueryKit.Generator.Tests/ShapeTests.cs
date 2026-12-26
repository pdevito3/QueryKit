namespace QueryKit.Generator.Tests;

/// <summary>What a shape holds (section 3.2 of the design).</summary>
public class ShapeTests
{
    [Fact]
    public void reads_every_kind_of_member()
    {
        var lines = TestApp.Of("""
            public enum Size { Small, Large }
            public class Address { public string City { get; set; } = ""; public int Zip; }
            public class Order
            {
                public int Id { get; set; }
                public decimal Total { get; set; }
                public string? Note { get; set; }
                public Size Size { get; set; }
                public Size? MaybeSize { get; set; }
                public DateTime Made { get; set; }
                public Guid? Key { get; set; }
                public Address Address { get; set; } = new();
                public Address? Other { get; set; }
                public (int Low, int High) Range { get; set; }
            }
            """, """
            Order[] rows =
            [
                new() { Id = 1, Total = 2.5m, Size = Size.Large, Made = new(2020, 1, 2), Address = new() { City = "Oslo", Zip = 5 }, Range = (1, 2) },
                new() { Id = 2, Note = "x", MaybeSize = Size.Large, Key = Guid.Empty, Other = new() }
            ];
            _ = rows.ApplyQueryKitFilter("Id > 0");
            Probe.Filter(rows, "Id", ">", 1);
            Probe.Filter(rows, "total", "<=", 2.5m);
            Probe.Filter(rows, "Note", "==", "x");
            Probe.Filter(rows, "Note", "!=", null);
            Probe.Filter(rows, "Size", "==", Size.Large);
            Probe.Filter(rows, "Size", ">", Size.Small);
            Probe.Filter(rows, "MaybeSize", "==", Size.Large);
            Probe.Filter(rows, "MaybeSize", "==", null);
            Probe.Filter(rows, "Made", ">=", new DateTime(2020, 1, 1));
            Probe.Filter(rows, "Made.Year", "==", 2020);
            Probe.Filter(rows, "Key", "!=", null);
            Probe.Filter(rows, "Address.City", "==", "Oslo");
            Probe.Filter(rows, "Address.Zip", "==", 5);
            Probe.Filter(rows, "Other", "==", null);
            Probe.Filter(rows, "Range.Item2", "==", 2);
            Probe.Sort(rows, "Total");
            Probe.Sort(rows, "Note");
            Probe.Sort(rows, "MaybeSize");
            Probe.AllowsNull<Order>("Note");
            Probe.AllowsNull<Order>("Address");
            Probe.AllowsNull<Order>("Id");
            """).Run();

        lines.Should().Equal(
            "Id > 1 -> 1",
            "total <= 2.5 -> 2",
            "Note == x -> 1",
            "Note != null -> 1",
            "Size == Large -> 1",
            "Size > Small -> InvalidOperationException: no operator",
            "MaybeSize == Large -> 1",
            "MaybeSize == null -> 1",
            "Made >= 01/01/2020 00:00:00 -> 1",
            "Made.Year == 2020 -> 1",
            "Key != null -> 1",
            "Address.City == Oslo -> 1",
            "Address.Zip == 5 -> 1",
            "Other == null -> 1",
            "Range.Item2 == 2 -> 1",
            "sort Total -> 2.5 0",
            "sort Note -> x null",
            "sort MaybeSize -> Large null",
            "Note allows null -> True",
            "Address allows null -> False",
            "Id allows null -> False");
    }

    [Fact]
    public void HasConversion_string_uses_the_string_constructor()
    {
        var lines = TestApp.Of("""
            public class Email(string value) { public string Value { get; } = value; public override string ToString() => $"<{Value}>"; }
            public readonly record struct Code(string Value) { public override string ToString() => $"<{Value}>"; }
            public class Plain { public string Value { get; set; } = ""; }
            public class Hidden { internal Hidden(string value) => Value = value; public string Value { get; } }
            public class Person
            {
                public Email Email { get; set; } = new("a");
                public Code Code { get; set; }
                public Code? Old { get; set; }
                public Plain Plain { get; set; } = new();
                public Hidden? Hidden { get; set; }
            }
            """, """
            _ = Array.Empty<Person>().ApplyQueryKitFilter("Email == \"a\"", new QueryKitConfiguration(config => config.Property<Person>(x => x.Email).HasConversion<string>()));
            Probe.Construct<Email>("a");
            Probe.Construct<Code>("b");
            Probe.Construct<Plain>("c");
            Probe.Construct<Hidden>("d");
            """).Run();

        lines.Should().Equal("new Email('a') -> <a>", "new Code('b') -> <b>", "new Plain('c') -> no constructor", "new Hidden('d') -> no constructor");
    }

    [Fact]
    public void HasConversion_to_an_enum_makes_a_reader_for_the_enum()
    {
        var lines = TestApp.Of("""
            public enum Level { Low, High }
            public class Item { public int Rank { get; set; } }
            """, """
            _ = Array.Empty<Item>().ApplyQueryKitFilter("Rank == 1", new QueryKitConfiguration(config => config.Property<Item>(x => x.Rank).HasConversion<Level>()));
            Probe.Read<Level>("High");
            """).Run();

        lines.Should().Equal("read 'High' -> High");
    }

    [Fact]
    public void an_enum_reads_a_name_with_the_right_case_or_a_number()
    {
        var lines = TestApp.Of("""
            public enum Size { Small, Large }
            public class Item { public Size Size { get; set; } }
            """, """
            _ = Array.Empty<Item>().ApplyQueryKitFilter("Size == Large");
            Probe.Read<Size>("Large");
            Probe.Read<Size>("large");
            Probe.Read<Size>("1");
            """).Run();

        lines.Should().Equal("read 'Large' -> Large", "read 'large' -> refused", "read '1' -> Large");
    }

    [Fact]
    public void a_nullable_value_has_HasValue_and_Value()
    {
        var lines = TestApp.Of("""
            public class Item { public int? Rank { get; set; } public DateTime? Made { get; set; } }
            """, """
            Item[] rows = [new() { Rank = 3, Made = new(2020, 1, 1) }, new()];
            _ = rows.ApplyQueryKitFilter("Rank == 1");
            Probe.Filter(rows, "Rank.HasValue", "==", true);
            Probe.Filter(rows[..1], "Rank.Value", ">", 2);
            Probe.Filter(rows[..1], "Made.Value.Year", "==", 2020);
            """).Run();

        lines.Should().Equal("Rank.HasValue == True -> 1", "Rank.Value > 2 -> 1", "Made.Value.Year == 2020 -> 1");
    }

    [Fact]
    public void a_collection_has_any_all_count_and_contains()
    {
        var lines = TestApp.Of("""
            public class Kid { public int Age { get; set; } public string? Name { get; set; } }
            public class Person
            {
                public List<Kid> Kids { get; set; } = [];
                public string[] Tags { get; set; } = [];
                public IEnumerable<int> Scores { get; set; } = [];
                public IReadOnlyCollection<int?> Marks { get; set; } = [];
                public System.Collections.Immutable.ImmutableArray<int> Fixed { get; set; } = [];
            }
            """, """
            Person[] rows =
            [
                new() { Kids = [new() { Age = 3, Name = "a" }, new() { Age = 12 }], Tags = ["x", "y"], Scores = [1, 2], Marks = [1, null], Fixed = [4] },
                new() { Kids = [new() { Age = 12 }], Tags = ["x"], Scores = [2], Marks = [1] }
            ];
            _ = rows.ApplyQueryKitFilter("Kids.Age > 1");
            Probe.Members<Person>();
            Probe.Filter(rows, "Kids.Age", ">", 11);
            Probe.All(rows, "Kids.Age", ">", 11);
            Probe.Filter(rows, "Kids.Name", "==", "a");
            Probe.Filter(rows, "Tags", "==", "y");
            Probe.All(rows, "Tags", "==", "x");
            Probe.Filter(rows, "Scores", "<", 2);
            Probe.Filter(rows, "Marks", "==", 1);
            Probe.All(rows, "Marks", "==", 1);
            Probe.Count(rows, "Kids");
            Probe.Count(rows, "Scores");
            Probe.Sort(rows, "Tags.Length");
            Probe.Sort(rows, "Kids.Count");
            Kid[] kids = [new() { Age = 3 }, new() { Age = 12 }];
            Probe.In(kids, "Age", 3, 4);
            """).Run();

        lines.Should().Equal(
            "members of Person -> Kids Tags Scores Marks Fixed",
            "Kids.Age > 11 -> 2",
            "Kids.Age %> 11 -> 1",
            "Kids.Name == a -> 1",
            "Tags == y -> 1",
            "Tags %== x -> 1",
            "Scores < 2 -> 1",
            "Marks == 1 -> 2",
            "Marks %== 1 -> 1",
            "count Kids -> 2 1",
            "count Scores -> 2 1",
            "sort Tags.Length -> 2 1",
            "sort Kids.Count -> 2 1",
            "Age ^^ [3, 4] -> 1");
    }

    [Fact]
    public void a_path_goes_through_two_and_three_collections()
    {
        var lines = TestApp.Of("""
            public class Toy { public int Price { get; set; } public string[] Colors { get; set; } = []; }
            public class Kid { public List<Toy> Toys { get; set; } = []; }
            public class Person { public Kid[] Kids { get; set; } = []; }
            """, """
            Person[] rows = [new() { Kids = [new() { Toys = [new() { Price = 5, Colors = ["red"] }] }] }, new()];
            _ = rows.ApplyQueryKitFilter("Kids.Toys.Price > 1");
            Probe.Filter(rows, "Kids.Toys.Price", ">", 4);
            Probe.Filter(rows, "Kids.Toys.Colors", "==", "red");
            """).Run();

        lines.Should().Equal("Kids.Toys.Price > 4 -> 1", "Kids.Toys.Colors == red -> 1");
    }

    [Fact]
    public void calls_the_operators_that_a_type_declares()
    {
        var lines = TestApp.Of("""
            public readonly record struct Money(decimal Amount)
            {
                public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);
                public static bool operator >(Money a, Money b) => a.Amount > b.Amount;
                public static bool operator <(Money a, Money b) => a.Amount < b.Amount;
                public static implicit operator Money(int amount) => new(amount);
                public override string ToString() => $"${Amount}";
            }
            public record Tag(string Name) { public override string ToString() => Name; }
            public class Item { public Money Price { get; set; } public Money? Old { get; set; } public Tag Tag { get; set; } = new("t"); }
            """, """
            Item[] rows = [new() { Price = new(5) }, new() { Price = new(9), Old = new(5) }];
            _ = rows.ApplyQueryKitFilter("Price.Amount > 1");
            Probe.Operator<Money, Money, Money>(new(2), ExpressionType.Add, new(3));
            Probe.Operator<Money, Money, bool>(new(2), ExpressionType.GreaterThan, new(3));
            Probe.Operator<Tag, Tag, bool>(new("t"), ExpressionType.Equal, new("t"));
            Probe.Filter(rows, "Price", ">", new Money(5));
            Probe.Filter(rows, "Price", "==", new Money(5));
            Probe.Filter(rows, "Price", ">=", new Money(5));
            Probe.Filter(rows, "Old", "==", new Money(5));
            Probe.Filter(rows, "Price.Amount", ">", 5m);
            Probe.Filter(rows[1..], "Old.Value.Amount", "==", 5m);
            """).Run();

        lines.Should().Equal(
            "$2 Add $3 -> $5",
            "$2 GreaterThan $3 -> False",
            "t Equal t -> True",
            "Price > $5 -> 1",
            "Price == $5 -> 1",
            "Price >= $5 -> InvalidOperationException: no operator",
            "Old == $5 -> 1",
            "Price.Amount > 5 -> 1",
            "Old.Value.Amount == 5 -> 1");
    }

    [Fact]
    public void reads_the_result_of_an_operator_when_no_property_has_its_type()
    {
        var app = TestApp.Of("""
            public class Money(int n)
            {
                public int N => n;
                public static Sum operator +(Money a, Money b) => new(a.N + b.N);
            }
            public class Sum(int n)
            {
                public int N => n;
                public static bool operator >(Sum a, Money b) => a.N > b.N;
                public static bool operator <(Sum a, Money b) => a.N < b.N;
            }
            public abstract class Amount(int n)
            {
                public int N => n;
                public static Amount operator +(Amount a, Amount b) => new Fee(a.N + b.N);
                public static bool operator >(Amount a, Amount b) => a.N > b.N;
                public static bool operator <(Amount a, Amount b) => a.N < b.N;
            }
            public class Fee(int n) : Amount(n);
            public class Item { public int Id { get; set; } public Money Price { get; set; } = new(2); public Fee Fee { get; set; } = new(1); public Fee Tax { get; set; } = new(0); }
            """, """
            Item[] rows = [new() { Id = 1 }, new() { Id = 2, Tax = new(1) }];
            Console.WriteLine(rows.ApplyQueryKitFilter("(Price + Price) > Price").Count());
            Console.WriteLine(rows.ApplyQueryKitFilter("(Fee + Tax) > Fee").Single().Id);
            """).Build();

        app.Reports.Should().BeEmpty();
        app.Run().Should().Equal("2", "2");
    }

    [Fact]
    public void finds_a_SoundsLike_method_for_a_context_that_only_run_time_code_names()
    {
        var data = new TestApp("""
            public class BaseDb { public static string SoundsLike(string text) => text; }
            public class AppDb : BaseDb { public static new string SoundsLike(string text) => text.ToLower(); }
            public class ChildDb : AppDb;
            public static class Functions { public static int SoundsLike(string text) => text.Length; }
            public class Tenant<T> { public static string SoundsLike(string text) => typeof(T).Name + text; }
            public class Instance { public string SoundsLike(string text) => text; }
            """) { Name = "Data", RunsGenerator = false }.Build();
        var lines = (TestApp.Of("""
            [assembly: QueryKitType(typeof(Tenant<int>))]
            public class LocalDb { public static string SoundsLike(string text) => text + "!"; }
            public class Order { public string Name { get; set; } = ""; }
            """, """
            _ = Array.Empty<Order>().ApplyQueryKitFilter("Name ~~ \"a\"", new QueryKitConfiguration(config => config.DbContextType = new AppDb().GetType()));
            foreach (var context in (Type[])[typeof(LocalDb), typeof(AppDb), typeof(BaseDb), typeof(ChildDb), typeof(Functions), typeof(Tenant<int>), typeof(Tenant<long>), typeof(Instance)])
            {
                Probe.SoundsLike(context, "Ab");
            }
            """) with { References = [data] }).Run();

        lines.Should().Equal(
            "LocalDb.SoundsLike('Ab') -> Ab!",
            "AppDb.SoundsLike('Ab') -> ab",
            "BaseDb.SoundsLike('Ab') -> Ab",
            "ChildDb.SoundsLike('Ab') -> no method",
            "Functions.SoundsLike('Ab') -> 2",
            "Tenant`1.SoundsLike('Ab') -> Int32Ab",
            "Tenant`1.SoundsLike('Ab') -> no method",
            "Instance.SoundsLike('Ab') -> no method");
    }

    [Fact]
    public void members_have_the_order_of_v1_and_leave_out_what_v1_cannot_read()
    {
        var lines = TestApp.Of("""
            public class Base { public int InBase { get; set; } public int Twice { get; set; } public int BaseField; }
            public class Row : Base
            {
                public int Field;
                public int B { get; set; }
                public int A { get; set; }
                public new string Twice { get; set; } = "";
                public int WriteOnly { set { } }
                public int PrivateGet { private get; set; }
                public static int Static { get; set; }
                internal int Internal { get; set; }
                public int this[int i] => i;
                public int @class { get; set; }
            }
            """, """
            Row[] rows = [new() { A = 1, Twice = "own" }];
            _ = rows.ApplyQueryKitFilter("A > 1");
            Probe.Members<Row>();
            Probe.Fields<Row>();
            Probe.Filter(rows, "twice", "==", "own");
            Probe.Filter(rows, "class", "==", 0);
            """).Build();

        lines.Places.Should().Equal("QK004 App.cs(9): PrivateGet");
        lines.Run().Should().Equal("members of Row -> B A Twice class InBase Field BaseField", "fields of Row -> Field BaseField", "twice == own -> 1", "class == 0 -> 1");
    }

    [Fact]
    public void compiles_with_warnings_as_errors_against_obsolete_and_experimental_code()
    {
        var lines = TestApp.Of("""
            #pragma warning disable CS0618, CS0619, CS0612, OLD1, OLD2, EXP1, EXP2
            public class Row
            {
                [Obsolete("no", true)] public int Hard { get; set; } = 1;
                [Obsolete] public int Soft { get; set; } = 1;
                [Obsolete("x", DiagnosticId = "OLD1")] public int Custom { get; set; } = 1;
                [Obsolete("x", true, DiagnosticId = "OLD2")] public int HardCustom { get; set; } = 1;
                [System.Diagnostics.CodeAnalysis.Experimental("EXP1")] public int Trial { get; set; } = 1;
                public int Getter { [Obsolete("no", true)] get; set; } = 1;
                public Lab Lab { get; set; } = new();
            }
            [System.Diagnostics.CodeAnalysis.Experimental("EXP2")] public class Lab { public int Id { get; set; } = 1; }
            #pragma warning restore
            """, """
            Row[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("Soft == 1");
            foreach (var name in (string[])["Hard", "Soft", "Custom", "HardCustom", "Trial", "Getter", "Lab.Id"])
            {
                Probe.Filter(rows, name, "==", 1);
            }
            """).Run();

        lines.Should().Equal("Hard == 1 -> 1", "Soft == 1 -> 1", "Custom == 1 -> 1", "HardCustom == 1 -> 1", "Trial == 1 -> 1", "Getter == 1 -> 1", "Lab.Id == 1 -> 1");
    }

    [Fact]
    public void an_interface_has_only_the_members_that_it_declares_as_in_v1()
    {
        var lines = TestApp.Of("""
            public interface IHasId { int Id { get; } }
            public interface IOrder : IHasId { string Name { get; } }
            public class Order : IOrder { public int Id => 1; public string Name => "a"; }
            public class Holder { public IOrder Item { get; set; } = new Order(); }
            """, """
            Holder[] rows = [new()];
            _ = rows.ApplyQueryKitFilter("Item.Name == \"a\"");
            Probe.Filter(rows, "Item.Name", "==", "a");
            Probe.Filter(rows, "Item.Id", "==", 1);
            """).Run();

        lines.Should().Equal("Item.Name == a -> 1", "Item.Id == 1 -> InvalidOperationException: unknown property Id");
    }

    [Fact]
    public void the_generated_code_needs_no_more_than_CSharp_11()
    {
        var lines = (TestApp.Of("""
            using System; using System.Linq; using QueryKit; using QueryKit.Generator.Tests;
            public readonly struct Cents { public Cents(int value) { Value = value; } public int Value { get; } }
            public class Order { public Cents Price { get; set; } public int[] Ids { get; set; } = new[] { 1 }; }
            """, """
            var rows = new[] { new Order() };
            _ = rows.ApplyQueryKitFilter("Price.Value == 1");
            _ = rows.Select(x => new { x.Price, x.Ids }).ToArray().ApplyQueryKitFilter("Ids == 1");
            Probe.Filter(rows, "Price.Value", "==", 0);
            """) with { Language = Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp11 }).Run();

        lines.Should().Equal("Price.Value == 0 -> 1");
    }
}
