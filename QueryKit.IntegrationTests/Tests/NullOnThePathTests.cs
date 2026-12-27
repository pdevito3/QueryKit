namespace QueryKit.IntegrationTests.Tests;

using Configuration;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

/// <summary>A filter on rows in memory gives the rows that Postgres gives, also when a relation, a value, or an array on the path is null.</summary>
public class NullOnThePathTests : TestBase
{
    private const int RowsToCompile = 20_000;

    private static readonly Guid One = new("00000001-0000-0000-0000-000000000000");
    private static readonly Guid Two = new("00000002-0000-0000-0000-000000000000");

    [Theory]
    [InlineData("""Author.Name == "a" """)]
    [InlineData("""Author.Name != "a" """)]
    [InlineData("""Author.Name @= "a" """)]
    [InlineData("""Author.Name !@= "a" """)]
    [InlineData("""Author.Name _= "" """)]
    [InlineData("""Author.Name ==* "A" """)]
    [InlineData("""Author.Name !=* "A" """)]
    [InlineData("""Author.Name !_-=* "A" """)]
    [InlineData("""Author.Name ^^ ["a", "c"]""")]
    [InlineData("""Author.Name !^^ ["a", "c"]""")]
    [InlineData("""Author.Name !^^* ["A"]""")]
    [InlineData("""Author.Nick ^^ [null, "a"]""")]
    [InlineData("""Author.Nick !^^ [null, "a"]""")]
    [InlineData("Author.Name == null")]
    [InlineData("Author.Nick == null")]
    [InlineData("Author.Nick != null")]
    [InlineData("Author.Age == 5")]
    [InlineData("Author.Age != 5")]
    [InlineData("Author.Age < 5")]
    [InlineData("Author.Age >= 5")]
    [InlineData("Author.Age ^^ [5, 6]")]
    [InlineData("Author.Age !^^ [5, 6]")]
    [InlineData("Author.Rating != 5")]
    [InlineData("Author.Rating > 1")]
    [InlineData("Author.Rating == null")]
    [InlineData("Author.Rating !^^ [null, 5]")]
    [InlineData("Author.Price != 5.5")]
    [InlineData("Author.Born < 2021-01-01")]
    [InlineData("Author.Born != 2020-01-01")]
    [InlineData("Author.Key == 00000001-0000-0000-0000-000000000000")]
    [InlineData("Author.Key != 00000001-0000-0000-0000-000000000000")]
    [InlineData("""Author.Key @= "0001" """)]
    [InlineData("""Author.Key !@= "0001" """)]
    [InlineData("""Author.Size == "Large" """)]
    [InlineData("""Author.Size != "Large" """)]
    [InlineData("Author.Active == true")]
    [InlineData("Author.Active != true")]
    [InlineData("Author.Active == false")]
    public Task a_null_relation_makes_the_value_null(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("""Author.Publisher.Name == "a" """)]
    [InlineData("""Author.Publisher.Name != "a" """)]
    [InlineData("""Author.Publisher.Country.Name == "a" """)]
    [InlineData("""Author.Publisher.Country.Name !@= "a" """)]
    [InlineData("Author.Publisher.Country.Age != 5")]
    [InlineData("Author.Publisher.Country.Rating > 1")]
    [InlineData("Author.Publisher.Country.Rating == null")]
    [InlineData("Rating.Value == 5")]
    [InlineData("Rating.Value != 5")]
    [InlineData("Author.Rating.Value == 5")]
    [InlineData("Author.Rating.Value != 5")]
    [InlineData("Author.Rating.Value ^^ [5]")]
    [InlineData("Rating.HasValue == true")]
    [InlineData("Rating.HasValue == false")]
    [InlineData("Author.Rating.HasValue == true")]
    [InlineData("Author.Rating.HasValue == false")]
    [InlineData("Author.Rating.HasValue != true")]
    public Task a_null_at_any_position_of_the_path_gives_the_same_rows(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("Author.Name == Editor.Name")]
    [InlineData("Author.Name != Editor.Name")]
    [InlineData("Author.Name ==* Editor.Name")]
    [InlineData("Author.Name !=* Editor.Name")]
    [InlineData("Name @= Author.Name")]
    [InlineData("Name !@= Author.Name")]
    [InlineData("Name @= Nick")]
    [InlineData("Name !_=* Nick")]
    [InlineData("Author.Name _= Name")]
    [InlineData("Author.Age == Editor.Age")]
    [InlineData("Author.Age != Editor.Age")]
    [InlineData("Author.Age <= Editor.Age")]
    [InlineData("Author.Age == Rating")]
    [InlineData("Age == Author.Rating")]
    [InlineData("Author.Price > Editor.Price")]
    [InlineData("Author.Price != Editor.Price")]
    [InlineData("Author.Key == Editor.Key")]
    [InlineData("Author.Key != Key")]
    [InlineData("Author.Size == Editor.Size")]
    [InlineData("Author.Active != Active")]
    [InlineData("(Author.Age + 1) == 6")]
    [InlineData("(Author.Age + 1) != 6")]
    [InlineData("(Author.Age + Editor.Age) > 5")]
    [InlineData("(Author.Age + 1) == (Editor.Age + 1)")]
    [InlineData("(Author.Price * 2) != (Editor.Price * 2)")]
    [InlineData("(Author.Rating.Value - Age) == 0")]
    [InlineData("Name ^^ Author.Tags")]
    [InlineData("Name !^^ Author.Tags")]
    [InlineData("Author.Name ^^ Tags")]
    [InlineData("Author.Name !^^ Tags")]
    [InlineData("Author.Rating ^^ Numbers")]
    [InlineData("Author.Rating !^^ Numbers")]
    public Task a_null_beside_a_property_and_in_arithmetic_gives_the_same_rows(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("""Tags == "a" """)]
    [InlineData("""Tags != "a" """)]
    [InlineData("""Tags %== "a" """)]
    [InlineData("""Tags %!= "a" """)]
    [InlineData("""Tags ^$ "a" """)]
    [InlineData("""Tags !^$ "a" """)]
    [InlineData("""Tags !@=* "A" """)]
    [InlineData("""Tags !^^ [null, "a"]""")]
    [InlineData("Tags == null")]
    [InlineData("Tags != null")]
    [InlineData("Numbers > 1")]
    [InlineData("Numbers %> 1")]
    [InlineData("Numbers == Rating")]
    [InlineData("Tags @= Name")]
    [InlineData("""Author.Tags == "a" """)]
    [InlineData("""Author.Tags !^$ "a" """)]
    [InlineData("Author.Tags == null")]
    [InlineData("""Books.Tags == "a" """)]
    [InlineData("""Books.Tags %!= "a" """)]
    public Task a_null_array_has_no_items(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("Tags ^^ Author.Tags")]
    [InlineData("Tags !^^ Author.Tags")]
    [InlineData("Tags %^^ Author.Tags")]
    [InlineData("Tags %!^^ Author.Tags")]
    [InlineData("Author.Tags !^^ Tags")]
    [InlineData("Author.Tags %^^ Tags")]
    [InlineData("Author.Tags %!^^ Tags")]
    [InlineData("Author.Tags !^^ Editor.Tags")]
    [InlineData("Author.Tags %^^ Editor.Tags")]
    [InlineData("Books.Tags !^^ Author.Tags")]
    public Task a_null_array_has_no_items_beside_another_array(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("""Tags ^^ ["a"]""")]
    [InlineData("""Tags !^^ ["a"]""")]
    [InlineData("""Tags %^^ ["a"]""")]
    [InlineData("""Tags %!^^ ["a"]""")]
    [InlineData("""Tags !^^* ["A"]""")]
    [InlineData("Numbers !^^ [5]")]
    [InlineData("Numbers %^^ [1]")]
    [InlineData("Numbers %^^ [1, null]")]
    [InlineData("""Author.Tags !^^ ["a"]""")]
    [InlineData("""Author.Tags %^^ ["a", "b"]""")]
    [InlineData("""Books.Tags !^^ ["a"]""")]
    public Task a_null_array_has_no_items_beside_a_list_in_a_parameter(string filter)
        => MatchesPostgres(filter, new QueryKitConfiguration(settings => settings.ParameterizeFilterValues = true));

