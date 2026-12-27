# Upgrade from QueryKit 1.18.0 to 2.0

This guide lists each change that can break an app, and what to do about it. The changes that affect the most apps come first. The number in each heading is the number of the break in [design.md](design.md).

The methods that you call are the same: `ApplyQueryKitFilter`, `ApplyQueryKitSort`, `ApplyQueryKit`, `FilterParser.ParseFilter`, `SortParser.ParseSort`, and `QueryKitConfiguration`.

## Upgrade in this order

1. Check the target framework and the C# version of each project that uses QueryKit. See [Target .NET 10 or .NET 11](#target-net-10-or-net-11-break-1).
2. Update the package, and build. The build reports a type that QueryKit cannot read, and gives the fix.
3. Search your front end, your saved filters, and your tests for filters with unquoted text. See [Quote text values](#quote-text-values-break-2).
4. Look for filters with more than 5,000 characters, for example a long list of ids. See [Limit the depth and the length of a filter](#limit-the-depth-and-the-length-of-a-filter-breaks-25-36-and-67). Also look for filters with more than 100 terms, for example 51 clauses such as `Status == Active`. See [Limit the number of terms](#limit-the-number-of-terms-in-a-filter-break-69).
5. Run your tests. Call each endpoint that takes a filter at least once, because a type that only run-time code picks fails at run time and not in the build.
6. Read the other sections for the features that your app uses.

## Changes that can affect every app

### Target .NET 10 or .NET 11 (break 1)

The package has only the targets `net10.0` and `net11.0`. An app on an older version of .NET cannot install it.

Move the app to .NET 10 or .NET 11 first, or stay on QueryKit 1.18.0.

### Use C# 11 or later (break 21)

QueryKit generates code that needs C# 11. The default C# version of .NET 10 and .NET 11 is newer, so most projects need no change.

If the build reports `QK006`, remove `<LangVersion>` from the project file, or set it to 11 or later.

### Quote text values (break 2)

QueryKit 1.18.0 read an unquoted word as text. QueryKit 2.0 throws a `ParsingException`.

| Filter | 1.18.0 | 2.0 |
| --- | --- | --- |
| `Title == salt` | Compares with the text `salt` | Throws |
| `Title ^^ [salt, pepper]` | Compares with two texts | Throws |
| `(Title, Sku) == Sku` | Compares with the text `Sku` | Throws |
| `Title == NULL` | Compares with the text `NULL` | Throws |

Put double quotes around each text value:

```csharp
var one = products.ApplyQueryKitFilter("""Title == "salt" """);
var list = products.ApplyQueryKitFilter("""Title ^^ ["salt", "pepper"]""");
```

These values still work without quotes:

- `null` in lowercase, `true`, and `false`
- A number, a `Guid`, a date, or a time
- A name of the enum that the left side has
- The name of a property, when one property stands on the left side: `Title == Sku`

An allow list changes the last case. With `UseAllowList`, the name of a property that is not on the list throws too.

### Expect an earlier error position (breaks 22 and 23)

The message, the `Line`, and the `Column` of a grammar error now point at the place where the text goes wrong. The `InnerException` of such a `ParsingException` is `null`. It was a `Sprache.ParseException`.

QueryKit 2.0 also reports a grammar error before any other error in the same text. For example, `Nope == 1 && &&` threw an `UnknownFilterPropertyException`, and it now throws a `ParsingException`. In a sort, a wrong direction is reported before an unknown property.

Read `ParsingException.Line` and `ParsingException.Column`, and do not read the inner exception:

```csharp
try
{
	products.ApplyQueryKitFilter("""Title == "salt" && &&""");
}
catch (ParsingException e) when (e.Line is not null)
{
	Console.WriteLine($"The filter is wrong at line {e.Line}, column {e.Column}.");
}
```

Update each test that expects a position, or a specific exception for a text with two errors.

### Catch `ParsingException` for a value that does not fit (break 24)

QueryKit 1.18.0 let an `ArgumentException` through when an operator, a type, and a value did not fit together. QueryKit 2.0 throws a `ParsingException`. Examples are:

- `Stock == null`, when `Stock` is an `int`
- `Rating @= 5`, when `Rating` is an `int?`
- `Rating @= [1, 2]`
- `Rating ~~ 5`, when you set `DbContextType`

A comparison of a `BigInteger` property with a `byte`, `char`, `ushort`, or `uint` property also throws a `ParsingException` for rows in memory. For an `IQueryable`, .NET throws an `AmbiguousMatchException`, as before.

If you catch `ArgumentException` around a QueryKit call for this reason, catch `QueryKitException` instead:

```csharp
try
{
	products.ApplyQueryKitFilter("Stock == null");
}
catch (QueryKitException e)
{
	Console.WriteLine(e.Message);
}
```

### Limit the depth and the length of a filter (breaks 25, 36, and 67)

QueryKit 2.0 refuses these filters. QueryKit 1.18.0 had no limits by default.

- A filter with more than 100 levels of parentheses throws a `QueryKitNestingDepthExceededException`.
- A filter with more than 5,000 characters throws a `QueryKitInputLengthExceededException`. A list of about 127 GUIDs in quotes has this length.

The limits apply when you give no configuration, and when you use `QueryKitConfiguration`. They also apply to your own configuration class, if that class does not implement `IQueryKitParseLimits`.

If your app needs deeper or longer filters, set higher limits:

```csharp
var deeper = new QueryKitConfiguration(config =>
{
	config.MaxNestingDepth = 200;
	config.MaxInputLength = 20_000;
});
```

A deeper or longer filter can also need a higher [`MaxTerms`](#limit-the-number-of-terms-in-a-filter-break-69).

To turn a limit off, use `int.MaxValue`. With a higher limit or no limit, a deep filter can stop the process inside EF Core, or inside .NET for a list with `AsQueryable()`. Your app cannot catch that. When a filter or a sort needs more stack than the thread has for the code of QueryKit, QueryKit throws a `ParsingException`. For rows in memory, it throws an `InsufficientExecutionStackException` if a thread with a smaller stack reads the rows. QueryKit 1.18.0 stopped the process in both cases.

### Limit the number of terms in a filter (break 69)

QueryKit 2.0 refuses a filter with more than 100 terms, and throws a `QueryKitTermCountExceededException`. QueryKit 1.18.0 had no limit, so a filter with many clauses or one very long path could stop the process inside EF Core.

A term is one name in a property path, or one name or number in arithmetic. `Age > 25` has 1 term, `Author.Name == "x"` has 2, and `(Age + 1) > 5` has 2. An unquoted word on the right side also counts, such as the enum value in `Status == Active`, which has 2 terms. A quoted value and the values in a list do not count.

If a filter has many `==` clauses on one property, use a list:

- Before: `Status == 1 || Status == 2 || Status == 3`
- After: `Status ^^ [1, 2, 3]`

If your app needs more terms, set a higher limit, or turn the limit off with `int.MaxValue`:

```csharp
var more = new QueryKitConfiguration(config =>
{
	config.MaxTerms = 150;
});
```

The limit applies in the same cases as the limits in the section above. A configuration class that already implements `IQueryKitParseLimits` still compiles, and gets the limit of 100 until it has a `MaxTerms` property. [Parse Limits](../../README.md#parse-limits) tells how the limit relates to the stack of a thread, and what it does not cover.

### Expect SQL parameters (break 64)

QueryKit 2.0 sends each filter value as a SQL parameter. QueryKit 1.18.0 wrote the values into the SQL as constants, unless you set `ParameterizeFilterValues`. EF Core and the database can now use one query plan for filters that differ only in their values.

The rows are the same, with one exception: a `float` property in a `real` column of PostgreSQL, or in SQLite. `F == 0.1` now finds a row with the value `0.1f`, and QueryKit 1.18.0 did not find it. The new result is correct, and it is the same as in memory.

Update each test that compares the text of the SQL, or the text of the expression tree. If a query needs constants, for example for a partial index, turn the parameters off:

```csharp
var constants = new QueryKitConfiguration(config =>
{
	config.ParameterizeFilterValues = false;
});
```

### Check filters on prevented and unknown properties (break 65)

This change applies to a clause on a property that has `PreventFilter`. It also applies to a clause on an unknown property, if `AllowUnknownProperties` is `true`. QueryKit 1.18.0 replaced such a clause with `true`. QueryKit 2.0 removes it.

| Filter, when `Secret` is prevented | 1.18.0 | 2.0 |
| --- | --- | --- |
| `Secret == 1 \|\| Title == "salt"` | Every row | The rows with the title `salt` |
| `Secret == 1 && Title == "salt"` | The rows with the title `salt` | The same |
| `Secret == 1` | Every row | The same |

To get the old result, set `IgnoredClauseBehavior` to `ReplaceWithTrue`. To refuse the filter, set it to `Throw`:

```csharp
var refuse = new QueryKitConfiguration(config =>
{
	config.IgnoredClauseBehavior = IgnoredClauseBehavior.Throw;
});
```

### Check the members below a prevented property (break 70)

`PreventFilter` and `PreventSort` now also close the members below the property. In QueryKit 1.18.0, they closed only the property itself, so a user could still filter by its members.

| Filter or sort, when `Author` has `PreventFilter` and `PreventSort` | 1.18.0 | 2.0 |
| --- | --- | --- |
| `Author.Name == "Ann"` | The rows of Ann | Ignored, as a filter on `Author` |
| `Author.Name desc` | Sorted by the name | Ignored, as a sort on `Author` |

`IgnoredClauseBehavior` decides what happens to such a clause or sort. The same applies to the items of a collection, such as `Ingredients.Name`, and to the members of a .NET type, such as `CreatedAt.Year`.

If your users need a member below a prevented property, give that member its own mapping. The mapping also opens the members below it:

```csharp
var open = new QueryKitConfiguration(config =>
{
	config.Property<Recipe>(x => x.Author).PreventFilter().PreventSort();
	config.Property<Recipe>(x => x.Author.Name);
});
```

Look also for a mapping that you already have below a prevented property. It opens its path and the members below it, also when it sets only a query name. A mapping with only `PreventFilter` opens the sort, and a mapping with only `PreventSort` opens the filter.

`PreventFilter` and `PreventSort` on a derived property now also work when the derived property has the name of a member, such as `DerivedProperty<Recipe>(x => x.Author.Name)`. QueryKit 1.18.0 ignored them there. They close only that name, and not the members below it.

### Check dates if your server is not in UTC, or if a column has no time zone (break 66)

QueryKit 2.0 reads a `DateTime` value that has no offset as UTC, for example `2024-01-15T08:00:00`. QueryKit 1.18.0 read a single value in the time zone of the server, and a value in a list as `Unspecified`. A `DateTimeOffset` value that has no offset is now UTC too. A value with a `Z` does not change.

If the time zone of your server is not UTC, two types of filter can give other rows:

- **A `DateTimeOffset` property, and a value with no offset.** The value was in the time zone of the server, and now it is in UTC.
- **A `DateTime` property, and a single value with an offset**, for example `2024-01-15T08:00:00+02:00`. QueryKit 1.18.0 compared the clock time of the server. QueryKit 2.0 compares the clock time in UTC, which is `06:00`. This applies in memory and to a `timestamp without time zone` column. If your column holds times of the server, set the kind to `Local`. A value with a `Z` then also becomes the time of the server.

With Npgsql, a filter on a `timestamp with time zone` column now works for these values. QueryKit 1.18.0 threw an `ArgumentException` for each of them.

But Npgsql refuses a UTC value for a `timestamp without time zone` column. If your `DateTime` columns have this type, set the kind to `Unspecified`:

```csharp
var dates = new QueryKitConfiguration(config =>
{
	config.DateTimeKindForValuesWithoutOffset = DateTimeKind.Unspecified;
});
```

If your columns hold the local time of the server, use `DateTimeKind.Local`.

## Changes that depend on your types

QueryKit 2.0 reads your types with code that a source generator writes during the build. It uses no reflection. In most C# projects, the generator finds each type without your help.

The build gives a warning only when a filter gets a type that QueryKit cannot read. When QueryKit is not sure, it gives information, and `dotnet build` does not print it. To see each case during the upgrade, add a file with the name `.globalconfig` to the folder of your app:

```ini
is_global = true
dotnet_diagnostic.QK008.severity = warning
dotnet_diagnostic.QK010.severity = warning
dotnet_diagnostic.QK012.severity = warning
dotnet_diagnostic.QK013.severity = warning
```

Some of these messages can be about correct code. Remove the file after the upgrade.

### Make filtered types internal or public (break 14)

QueryKit cannot filter or sort a type that is `private`, `protected`, or `file`, or that is nested in such a type. If a QueryKit call names one, the build fails with `QK001`. If the type reaches QueryKit through your own generic method, or a derived property returns it, the build gives the warning `QK010`. If a member has such a type, the build gives the warning `QK011`, and a filter does not find the member. Tests often have such types, as private nested classes.

Make the type `internal` or `public`. Do the same for a type that has a `SoundsLike` method.

### Make filtered members public (break 5)

QueryKit 1.18.0 also found non-public members. In QueryKit 2.0, a filter can use only a public field, or a public property with a public getter. Any other name throws an `UnknownFilterPropertyException`, or a `SortParsingException` in a sort.

**With `AllowUnknownProperties`, there is no error.** QueryKit ignores each clause on a non-public member, so the filter can return more rows than before. For example, `Secret == 1` returns every row. To find these filters, set `IgnoredClauseBehavior` to `Throw` in your tests.

Make the member public. If the member must stay non-public, add a public property that returns it.

### Register a type that only run-time code names (break 15)

The generator reads your source code. If no code names a type, a filter on it throws a `QueryKitMetadataException`. Examples are:

- A type that your app passes to `MakeGenericMethod` or `MakeGenericType`
- The type of `dynamic` rows. The information `QK012` shows the call, but not when the rows go through your own generic method
- A type that only a derived property returns, when run-time code builds the lambda of that property
- A type that a generic method makes when it calls itself, such as `Walk<List<T>>` in `Walk<T>`. QueryKit follows eight levels

Add one line for each type to any C# file of the project. The exception message has the line:

```csharp
[assembly: QueryKitType(typeof(Report))]
```

A closed generic type in `DbContextType`, such as `AppDbContext<Tenant>`, needs the line too. Without it, the sounds-like operators throw a `SoundsLikeNotImplementedException`.

### Register a type that only a method body of another project names (break 52)

Many solutions have an open interface, such as `IRepository<T>`, in one project, and its implementation with `ApplyQueryKitFilter` in another project. QueryKit finds the types that your code gives to the interface. In a project that you reference, it reads the public signatures: base types, constructor and method parameters, return types, properties, and fields. For example, `GetOrders(IRepository<Order> orders)` is enough for `Order`.

QueryKit cannot read a method body or a private member of another project. This is also true when that project uses QueryKit. If QueryKit finds no use of the interface at all, your app gets the information `QK013`. Add one line for each type to any C# file of the app:

```csharp
[assembly: QueryKitType(typeof(Order))]
```

**There is no message when QueryKit finds some of the types.** If one type is only in a method body, such as `services.GetRequiredService<IRepository<Audit>>()`, a filter on it throws a `QueryKitMetadataException`. The message has the line to add.

### Reference QueryKit from an app that does not see it

A library can hide QueryKit from your app, for example with `PrivateAssets="compile"` on its package reference. The generator then does not run in your app, and the build cannot give a message. If the library filters a type for your app, the filter throws a `QueryKitMetadataException`.

Add the `QueryKit` package to your app.

### Reference each project whose types you filter (breaks 53 and 54)

A filter does not find a member when your project does not reference the assembly of its type, or the assembly of a type that it is built on. The same is true for each member that a type inherits from a base type in such an assembly. This occurs when a project sets `DisableTransitiveProjectReferences`, or hides a reference with `PrivateAssets`. The build reports `QK011`, or `QK002` for a constructor of a `HasConversion<string>` type.

An operator of your own type can need such a type too, for example when one overload of `+` takes it. A filter such as `(Price + Tax) > Price` then throws a `ParsingException`, and the build has no report for it. Add the reference to the assembly.

**With `AllowUnknownProperties`, a filter on such a member returns every row.** Add the reference that the message names.

`QK011` also reports a member whose type has the same full name in two assemblies that your project references. Give one of the two references an extern alias.

The same occurs when your project and a project that it references compile one linked file. Remove the file from your project.

### Declare each operator on one type only (break 53)

If both types of an operation declare the same operator, C# cannot choose one. An example is `Walk > Ride`, when the types of `Walk` and `Ride` both declare `>` for these two types. A filter on a list then throws a `ParsingException`. QueryKit 1.18.0 found rows for it. A database query does not change.

Declare the operator on one of the two types.

### Write the lambda of a derived property in the same project (break 55)

QueryKit reads the type of a derived property from its lambda. The lambda can be in the call, or in a variable, a method, a property, or a list of the same project. When the lambda is in another assembly, a filter on the property can throw a `QueryKitMetadataException`. The information `QK012` shows most of these calls.

Move the lambda to the project that calls `DerivedProperty`. If you cannot, register the type that the lambda returns with `QueryKitType`. A `bool`, a number, a date, or a `string` needs no line.

### Build your libraries with QueryKit 2.0 (break 56)

A library that uses QueryKit tells your app which types it filters. The generator writes this in the build of the library. If a library was built without the generator, the build of your app reports `QK014`.

Build the library with QueryKit 2.0. If you cannot, add a `QueryKitType` line for each type that the library filters, and turn off the warning.

### Do not filter an anonymous type in a public generic method of a library (break 57)

A library can have a public generic method that makes anonymous objects from the rows of its caller, and filters them. The project of the caller cannot name that type, so the filter throws. The build of the library reports `QK008`.

Use a record or a class in place of the anonymous type.

### Register a type that only a Razor file names (break 16)

One source generator cannot read the output of another. A `.razor` file becomes C# code through a generator, so QueryKit does not see the calls in it.

The build reports `QK007` or `QK008`, and the message has the line to add. Add it to a `.cs` file:

```csharp
[assembly: QueryKitType(typeof(global::Shop.Order))]
```

Two kinds of types need another fix:

- An anonymous type cannot be filtered in a `.razor` file. Filter it in a `.cs` file, or use a named type.
- A type that another generator declares must come from a project that this project references.

### Declare a member that another generator makes (break 17)

QueryKit does not see a member that another generator adds in the same project. An example is the property that `[ObservableProperty]` makes from a field. The build reports `QK009`, and a filter on the member throws an `UnknownFilterPropertyException`.

Declare the member in your own code, for example as a partial property. You can also move the type to a project that this project references.

### Register the types of an F# or Visual Basic app (break 18)

A source generator does not run in an F# or a Visual Basic project. Without a registration, each filter throws a `QueryKitMetadataException`.

1. Put the types that you filter in a library project.
2. Add a C# project that references `QueryKit` and that library.
3. In the C# project, add one line for each type that you filter:

	```csharp
	[assembly: QueryKit.QueryKitType(typeof(Domain.Invoice))]
	```

4. Reference the C# project from your app, and call its `Load` method before the first filter. For a C# project with the name `Shop.Registration`, the F# call is:

	```fsharp
	QueryKit.Generated.Shop_RegistrationShapes.Load()
	```

Also add a line for each type that only a derived property returns, and for each `DbContext` with a `SoundsLike` method.

### Load the types before a filter in a module initializer (break 34)

A filter in a `[ModuleInitializer]` method of the same project throws a `QueryKitMetadataException`. **The message tells you to add `QueryKitType`, and that does not help here.** The generator knows the type, but .NET has not loaded the generated code yet.

Call the `Load` method of the project first. For a project with the assembly name `Shop.Api`, add this line:

```csharp
[ModuleInitializer]
internal static void Start()
{
	QueryKit.Generated.Shop_ApiShapes.Load();
	Count = Product.Seed.ApplyQueryKitFilter("Stock > 1").Count();
}
```

The class name is the assembly name and then `Shapes`. An underscore replaces each character that C# does not allow in a name.

### Register a .NET type in the middle of a path (break 19)

A path can go one member into a .NET type. It can go further only when the next type is a `string`, a number, a date, a time, or a `Guid`. The last member can also be an enum.

For example, `Site.Host.Length` and `Site.HostNameType` work for a `Uri` property. `Culture.NumberFormat.CurrencySymbol` throws a `QueryKitMetadataException` for a `CultureInfo` property, until you register the type in the middle:

```csharp
[assembly: QueryKitType(typeof(System.Globalization.NumberFormatInfo))]
```

### Register a generic type that nests deeper than five levels (break 20)

QueryKit generates code for a generic type up to five levels deeper than the type that you filter. The build reports `QK003`, and a deeper path throws.

If a filter needs the deeper type, add the `QueryKitType` line from the message.

A generic method that calls itself with a deeper type each time, such as `Walk<List<T>>` in `Walk<T>`, is followed for eight levels. Register a deeper type yourself.

### Stop a path before a reflection type (break 33)

A path does not go into a type of `System.Reflection`, or into a member of a `System.Type` property that comes from such a type. A filter on `Handler.Name`, where `Handler` is a `System.Type`, throws an `UnknownFilterPropertyException`, and the build has no report. `Handler.FullName` works. QueryKit also does not find a member whose type is an interface with a static abstract member that has no body. When one of your own types declares a member with such a type, the build reports `QK011`.

Use `Handler.FullName`, or add a property that returns the value, such as `HandlerName`, and filter on that.

## Changes to filters

### Remove spaces from quoted list items (break 8)

QueryKit 1.18.0 removed the spaces at the ends of a quoted list item. QueryKit 2.0 keeps them, so `Title ^^ [" salt "]` does not find `salt`.

Remove the spaces inside the quotes. Spaces next to a comma do not matter: `["salt" , "pepper"]` works.

### Do not compare a non-nullable collection with null (break 6)

`Tags == null` and `Tags != null` throw a `QueryKitParsingException` when `Tags` is declared as a non-nullable collection, such as `List<string>`.

To find an empty collection, use `Tags #== 0`. If the collection can be null, declare it as nullable: `List<string>? Tags`.

### Do not use `^$*` or `!^$*` with null (break 7)

`Tags ^$* null` and `Tags !^$* null` throw a `QueryKitParsingException` whose `Reason` is `RefusesNull`. A null value has no upper or lower case.

Use the operator without `*`: `Tags ^$ null`.

### Expect an error for a value that a `HasConversion<string>` type refuses (break 9)

If your type cannot be made from the text in a filter, QueryKit throws a `ParsingException`. It throws before it reads any row. QueryKit 1.18.0 threw the exception of your constructor, and for rows in memory only when it read a row.

If the type is a struct that is not nullable, `null` also throws a `ParsingException`. QueryKit 1.18.0 passed the text `null` to your constructor.

If you catch the exception of your constructor around a query, catch `ParsingException` around the filter call instead. The exception of the constructor is in `InnerException`:

```csharp
var emails = new QueryKitConfiguration(config =>
	config.Property<Product>(x => x.Contact).HasConversion<string>());
try
{
	products.ApplyQueryKitFilter("""Contact == "no at sign" """, emails);
}
catch (ParsingException e)
{
	Console.WriteLine($"{e.PropertyName}: {e.InnerException?.Message}");
}
```

### Give a converted type a constructor that sets its required members (break 32)

`HasConversion<string>` does not make a value of a type that has `required` members. The build reports `QK002`.

If the constructor sets each required member, tell the compiler so:

```csharp
public sealed class Email
{
	[SetsRequiredMembers]
	public Email(string value)
	{
		if (!value.Contains('@'))
			throw new ArgumentException("An email address has an @.");
		Value = value;
	}

	public required string Value { get; init; }
}
```

### Catch the base type of the exceptions (break 10)

A query name can have a space or a hyphen, such as `full-name`. If the configuration does not have this query name and the first word is not a property, the filter fails in both versions. QueryKit 1.18.0 threw an `UnknownFilterPropertyException`. QueryKit 2.0 throws a `ParsingException`.

If your app handles this case, catch `QueryKitException` and not one of its subtypes.

### Compare the property name of an error without case (break 35)

This change applies to `IgnoredClauseBehavior.Throw`. An error about a property that has `PreventFilter` shows the path as the client wrote it. For `author.name`, `PropertyName` is `author.name` and not `Author.Name`. An error about an indexer shows the name from the filter too, and not `Item`.

If you compare `PropertyName` with a name in your code, ignore the case.

### Send a complete `Guid` for a collection of `Guid` values (break 42)

QueryKit 1.18.0 compared a `Guid` in a collection as text. QueryKit 2.0 compares it as a `Guid`, as it does for any other property. The rule applies to `==`, `!=`, `^^`, and the other operators that do not read text. In these examples, `Parts` is a list of a class with a `Guid` named `Id`:

| Filter | 1.18.0 | 2.0 |
| --- | --- | --- |
| `Parts.Id == "6D623E92-D2CF-4496-A2DF-F49FA77328EE"` | Finds nothing, because of the uppercase letters | Finds the part |
| `Parts.Id == "6d623e92"` | Finds nothing | Throws a `ParsingException` |
| `Parts.Id == null` | Finds nothing | Throws a `ParsingException`, unless `Id` is a `Guid?` |
| `Parts.Id == Sku`, where `Sku` is a text | Compares two texts | Throws a `ParsingException` |

To find a part of a `Guid`, use a text operator: `Parts.Id @= "6d623e92"`. The text operators now also work on a list of `Guid` values, such as `List<Guid>`.

For a database, the SQL no longer changes the column to text. Update each test that compares the SQL text.

### Do not quote a property name beside arithmetic (break 41)

`(Price + 1) > "Stock"` throws a `ParsingException`, because quotes mean a text. QueryKit 1.18.0 compared with the property `Stock`.

Remove the quotes: `(Price + 1) > Stock`. A number in quotes still works: `(Price + 1) > "5"`.

### Write only `asc` or `desc` after a sort with `-` (break 46)

`-Price cheap` throws a `QueryKitParsingException`. QueryKit 1.18.0 ignored the word after the name. A space after the `-` throws the same exception: `- Price`.

Write `-Price`. `-Price desc` and `-Price asc` still work, and both sort in descending order.

### Check your operator aliases (break 45)

An operator alias ignores case in the same way in each culture. In QueryKit 1.18.0, the current culture decided. In a Turkish culture, `IS` did not match the alias `is`. It matches now.

If you gave two operators the same alias, the operator with the lower `Value` wins. Give each operator its own alias.

### Load each relation that a filter reads (break 51)

This change applies to rows in memory, such as a list. A null on the path of a filter does not throw. The value is null, as in a database. Three filters can still give other rows than PostgreSQL: a text operator on a null `Guid`, such as `Supplier.Key @= ""`, `Parts == null`, and two arrays that both have a null item, such as `Tags ^^ Supplier.Tags`. In memory, a null `Guid` does not contain any text, a null list is equal to null, and a null item matches a null item.

| Filter | Row | 1.18.0 | 2.0 |
| --- | --- | --- | --- |
| `Supplier.Name == "salt"` | `Supplier` is null | Throws a `NullReferenceException` | Does not match |
| `Supplier.Name != "salt"` | `Supplier` is null | Throws a `NullReferenceException` | Matches |
| `Discount.Value > 5` | `Discount` is null | Throws an `InvalidOperationException` | Does not match |
| `Parts.Name == "salt"` | `Parts` is null | Throws an `ArgumentNullException` | Does not match |
| `Parts.Name %== "salt"` | `Parts` is null | Throws an `ArgumentNullException` | Matches, because no item fails |
| `Labels #!= 0` | `Labels` is a null `List<string>` | Throws an `ArgumentNullException` | Matches, because the count is null |

**There is no exception for a relation that your app did not load.** If you forget an `Include`, the relation is null, and the filter reads it as null. The filter can then return too few rows or too many rows. Check that your app loads each relation that its filters in memory can read.

These cases still throw:

- A null in the list of rows itself
- A null inside your own lambda, in a derived property or a custom operation
- A list with `AsQueryable()`, because it runs the expression that a database gets

If you catch these exceptions around a filter only because of a null, you can delete that code.

### Check lists that contain `null` (break 49)

An unquoted `null` in a list means null. QueryKit 1.18.0 read it as the text `null`.

| Filter | 1.18.0 | 2.0 |
| --- | --- | --- |
| `Title ^^ [null, "salt"]` | Finds the texts `null` and `salt` | Finds the rows with no title, and `salt` |
| `Title !^^ [null, "salt"]` | Leaves out the texts `null` and `salt` | Leaves out the rows with no title, and `salt` |
| `Rating ^^ [5, null]`, where `Rating` is an `int?` | Throws a `ParsingException` | Finds 5 and the rows with no rating |

To find the text, put it in quotes: `Title ^^ ["null", "salt"]`. A list for a type that cannot be null, such as an `int`, still throws a `ParsingException`.

## Changes to the API

### Replace the members that came from SmartEnum and Sprache (break 3)

The package no longer depends on `Ardalis.SmartEnum` and `Sprache`. `ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` do not inherit from `SmartEnum`.

If your own code uses one of the two packages, and it came only through QueryKit, add a reference to it:

```bash
dotnet add package Ardalis.SmartEnum
```

`Name`, `Value`, `List`, `FromName`, `FromValue`, `TryFromName`, `TryFromValue`, `==`, and `<` still work. These things changed:

- The `out` parameter of `TryFromName` and `TryFromValue` can be null. In a project with nullable reference types, write `out var op` or `out ComparisonOperator? op`. `out ComparisonOperator op` gives the warning CS8600.
- `When` and `Then` do not exist. Use `if` or `switch`.
- `FromName` and `FromValue` throw a `QueryKitParsingException` for an unknown operator. They threw a `SmartEnumNotFoundException`, or an `ArgumentException` for an empty name.
- `ComparisonOperator.List` is in the order of `Value`. It was in the order of `Name`.

For example, a custom operation can compare the operator directly:

```csharp
var config = new QueryKitConfiguration(settings =>
	settings.CustomOperation<Product>((x, op, value) =>
			op == ComparisonOperator.GreaterThanOperator() && x.Stock * x.Price > Convert.ToDecimal(value))
		.HasQueryName("stockValue"));
```

### Do not inherit from an operator class (break 11)

`ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` are sealed, and they have no protected constructors. The `CaseSensitive...` fields of `ComparisonOperator` are `readonly`.

To change the text of an operator, set it in the configuration, for example `config.EqualsOperator = "eq"`. For your own comparison, use `CustomOperation`.

### Remove calls to `FilterParser.LogicalOperatorParser` (break 4)

`FilterParser.LogicalOperatorParser` does not exist, because its type came from Sprache. QueryKit has no replacement for it.

To read a filter, call `FilterParser.ParseFilter`. If you used the member in a parser of your own, write that rule in your parser.

### Remove uses of `QueryKit.Expressions` (break 12)

The five public types of the `QueryKit.Expressions` namespace do not exist: `ArithmeticExpression`, `BinaryArithmeticExpression`, `GroupedArithmeticExpression`, `LiteralArithmeticExpression`, and `PropertyArithmeticExpression`.

To get the expression of an arithmetic filter, call `FilterParser.ParseFilter<T>("(Price * Stock) > 100")`.

### Remove calls to `ReplaceAliasesWithPropertyPaths` (break 13)

`QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths` does not exist. QueryKit does not change the text of a filter to resolve a query name.

Pass the filter with its query names to `ApplyQueryKitFilter` or `ParseFilter`, together with the configuration.

### Remove calls to `ArithmeticOperator.FromSymbol` (break 68)

The method still works, but it is obsolete, and the build gives the warning `CS0618`. QueryKit does not use it. If your build treats warnings as errors, remove the call. Use the fields instead, such as `ArithmeticOperator.Add`.

### Set a text for each operator (break 31)

QueryKit ignores an operator that is configured as an empty text. QueryKit 1.18.0 accepted it, and it then read `Stock % 1` as a comparison. QueryKit 2.0 throws a `ParsingException` for this text.

Remove the line that sets the empty text. An empty text does not turn an operator off, because the default text still works.

## Faults that are fixed

These filters threw or gave a wrong result in 1.18.0. You need to act only if your app relies on the old result.

### Derived number and date properties work (break 26)

You can compare a derived property whose lambda returns a number or a date. QueryKit 1.18.0 threw a `ParsingException`.

If you used a custom operation only for this reason, you can replace it:

```csharp
var profit = new QueryKitConfiguration(settings =>
	settings.DerivedProperty<Product>(x => x.Price - x.Cost).HasQueryName("profit"));
var profitable = products.ApplyQueryKitFilter("profit > 50", profit);
```

### Derived properties with an inner lambda work (break 27)

A derived property can contain a lambda that also reads the row, such as `x => x.Kids.Any(kid => kid.Stock > x.Stock)`. When the item and the row have the same type, QueryKit 1.18.0 mixed up the two parameters. It compared `x.Stock` with itself, so this filter found no rows. Check the results of such a property after the upgrade.

### Paths through two collections work (break 28)

A path through two collections to a collection of values works, such as `Kids.Kids.Tags ^$ "blue"`. QueryKit 1.18.0 threw when the filter ran. You do not need to do anything.

### Your texts for the sounds-like operators work (break 29)

QueryKit uses the texts that you set in `SoundsLikeOperator` and `DoesNotSoundLikeOperator`. QueryKit 1.18.0 ignored them, and read only `~~` and `!~`.

You do not need to do anything. A filter with `~~` or `!~` still works when you set one of these options.

### The SQL of a derived bool property has no cast (break 30)

The SQL of a derived `bool` property no longer has `CAST(... AS boolean)`. The rows are the same. Update each test that compares the SQL text.

### Words that start with n work (break 37)

Only the word `null` means null. QueryKit 1.18.0 read each word that starts with a small `n` as null, and then failed. So `Title == nickname` works when `nickname` is a property. You do not need to do anything.

### Spaces in a list and before a property list work (breaks 38 and 39)

`Stock ^^ [ 9, 25 ]` and `( (Title, Sku) == "salt" )` work. QueryKit 1.18.0 threw a `ParsingException` for them. You do not need to do anything.

### Double parentheses around arithmetic work (break 40)

`((Price + Stock)) > 5` works. QueryKit 1.18.0 threw a `ParsingException`. You do not need to do anything.

### A `Guid?` accepts null with each comparison (break 43)

`ParentId > null` finds nothing, and `ParentId ==* null` finds the rows with no parent. QueryKit 1.18.0 threw for a `Guid?`, and gave this result for the other nullable types. You do not need to do anything.

### A null text in a collection does not stop a filter (break 44)

A null text in a collection follows the rule of a null text property. It does not contain a text, so `Tags @= "salt"` skips it, and `Tags !@= "salt"` finds a row whose only tag is null. For rows in memory, QueryKit 1.18.0 threw a `NullReferenceException`.

If you catch the `NullReferenceException`, or remove the null texts before the filter, you can delete that code.

In a database, the SQL can have one more `IS NOT NULL`. The rows are the same, with one exception: a filter that compares a collection with a property and ignores case, such as `Parts.Name ==* Title`. In QueryKit 1.18.0, a part with no name matched a row with no title. Now a null is not equal to a null in such a filter. This applies to `==*`, `!=*`, `^$*`, and `!^$*`, and to their forms with `%`.

Look for a filter of this kind in your app. To also find the rows where both texts are null, add a clause:

```
Parts.Name ==* Title || (Parts.Name == null && Title == null)
```

### Paths through three collections work in EF Core (break 47)

A path through three collections works in a database query. EF Core threw an `ArgumentException` for it with QueryKit 1.18.0. You do not need to do anything.

### Two `Guid` properties compare (break 48)

`Id == ParentId` compares two properties. QueryKit 1.18.0 threw a `ParsingException`, because it read the name as a `Guid`.

A text operator changes too. `Id @= ParentId` now looks for the `Guid` in `ParentId`. QueryKit 1.18.0 looked for the text `ParentId`, which no `Guid` contains. If you need the old filter, put the text in quotes: `Id @= "ParentId"`.

### An item compares with a property that can be null (break 50)

`Parts.Stock == Rating` works when `Stock` is an `int` and `Rating` is an `int?`, and also in the other direction. The same is true for each other type and its nullable type. QueryKit 1.18.0 threw a `ParsingException`. You do not need to do anything.

### Signed and unsigned numbers compare by value (break 58)

This change applies to members of the types `ushort`, `uint`, and `ulong`, and to an `sbyte` beside a `byte`. QueryKit 1.18.0 changed a negative number to a large one for these types. In a list in memory, `Stock > Balance` skipped a row with a `Balance` of -1 when `Stock` is a `uint`. The reversed filter, `Balance < Stock`, found the row. Now it finds the row, as a database does.

Arithmetic on these types can also give a negative number. When `Stock` is 2, `(Stock - 5) > 0` is false. In a list in memory, a `ulong` divided by a number can have a fraction, as in PostgreSQL. A large result is also correct: `(Hits * Hits) > 5` finds each large `Hits`. QueryKit 1.18.0 kept only a part of a result that did not fit in a `ulong`. The largest result is about 7.9e28. A larger one becomes that number, so do not compare it with a larger `double`.

In a database, this changes only a filter with a negative number, such as `(Stock + -1) > 0` or `(Stock + (1 - 5)) > 0`. The SQL of QueryKit 1.18.0 had 4294967295 in the place of -1.

A list with `AsQueryable()` still gives the old result. Call `ApplyQueryKitFilter` on the list itself.

### A null array has no items beside another array (break 59)

This change applies to a filter in a database that compares two arrays with `!^^`, `%^^`, or `%!^^`. A null array has no items. So `Tags !^^ Author.Tags` and `Tags %^^ Author.Tags` find a row with a null `Tags`. QueryKit 1.18.0 did not find these rows. With `ParameterizeFilterValues`, the same change applies to a list in the filter, such as `Tags !^^ ["a"]`.

To leave these rows out, compare the count of each array, because the count of a null array is null:

```
Tags !^^ Author.Tags && Tags #>= 0 && Author.Tags #>= 0
```

### A computed bool works with a list (break 60)

A derived property that returns a `bool` works with `^^` and the other in operators, such as `is_adult ^^ [true, false]`. QueryKit 1.18.0 threw a `ParsingException`.

A derived property can also return a `bool` for each item of a collection, such as `x => x.Parts.Select(part => part.InStock == (part.Stock > 0))`. In a database, QueryKit 1.18.0 gave wrong rows for this property with a list of two values. Check the results of such a filter after the upgrade.

### A derived class uses the operators of its base class (break 61)

This change applies to a class whose base class declares operators, such as a value object:

```csharp
public abstract class Place
{
	public static bool operator ==(Place? left, Place? right) => left?.City == right?.City;
	// ...
}

public class Address : Place { }
```

When `BillTo` and `ShipTo` have the type `Address`, `BillTo == ShipTo` now calls the operator of `Place`, as C# does. For rows in memory, QueryKit 1.18.0 looked if both were the same object. So it did not find two objects with the same city. The other operators of a base class, such as `>` and `+`, work too. QueryKit 1.18.0 threw a `ParsingException` for them.

The same is true for a property with `HasConversion<string>()`. When only the base class of `Email` declares `==`, `Email == "a@x.com"` now finds rows in memory. QueryKit 1.18.0 found none.

The SQL and the rows of a database are the same.

Check the operators of your base classes. If an operator does not accept null, the filter throws the same exception as your operator. `BillTo == null` and a sort do not call an operator of a base class.

To compare the objects themselves, use a custom operation with `ReferenceEquals`.

### Compare the count of a string array with a count operator (break 62)

`Length` of a `string[]` or an `ImmutableArray<string>` does not work on the right side of a comparison or in arithmetic. `Stock == Tags.Length` throws an `UnknownFilterPropertyException`, and `(Tags.Length + 1) > 2` throws a `ParsingException`. QueryKit 1.18.0 gave rows for a list in memory and threw an exception for a database.

To compare the count with a number, use a count operator: `Tags #> 1`. To compare it with a property, add a derived property for the count, such as `x => x.Tags.Length` with the name `tag_count`, and write it on the left side: `tag_count == Stock`.

### Use a custom operation for delegates and for lists of lists (break 63)

This change applies to two filters on a list in memory that QueryKit 1.18.0 accepted:

- A comparison of two delegates, such as two `Action` properties, throws a `QueryKitMetadataException`. The `QueryKitType` attribute in the message does not help here.
- An in operator on a list of lists throws a `ParsingException`. An example is `Scores ^^ [1]`, where `Scores` is a `List<List<int>>`. QueryKit 1.18.0 already threw for `Scores == 1`.

A custom operation can do both:

```csharp
config.CustomOperation<Game>((x, op, value) => x.Scores.Any(round => round.Contains((int)value))).HasQueryName("has_score");
```

Then write `has_score == 1`.

## Costs to know about

- In an app that you publish with Native AOT, the generated code adds about 2.7 KB for each member of each type that you filter.
- Hot reload does not make a new property available to filters. Restart the app after you add one.
