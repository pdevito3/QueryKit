namespace QueryKit.Harvest;

using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using WebApiTestProject.Database;
using WebApiTestProject.Entities;
using WebApiTestProject.Entities.Authors;
using WebApiTestProject.Entities.Ingredients;
using WebApiTestProject.Entities.Recipes;

/// <summary>The entities of the corpus on PostgreSQL. The shadow property Row is the position of a row in the lists of the corpus.</summary>
internal sealed class Database(DbContextOptions options) : DbContext(options)
{
    public const string Row = "Row";
    private static readonly Commands Commands = new();
    private static readonly DbContextOptions Options = NewOptions();
    private static readonly Lazy<bool> Ready = new(Create);

    /// <summary>The number of queries that EF Core compiled in this process.</summary>
    public static int Compilations { get; private set; }

    /// <summary>Options with a new query cache. It has no size limit, because EF Core forgets queries at its default limit.</summary>
    public static DbContextOptions NewOptions() => new DbContextOptionsBuilder()
        .UseMemoryCache(new MemoryCache(new MemoryCacheOptions()))
        .UseNpgsql(Environment.GetEnvironmentVariable("QK_DB") ?? throw new InvalidOperationException("Set QK_DB. tools/sql.sh does this."))
        .AddInterceptors(Commands)
        .LogTo(_ => Compilations++, [CoreEventId.QueryCompilationStarting])
        .Options;

    public static string? LastCommand => Commands.Last;

    public static Database Open(DbContextOptions? options = null)
    {
        _ = Ready.Value;
        Commands.Last = null;
        return new Database(options ?? Options);
    }

    public static bool Has<T>() => typeof(T) == typeof(Thing) || typeof(T) == typeof(TestingPerson) || typeof(T) == typeof(Recipe);

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasPostgresExtension("fuzzystrmatch");
        foreach (var type in new[] { typeof(TestingDbContext), typeof(WithSoundsLike) })
        {
            model.HasDbFunction(type.GetMethod("SoundsLike")!).HasName("soundex").IsBuiltIn();
        }

        model.ApplyConfiguration(new PersonConfiguration());
        model.Entity<TestingPerson>().Property<int>(Row);
        model.Entity<Recipe>(recipe =>
        {
            recipe.Property<int>(Row);
            recipe.ComplexProperty(x => x.CollectionEmail);
            recipe.HasOne(x => x.Author).WithOne(x => x.Recipe).HasForeignKey<Author>(x => x.RecipeId);
        });
        model.Entity<Author>().Property(x => x.InternalIdentifier);
        model.Entity<Ingredient>();
        model.Entity<Thing>(thing =>
        {
            thing.Property<int>(Row).ValueGeneratedNever();
            thing.HasKey(Row);
            thing.Property(x => x.Code).HasConversion(x => x.Value, x => new Code(x));
            thing.Property(x => x.Email).HasConversion(x => x!.Value, x => new Contact(x));
            thing.Property(x => x.EndedAt).HasColumnType("timestamp without time zone");
            // EF Core can query a set but cannot copy one to track it
            thing.Property(x => x.Keys).Metadata.SetValueComparer(new ValueComparer<HashSet<Guid>>(favorStructuralComparisons: false));
            thing.HasOne(x => x.Author).WithMany();
            thing.HasMany(x => x.Parts).WithOne();
        });
        model.Entity<Maker>(maker =>
        {
            maker.Property<int>("Key");
            maker.HasKey("Key");
            maker.OwnsOne(x => x.Home);
        });
        model.Entity<Part>(part =>
        {
            part.Property<int>("Key");
            part.HasKey("Key");
        });
    }

    private static bool Create()
    {
        using var db = new Database(Options);
        db.Database.EnsureDeleted();
        db.Database.EnsureCreated();
        Insert(db, Thing.Rows);
        Insert(db, StandardRows.For<TestingPerson>()!);
        Insert(db, StandardRows.For<Recipe>()!);
        foreach (var entry in db.ChangeTracker.Entries())
        {
            // PostgreSQL takes only UTC in a timestamptz column, and only a time without a zone in a timestamp column
            foreach (var property in entry.Properties)
            {
                object? stored = property.CurrentValue switch
                {
                    DateTime time when property.Metadata.GetColumnType() == "timestamp without time zone" => DateTime.SpecifyKind(time, DateTimeKind.Unspecified),
                    DateTime time => DateTime.SpecifyKind(time, DateTimeKind.Utc),
                    DateTimeOffset time => time.ToUniversalTime(),
                    _ => null
                };
                if (stored is not null)
                {
                    // Two times that differ only in kind or offset are equal, and EF Core ignores a set to an equal value
                    property.CurrentValue = stored is DateTime ? (object)DateTime.UnixEpoch : DateTimeOffset.UnixEpoch;
                    property.CurrentValue = stored;
                }
            }
        }

        db.SaveChanges();
        return true;
    }

    private static void Insert<T>(Database db, IReadOnlyList<T> rows) where T : class
    {
        for (var i = 0; i < rows.Count; i++)
        {
            var entry = db.Entry(rows[i]);
            entry.Property(Row).CurrentValue = i;
            db.Add(rows[i]);
        }
    }
}

/// <summary>Keeps the text and the parameters of the last command that EF Core sent.</summary>
internal sealed class Commands : DbCommandInterceptor
{
    public string? Last { get; set; }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData data, InterceptionResult<DbDataReader> result)
    {
        Last = string.Join('\n', command.Parameters.Cast<DbParameter>()
            .Select(x => $"-- {x.ParameterName} {x.DbType} = {ValueText.Of(x.Value)}").Append(command.CommandText));
        return result;
    }
}

internal static class ValueText
{
    public static string Of(object? value) => value switch
    {
        null or DBNull => "null",
        string text => $"\"{text}\"",
        System.Collections.IEnumerable list => $"[{string.Join(", ", list.Cast<object?>().Select(Of))}]",
        DateTime time => $"{time:O}",
        DateTimeOffset time => $"{time:O}",
        _ => $"{Convert.ToString(value, CultureInfo.InvariantCulture)}:{value.GetType()}"
    };
}