    [Theory]
    [InlineData("Tags #== 0")]
    [InlineData("Tags #!= 0")]
    [InlineData("Tags #< 1")]
    [InlineData("Tags #>= 0")]
    [InlineData("Numbers #== 0")]
    [InlineData("Author.Tags #== 0")]
    [InlineData("Author.Tags #!= 0")]
    [InlineData("Tags #== Author.Age")]
    [InlineData("Tags.Length #!= 0")]
    [InlineData("Books.Tags #== 0")]
    [InlineData("Books.Tags #> 0")]
    [InlineData("Books #== 0")]
    [InlineData("Books.Name #< 1")]
    [InlineData("Author.Books #== 0")]
    [InlineData("Author.Books #!= 0")]
    [InlineData("Author.Books.Name #== 0")]
    public Task a_null_array_has_a_null_count_and_a_null_relation_has_no_items(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("""Books.Name == "a" """)]
    [InlineData("""Books.Name != "a" """)]
    [InlineData("""Books.Name %== "a" """)]
    [InlineData("""Books.Writer.Name == "a" """)]
    [InlineData("""Books.Writer.Name != "a" """)]
    [InlineData("""Books.Writer.Name %== "a" """)]
    [InlineData("""Books.Writer.Name %!= "a" """)]
    [InlineData("""Books.Writer.Name !@= "a" """)]
    [InlineData("""Books.Writer.Name !^^ ["a"]""")]
    [InlineData("""Books.Writer.Name ^^ [null, "c"]""")]
    [InlineData("Books.Writer.Age > 1")]
    [InlineData("Books.Writer.Age != 5")]
    [InlineData("Books.Writer.Age %!= 5")]
    [InlineData("Books.Writer.Rating.HasValue == false")]
    [InlineData("Books.Writer.Publisher.Name == null")]
    [InlineData("Books.Writer.Name == Author.Name")]
    [InlineData("Books.Writer.Age %!= Author.Age")]
    [InlineData("Books.Writer.Name !@= Author.Name")]
    [InlineData("""Author.Books.Name == "a" """)]
    [InlineData("""Author.Books.Name != "a" """)]
    [InlineData("""Author.Books.Name %== "a" """)]
    [InlineData("""Author.Books.Name !^$ "a" """)]
    public Task a_null_on_the_path_of_an_item_gives_the_same_rows(string filter) => MatchesPostgres(filter);

