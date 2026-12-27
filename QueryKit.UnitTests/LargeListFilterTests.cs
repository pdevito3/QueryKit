namespace QueryKit.UnitTests;

using System.Collections;
using System.Numerics;
using Configuration;
using Exceptions;
using FluentAssertions;
using Generated;
using Memory;

// A large list runs compiled code. tools/diff.sh and QueryKit.AotTests compare the rows and the errors of the two paths, so these
// tests hold what surrounds the test of one row.
public class LargeListFilterTests
{
    private const int Large = RowFilter.MinimumRowsToCompile;

    // One Compile() allocates more than 4 KB, and the steps of this filter less than 1 KB
    [Theory]
    [InlineData(Large, true)]
    [InlineData(Large - 1, false)]
    public void only_a_large_collection_compiles_its_filter(int count, bool compiles)
    {
        var rows = People(count);

        (BytesOfCall(rows) > 4 * 1024).Should().Be(compiles);
        (BytesOfCall(rows.ToArray()) > 4 * 1024).Should().Be(compiles);
        (BytesOfCall(rows.ToHashSet()) > 4 * 1024).Should().Be(compiles);

        static long BytesOfCall(IEnumerable<Person> rows)
        {
            rows.ApplyQueryKitFilter("Age > 5");
            var before = GC.GetAllocatedBytesForCurrentThread();
            rows.ApplyQueryKitFilter("Age > 5");
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Theory]
    [InlineData("Age > 5", true)]
    [InlineData("""Name @=* "N" && Age > 5""", true)]
    [InlineData("(Age + 1) > 5 || twice > 5", true)]
    [InlineData("""Name @=* "N" """, false)]
    [InlineData("""Tags == "a" || Age ^^ [1, 2] && Name ==* "N1" """, false)]
    [InlineData("twice > 5", false)]
    public void a_filter_compiles_only_when_that_makes_a_clause_faster(string filter, bool compiles)
    {
        var config = new QueryKitConfiguration(settings => settings.DerivedProperty<Person>(x => x.Age * 2).HasQueryName("twice"));

        Compiles(RowFilter.Create<Person>(filter, config, compile: true)).Should().Be(compiles);
    }

    [Fact]
    public void compiled_clauses_and_steps_join_as_in_csharp()
    {
        // The first and the third are trees, and the others are steps
        (string Text, Func<Person, bool> Test)[] clauses =
        [
            ("Age > 3", x => x.Age > 3),
            ("Name @=* \"N\"", x => x.Name.StartsWith('n')),
            ("Home.City == \"c1\"", x => x.Home!.City == "c1"),
            ("Tags == \"b2\"", x => x.Tags.Contains("b2"))
        ];
        var rows = Enumerable.Range(0, 16).Select(bits => new Person
        {
            Age = (bits & 1) != 0 ? 4 : 0, Name = (bits & 2) != 0 ? "n" : "x", Home = new Home { City = (bits & 4) != 0 ? "c1" : "c2" }, Tags = (bits & 8) != 0 ? ["b2"] : []
        }).ToList();
        var compared = 0;
        for (var order = 0; order < 256; order++)
        {
            var c = Enumerable.Range(0, 4).Select(i => clauses[order >> 2 * i & 3]).ToArray();
            for (var ops = 0; ops < 8; ops++)
            {
                var (one, two, three) = ((ops & 1) != 0, (ops & 2) != 0, (ops & 4) != 0);
                Same($"(({c[0].Text} {Text(one)} {c[1].Text}) {Text(two)} {c[2].Text}) {Text(three)} {c[3].Text}",
                    x => Join(three, Join(two, Join(one, c[0].Test(x), () => c[1].Test(x)), () => c[2].Test(x)), () => c[3].Test(x)));
                Same($"({c[0].Text} {Text(one)} {c[1].Text}) {Text(two)} ({c[2].Text} {Text(three)} {c[3].Text})",
                    x => Join(two, Join(one, c[0].Test(x), () => c[1].Test(x)), () => Join(three, c[2].Test(x), () => c[3].Test(x))));
                Same($"{c[0].Text} {Text(one)} ({c[1].Text} {Text(two)} ({c[2].Text} {Text(three)} {c[3].Text}))",
                    x => Join(one, c[0].Test(x), () => Join(two, c[1].Test(x), () => Join(three, c[2].Test(x), () => c[3].Test(x)))));
            }
        }

        compared.Should().Be(256 * 8 * 3);

        void Same(string filter, Func<Person, bool> expected)
        {
            rows.Where(RowFilter.Create<Person>(filter, null, compile: true)).Should().Equal(rows.Where(expected), filter);
            compared++;
        }

        static string Text(bool and) => and ? "&&" : "||";
        static bool Join(bool and, bool left, Func<bool> right) => and ? left && right() : left || right();
    }

    // A getter can calculate its value or load it, and it can give another object at each read
    [Theory]
    [InlineData("""Home.City == "c1" """, 2)]
    [InlineData("""Home.City != "c1" """, 2)]
    [InlineData("""Home.City @= "c" """, 2)]
    [InlineData("""Home.City !@= "c" """, 2)]
    [InlineData("Home.City _= Label", 3)]
    [InlineData("Home.Floor > 1", 1)]
    [InlineData("Home.Floor.Value > 1", 1)]
    [InlineData("Home.Floor.HasValue == true", 1)]
    [InlineData("Home.Tags #> 0", 2)]
    [InlineData("Home.Next.Floor != 1", 1)]
    [InlineData("Home.Floor == Home.Next.Floor", 2)]
    [InlineData("(Home.Floor + Home.Next.Floor) > 1", 2)]
    [InlineData("Tags #> 0", 1)]
    public void compiled_code_reads_each_property_on_a_path_one_time(string filter, int reads)
    {
        foreach (var compile in (bool[])[false, true])
        {
            Counted[] rows = [new(new Home { City = "c1", Floor = 2, Tags = ["a"], Next = new Home { Floor = 1 } }), new(new Home()), new(null)];
            _ = (compile ? rows.Where(RowFilter.Create<Counted>(filter, null, compile)) : rows.ApplyQueryKitFilter(filter)).Count();

            rows[0].Reads.Should().Be(reads);
            rows.Should().OnlyContain(row => row.Reads > 0 && row.Reads <= reads);
        }
    }

    [Fact]
    public void a_filter_reads_no_row_before_the_result_is_read()
    {
        var rows = People(Large);

        var filtered = rows.ApplyQueryKitFilter("Age >= 10");
        rows.Clear();
        rows.AddRange(People(12));

        filtered.Select(x => x.Age).Should().Equal(10, 11);
        rows.Add(new Person { Age = 99 });
        filtered.Select(x => x.Age).Should().Equal(10, 11, 99);
    }

    [Fact]
    public void a_large_list_gives_the_rows_in_order_each_time_it_is_read()
    {
        var rows = People(Large);

        var filtered = rows.ApplyQueryKitFilter($"Age < 2 || Age >= {Large - 2}");

        filtered.Select(x => x.Age).Should().Equal(0, 1, Large - 2, Large - 1);
        filtered.Select(x => x.Age).Should().Equal(0, 1, Large - 2, Large - 1);
        filtered.First().Age.Should().Be(0);
        filtered.Count().Should().Be(4);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(Large)]
    public void a_row_that_throws_does_so_when_it_is_read(int count)
    {
        var rows = People(count);
        rows[7] = null!;

        foreach (var filtered in (IEnumerable<Person>[])[rows.ApplyQueryKitFilter("Home.City != \"x\""), rows.ApplyQueryKitFilter("Home.City != Name"), rows.ApplyQueryKitFilter("Age >= 0")])
        {
            using var reader = filtered.GetEnumerator();
            for (var i = 0; i < 7; i++)
            {
                reader.MoveNext().Should().BeTrue();
                reader.Current.Age.Should().Be(i);
            }

            reader.Invoking(x => x.MoveNext()).Should().Throw<NullReferenceException>();
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(Large)]
    public void a_wrong_filter_throws_at_the_call(int count)
    {
        var rows = People(count);

        rows.Invoking(x => x.ApplyQueryKitFilter("Age >")).Should().Throw<ParsingException>();
        rows.Invoking(x => x.ApplyQueryKitFilter("Nope == 1")).Should().Throw<UnknownFilterPropertyException>();
        rows.Invoking(x => x.ApplyQueryKitFilter("Age @= 1")).Should().Throw<ParsingException>();

        // .NET throws an AmbiguousMatchException when a tree compares these two types
        rows.Invoking(x => x.ApplyQueryKitFilter("Total > Small")).Should().Throw<ParsingException>();
    }

    [Fact]
    public void a_null_source_throws_after_the_filter_is_read()
    {
        IEnumerable<Person> rows = null!;

        FluentActions.Invoking(() => rows.ApplyQueryKitFilter("Age >")).Should().Throw<ParsingException>();
        FluentActions.Invoking(() => rows.ApplyQueryKitFilter("Age > 1")).Should().Throw<ArgumentNullException>().WithParameterName("source");
    }

    [Fact]
    public void the_count_of_another_collection_is_not_read()
    {
        new CountThrows(People(3)).ApplyQueryKitFilter("Age > 1").Select(x => x.Age).Should().Equal(2);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(Large)]
    public void a_filter_and_a_sort_work_together(int count)
    {
        var data = new QueryKitData { Filters = "Age < 6 && Name != \"n1\"", SortOrder = "Home.City desc, Age desc" };

        People(count).ApplyQueryKit(data).Select(x => x.Age).Should().Equal(4, 3, 2, 5, 0);
    }

    // The forms that need the most stack for each character. The first compile of a process needs more stack than this shows (design.md 6.3).
    [Theory]
    [InlineData(256)]
    [InlineData(512)]
    [InlineData(1024)]
    public void the_longest_filter_that_compiles_does_not_overflow_the_stack(int kilobytes)
    {
        string[] filters =
        [
            "Age >= 0" + Repeat(" && Age >= 0", 40), "Age < 0" + Repeat(" || Age >= 0", 40), "(Age" + Repeat(",Age", 120) + ") >= 0", "(Maybe" + Repeat("+Age", 120) + ") != Age",
            Repeat("(Age>=0&&(Age<0||", 25) + "Age>=0" + Repeat("))", 25), Repeat("(Maybe!=Age&&(Maybe<Age||", 18) + "Age>=0" + Repeat("))", 18), "Me" + Repeat(".Me", 160) + ".Age>=0"
        ];
        var results = new List<int>();
        var rows = People(100);
        rows.ForEach(x => x.Me = x);
        var thread = new Thread(
            () =>
            {
                foreach (var filter in filters)
                {
                    var test = RowFilter.Create<Person>(filter, new QueryKitConfiguration(settings => settings.MaxTerms = int.MaxValue), compile: true);
                    results.Add(Compiles(test) ? rows.Count(test) : -1);
                }
            },
            kilobytes * 1024);
        thread.Start();
        thread.Join();

        filters.Should().OnlyContain(x => x.Length > 400 && x.Length <= RowFilter.MaximumLengthToCompile);
        results.Should().Equal(100, 100, 100, 100, 100, 100, 100);

        static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));
    }

