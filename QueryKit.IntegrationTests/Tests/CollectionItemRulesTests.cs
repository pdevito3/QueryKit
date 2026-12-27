namespace QueryKit.IntegrationTests.Tests;

using Configuration;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

public class CollectionItemRulesTests : TestBase
{
    private static readonly Guid One = new("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Two = new("bbbbbbbb-0000-0000-0000-000000000002");

    private static readonly Shelf[] Rows =
    [
        new() { Id = 1, Other = "x", Ref = One, Key = One, Tags = ["x", null], Keys = [One, null], Books = [new() { Id = One, Title = null }, new() { Id = new("aaaaaaaa-0000-0000-0000-000000000003"), Title = "x", Key = Two, Pages = [new() { Id = Two, Notes = [new() { Text = "n" }] }] }] },
        new() { Id = 2, Other = "Y", Nick = "y", Flags = [true], Ref = Two, Tags = ["Y"], Keys = [Two], Books = [new() { Id = Two, Title = "Y" }] },
        new() { Id = 3, Other = "x", Flags = [false, true], Tags = [null], Keys = [null], Books = [new() { Id = new("cccccccc-0000-0000-0000-000000000004"), Title = null }] },
        new() { Id = 4, Other = "x" },
    ];

    [Theory]
    [InlineData("""@= "Y" """, 2)]
    [InlineData("""_= "Y" """, 2)]
    [InlineData("""_-= "Y" """, 2)]
    [InlineData("""@=* "y" """, 2)]
    [InlineData("""==* "y" """, 2)]
    [InlineData("""^$* "y" """, 2)]
    [InlineData("""%@= "x" """, 4)]
    [InlineData("""%==* "X" """, 4)]
    [InlineData("""%@=* "y" """, 2, 4)]
    [InlineData("""!@= "Y" """, 1, 3, 4)]
    [InlineData("""!_= "Y" """, 1, 3, 4)]
    [InlineData("""!_-=* "y" """, 1, 3, 4)]
    [InlineData("""!@= "x" """, 2, 3, 4)]
    [InlineData("""!^$* "X" """, 2, 3, 4)]
    [InlineData("""!=* "x" """, 1, 2, 3)]
    [InlineData("""%!=* "x" """, 2, 3, 4)]
    [InlineData("""%!@= "x" """, 1, 2, 3)]
    [InlineData("@= Other", 1, 2)]
    [InlineData("!@= Other", 3, 4)]
    public async Task a_null_text_contains_nothing_and_matches_a_negative_operator(string clause, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches($"Tags {clause}")).Should().Equal(expected);
        (await shelves.Matches($"Books.Title {clause}")).Should().Equal(expected);
    }