    [Theory]
    [InlineData("""Author.Name == "a" || Age > 4""")]
    [InlineData("""Author.Name != "a" && (Author.Age < 6 || Author.Age != 6)""")]
    [InlineData("""(Author.Publisher.Name != "a" || Books.Writer.Name == "a") && Tags #!= 0""")]
    public Task clauses_with_a_null_join_like_other_clauses(string filter) => MatchesPostgres(filter);

    private static async Task MatchesPostgres(string filter, QueryKitConfiguration? configuration = null)
    {
        await using var context = await Library.Create();
        var expected = await context.Rows.ApplyQueryKitFilter(filter, configuration).OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        var rows = Library.CreateRows();

        rows.ApplyQueryKitFilter(filter, configuration).Select(x => x.Id).Should().Equal(expected);

        // A large list runs compiled code
        var many = Enumerable.Repeat(rows, RowsToCompile / rows.Length + 1).SelectMany(x => x).ToList();
        many.ApplyQueryKitFilter(filter, configuration).Take(expected.Length).Select(x => x.Id).Should().Equal(expected);
    }

    private sealed class Library(DbContextOptions options) : DbContext(options)
    {
        private static readonly SemaphoreSlim Lock = new(1);

        public DbSet<Row> Rows => Set<Row>();

        public static async Task<Library> Create()
        {
            var shared = new TestingServiceScope().DbContext().Database.GetConnectionString();
            var own = new NpgsqlConnectionStringBuilder(shared) { Database = "null_on_the_path" }.ConnectionString;
            var context = new Library(new DbContextOptionsBuilder().UseNpgsql(own).Options);
            await Lock.WaitAsync();
            try
            {
                if (await context.Database.EnsureCreatedAsync())
                {
                    context.AddRange(CreateRows().AsEnumerable());
                    await context.SaveChangesAsync();
                    context.ChangeTracker.Clear();
                }
            }
            finally
            {
                Lock.Release();
            }

            return context;
        }