    [Fact]
    public void a_longer_filter_does_not_compile()
    {
        var filter = "Age >= 0" + string.Concat(Enumerable.Repeat(" && Age >= 0", 10_000));

        var config = new QueryKitConfiguration(settings => (settings.MaxInputLength, settings.MaxTerms) = (int.MaxValue, int.MaxValue));

        var test = RowFilter.Create<Person>(filter, config, compile: true);

        Compiles(test).Should().BeFalse();
        People(3).Count(test).Should().Be(3);
    }

    private static bool Compiles(Func<Person, bool> test) => test.Target is not Step;

    private static List<Person> People(int count)
        => [.. Enumerable.Range(0, count).Select(i => new Person { Name = $"n{i}", Age = i, Tags = ["a"], Home = new Home { City = $"c{i % 5}" } })];

    private sealed class CountThrows(List<Person> rows) : ICollection<Person>, ICollection
    {
        int ICollection<Person>.Count => throw new NotSupportedException();
        int ICollection.Count => throw new NotSupportedException();
        public bool IsReadOnly => true;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public IEnumerator<Person> GetEnumerator() => rows.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Add(Person item) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public bool Contains(Person item) => throw new NotSupportedException();
        public void CopyTo(Person[] array, int index) => throw new NotSupportedException();
        public void CopyTo(Array array, int index) => throw new NotSupportedException();
        public bool Remove(Person item) => throw new NotSupportedException();
    }

    public class Person
    {
        public string Name { get; set; } = "";
        public int Age { get; set; }
        public int? Maybe { get; set; }
        public BigInteger Total { get; set; }
        public byte Small { get; set; }
        public List<string> Tags { get; set; } = [];
        public Home? Home { get; set; }
        public Person? Me { get; set; }
    }

    public class Home
    {
        private string? _city = "";
        private List<string>? _tags;

        internal Action Read { get; set; } = () => { };
        public string? City { get { Read(); return _city; } set => _city = value; }
        public int? Floor { get; set; }
        public List<string>? Tags { get { Read(); return _tags; } set => _tags = value; }
        public Home? Next { get; set; }
    }

    public class Counted(Home? home)
    {
        internal int Reads { get; private set; }
        public string Label { get { Reads++; return "c"; } }
        public List<string> Tags { get { Reads++; return ["a"]; } }

        public Home? Home
        {
            get
            {
                Reads++;
                home?.Read = () => Reads++;
                return home;
            }
        }
    }
}