    [Theory]
    [InlineData("==* Nick", 2)]
    [InlineData("!=* Nick", 1, 3)]
    [InlineData("%==* Nick", 2, 4)]
    [InlineData("%!=* Nick", 1, 3, 4)]
    [InlineData("^$* Nick", 2)]
    [InlineData("!^$* Nick", 1, 3, 4)]
    [InlineData("%^$* Nick", 2, 4)]
    [InlineData("@=* Nick", 2)]
    [InlineData("== Nick", 1, 3)]
    public async Task a_null_text_does_not_equal_a_null_property_when_case_does_not_matter(string clause, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches($"Tags {clause}")).Should().Equal(expected);
        (await shelves.Matches($"Books.Title {clause}")).Should().Equal(expected);
    }

    [Theory]
    [InlineData("same ^^ [true, false]", 1, 2, 3, 4)]
    [InlineData("same !^^ [true, false]")]
    [InlineData("same ^^ [true]", 3, 4)]
    [InlineData("same !^^ [true]", 1, 2)]
    [InlineData("late ^^ [true, false]", 1, 2, 3, 4)]
    [InlineData("late !^^ [false]", 2, 3, 4)]
    [InlineData("late ^^ Flags", 2, 3)]
    [InlineData("late !^^ Flags", 1, 4)]
    [InlineData("maybe ^^ [true, null]", 2, 3, 4)]
    [InlineData("maybe !^^ [true]", 1, 2)]
    [InlineData("checks ^^ [true, false]", 1, 2, 3)]
    [InlineData("checks !^^ [true, false]", 4)]
    [InlineData("checks %^^ [false]", 3, 4)]
    public async Task a_computed_bool_is_in_a_list(string filter, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches(filter, WithComputedBools(asParameters: false))).Should().Equal(expected);
        (await shelves.Matches(filter, WithComputedBools(asParameters: true))).Should().Equal(expected);
    }

    private static QueryKitConfiguration WithComputedBools(bool asParameters) => new(settings =>
    {
        settings.ParameterizeFilterValues = asParameters;
        settings.DerivedProperty<Shelf>(x => (x.Other == "x") == (x.Id > 1)).HasQueryName("same");
        settings.DerivedProperty<Shelf>(x => x.Id > 1).HasQueryName("late");
        settings.DerivedProperty<Shelf>(x => (x.Nick != null ? (bool?)null : x.Id > 1)!).HasQueryName("maybe");
        settings.DerivedProperty<Shelf>(x => x.Books.Select(b => (b.Title == null) == (b.Id == One))).HasQueryName("checks");
    });

    [Theory]
    [InlineData("""Books.Id == "AAAAAAAA-0000-0000-0000-000000000001" """, 1)]
    [InlineData("""Books.Id != "BBBBBBBB-0000-0000-0000-000000000002" """, 1, 3)]
    [InlineData("""Books.Id %!= "BBBBBBBB-0000-0000-0000-000000000002" """, 1, 3, 4)]
    [InlineData("""Books.Id ^^ ["BBBBBBBB-0000-0000-0000-000000000002"] """, 2)]
    [InlineData("""Books.Id !^^ ["BBBBBBBB-0000-0000-0000-000000000002"] """, 1, 3, 4)]
    [InlineData("""Books.Pages.Id == "BBBBBBBB-0000-0000-0000-000000000002" """, 1)]
    [InlineData("""Books.Key == "BBBBBBBB-0000-0000-0000-000000000002" """, 1)]
    [InlineData("Books.Key == null", 1, 2, 3)]
    [InlineData("Books.Key != null", 1)]
    [InlineData("Books.Key == Key", 2, 3)]
    [InlineData("Books.Id == Key", 1)]
    [InlineData("Books.Id != Key", 1, 2, 3)]
    [InlineData("Books.Id %== Key", 4)]
    [InlineData("Books.Id %!= Key", 2, 3, 4)]
    [InlineData("Books.Id ^$ Key", 1)]
    [InlineData("Books.Id !^$ Key", 2, 3, 4)]
    [InlineData("Books.Key == Ref")]
    [InlineData("Keys == Ref", 1, 2)]
    [InlineData("Keys %== Ref", 2, 4)]
    [InlineData("Keys != Ref", 1, 3)]
    [InlineData("Key == null", 2, 3, 4)]
    [InlineData("Key > null")]
    [InlineData("""Keys == "BBBBBBBB-0000-0000-0000-000000000002" """, 2)]
    [InlineData("Keys ^$ null", 1, 3)]
    [InlineData("""Books.Id @= "bbbb" """, 2)]
    [InlineData("""Books.Pages.Id _= "bbbb" """, 1)]
    [InlineData("""Books.Key !_-= "0002" """, 2, 3, 4)]
    [InlineData("""Keys _= "aaaa" """, 1)]
    public async Task a_guid_in_a_collection_compares_as_a_guid(string filter, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches(filter)).Should().Equal(expected);
    }

    [Theory]
    [InlineData("Ref == Key", 1)]
    [InlineData("Key == Ref", 1)]
    [InlineData("Ref != Key", 2, 3, 4)]
    [InlineData("Ref >= Key", 1)]
    [InlineData("Key !@= Ref", 2, 3, 4)]
    [InlineData("Key ^^ Keys", 1, 3)]
    public async Task a_guid_property_compares_with_a_guid_property(string filter, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches(filter)).Should().Equal(expected);
    }

    [Theory]
    [InlineData("""Key ^^ [null, "aaaaaaaa-0000-0000-0000-000000000001"]""", 1, 2, 3, 4)]
    [InlineData("""Key !^^ [null, "aaaaaaaa-0000-0000-0000-000000000001"]""")]
    [InlineData("""Tags ^^ [null, "Y"]""", 1, 2, 3)]
    [InlineData("""Tags !^^ [null, "x"]""", 2, 4)]
    [InlineData("""Tags %^^ [null, "x"]""", 1, 3, 4)]
    [InlineData("""Tags %!^^ [null, "x"]""", 2)]
    [InlineData("""Tags ^^* [null, "X"]""", 1, 3)]
    [InlineData("""Tags !^^* [null, "Y"]""", 4)]
    [InlineData("""Tags ^^ ["null"]""")]
    [InlineData("Keys ^^ [null]", 1, 3)]
    [InlineData("""Keys %^^ [null, "bbbbbbbb-0000-0000-0000-000000000002"]""", 2, 3, 4)]
    [InlineData("""Books.Title ^^ [null, "Y"]""", 1, 2, 3)]
    [InlineData("""Books.Title !^^ [null, "x"]""", 2, 4)]
    [InlineData("""Books.Title %^^* [null, "X"]""", 1, 3, 4)]
    [InlineData("""Books.Key %^^ [null]""", 2, 3, 4)]
    public async Task a_null_in_a_list_is_a_null_and_not_a_text(string filter, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches(filter)).Should().Equal(expected);
        (await shelves.Matches(filter, new QueryKitConfiguration(config => config.ParameterizeFilterValues = true))).Should().Equal(expected);
    }

    [Fact]
    public async Task only_a_text_operator_reads_the_text_of_a_guid_in_sql()
    {
        await using var shelves = await ShelfContext.Create();

        shelves.Shelves.ApplyQueryKitFilter("""Books.Id == "AAAAAAAA-0000-0000-0000-000000000001" """).ToQueryString().Should().NotContain("::text");
        shelves.Shelves.ApplyQueryKitFilter("""Books.Id @= "aaaa" """).ToQueryString().Should().Contain("::text");
    }

    [Theory]
    [InlineData("""Books.Pages.Notes.Text == "n" """, 1)]
    [InlineData("""Books.Pages.Notes.Text %!= "n" """, 2, 3, 4)]
    [InlineData("Books.Pages.Notes #> 0", 1)]
    public async Task a_path_through_three_collections_reads_every_item(string filter, params int[] expected)
    {
        await using var shelves = await ShelfContext.Create();

        (await shelves.Matches(filter)).Should().Equal(expected);
    }

    private sealed class ShelfContext(DbContextOptions options) : DbContext(options)
    {
        private static readonly SemaphoreSlim Lock = new(1);

        public DbSet<Shelf> Shelves => Set<Shelf>();

        public static async Task<ShelfContext> Create()
        {
            var shared = new TestingServiceScope().DbContext().Database.GetConnectionString();
            var own = new NpgsqlConnectionStringBuilder(shared) { Database = "collection_item_rules" }.ConnectionString;
            var context = new ShelfContext(new DbContextOptionsBuilder().UseNpgsql(own).Options);
            await Lock.WaitAsync();
            try
            {
                if (await context.Database.EnsureCreatedAsync())
                {
                    context.AddRange(Rows.AsEnumerable());
                    await context.SaveChangesAsync();
                }
            }
            finally
            {
                Lock.Release();
            }

            return context;
        }

        public async Task<int[]> Matches(string filter, IQueryKitConfiguration? config = null)
        {
            var ids = await Shelves.ApplyQueryKitFilter(filter, config).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
            Rows.ApplyQueryKitFilter(filter, config).Select(x => x.Id).Should().Equal(ids);
            return ids;
        }
    }

    public class Shelf
    {
        public int Id { get; set; }
        public string? Other { get; set; }
        public string? Nick { get; set; }
        public Guid Ref { get; set; }
        public Guid? Key { get; set; }
        public List<string?> Tags { get; set; } = [];
        public List<Guid?> Keys { get; set; } = [];
        public List<bool> Flags { get; set; } = [];
        public List<Book> Books { get; set; } = [];
    }

    public class Book
    {
        public Guid Id { get; set; }
        public Guid? Key { get; set; }
        public string? Title { get; set; }
        public List<Page> Pages { get; set; } = [];
    }

    public class Page
    {
        public Guid Id { get; set; }
        public List<Note> Notes { get; set; } = [];
    }

    public class Note
    {
        public int Id { get; set; }
        public string? Text { get; set; }
    }
}