        /// <summary>The rows as an app has them: each relation has both of its ends, as after a load from the database.</summary>
        public static Row[] CreateRows()
        {
            var country = Fill(new Country(), 1, "a", "a", 5, 5);
            var publisher = Fill(new Publisher { Country = country }, 1, "a", "a", 5, 5);
            var full = Fill(new Author { Publisher = publisher, Tags = ["a", "b"] }, 1, "a", "a", 5, 5);
            var part = Fill(new Author { Publisher = Fill(new Publisher(), 2, "b", null, 1, null), Tags = [] }, 2, "b", null, 1, null);
            var bare = Fill(new Author(), 3, "abc", "b", 6, 1);
            Row[] rows =
            [
                Fill(new Row { Author = full, Editor = part, Tags = ["a", null], Numbers = [5, null], Books = [Book(1, "a", full, ["a"]), Book(2, "b", null, null)] }, 1, "a", "a", 5, 5),
                Fill(new Row { Author = part, Tags = [], Numbers = [], Books = [Book(3, "b", part, [])] }, 2, "b", null, 1, null),
                Fill(new Row { Author = bare, Editor = full, Tags = [null], Numbers = [1], Books = [Book(4, "a", null, ["b"]), Book(5, "abc", full, null)] }, 3, "xabc", "b", 1, 1),
                Fill(new Row(), 4, "a", "a", 5, 5),
                Fill(new Row { Editor = full }, 5, "b", null, 1, null),
                Fill(new Row { Author = full, Editor = full, Tags = ["a"], Books = [Book(6, "c", null, null)] }, 6, "a", null, 5, null)
            ];
            foreach (var book in rows.SelectMany(x => x.Books))
            {
                book.Writer?.Books.Add(book);
            }

            return rows;
        }

        private static Book Book(int id, string name, Author? writer, List<string>? tags) => Fill(new Book { Writer = writer, Tags = tags }, id, name, null, id, null);

        private static T Fill<T>(T entity, int id, string name, string? nick, int age, int? rating) where T : Entity
        {
            (entity.Id, entity.Name, entity.Nick, entity.Age, entity.Rating) = (id, name, nick, age, rating);
            (entity.Price, entity.Born, entity.Key) = (age + 0.5m, new DateOnly(2015 + age, 1, 1), age == 5 ? One : Two);
            (entity.Size, entity.Active) = (age == 5 ? Size.Large : Size.Small, age == 5);
            return entity;
        }
    }

    public enum Size { Small, Large }

    public abstract class Entity
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string? Nick { get; set; }
        public int Age { get; set; }
        public int? Rating { get; set; }
        public decimal Price { get; set; }
        public DateOnly Born { get; set; }
        public Guid Key { get; set; }
        public Size Size { get; set; }
        public bool Active { get; set; }
    }

    public class Row : Entity
    {
        public Author? Author { get; set; }
        public Author? Editor { get; set; }
        public List<string?>? Tags { get; set; }
        public List<int?>? Numbers { get; set; }
        public List<Book> Books { get; set; } = [];
    }

    public class Author : Entity
    {
        public Publisher? Publisher { get; set; }
        public List<string>? Tags { get; set; }
        public List<Book> Books { get; set; } = [];
    }

    public class Publisher : Entity
    {
        public Country? Country { get; set; }
    }

    public class Country : Entity;

    public class Book : Entity
    {
        public Author? Writer { get; set; }
        public List<string>? Tags { get; set; }
    }
}
