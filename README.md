# QueryKit 🎛️

QueryKit is a .NET library that makes it easier to query your data by providing a fluent and intuitive syntax for filtering and sorting. The main use case is a lighter weight subset of OData or GraphQL for parsing external filtering and sorting inputs to provide more granular consumption (e.g. a React UI provides filtering controls to filter a worklist). It's inspired by [Sieve](https://github.com/Biarity/Sieve), but with some differences.

## Getting Started

```bash
dotnet add package QueryKit
```

QueryKit needs .NET 10 or .NET 11, and C# 11 or later. It has no other dependencies.

> A filter can have up to 100 terms by default, which keeps a filter from a user from overflowing the stack inside EF Core and stopping the process. See [Parse Limits](#parse-limits).

If we wanted to apply a filter to a `DbSet` called `People`, we just have to do something like this:

```c#
var filterInput = """FirstName == "Jane" && Age > 10""";
var people = _dbContext.People
  	.ApplyQueryKitFilter(filterInput)
  	.ToList();
```

QueryKit will automatically translate this into an expression for you. You can even customize your property names:

```c#
var filterInput = """first == "Jane" && Age > 10""";
var config = new QueryKitConfiguration(config =>
{
    config.Property<Person>(x => x.FirstName).HasQueryName("first");
});
var people = _dbContext.People
  	.ApplyQueryKitFilter(filterInput, config)
  	.ToList();
```

Sorting works too:

```c#
var filterInput = """first == "Jane" && Age > 10""";
var config = new QueryKitConfiguration(config =>
{
    config.Property<Person>(x => x.FirstName).HasQueryName("first");
});
var people = _dbContext.People
  	.ApplyQueryKitFilter(filterInput, config)
  	.ApplyQueryKitSort("first, Age desc", config)
  	.ToList();
```

And that's the basics! There's no services to inject or global set up to worry about, just apply what you want and call it a day. A source generator in the package finds the types that you filter. It covers most C# apps with no work from you. For the cases that need a line of code, see [How QueryKit Finds Your Types](#how-querykit-finds-your-types). For a full list of capables, see below.

## Filtering

### Usage

To apply filters to your queryable, you just need to pass an input string with your filtering input to `ApplyQueryKitFilter` off of a queryable:

```c#
var people = _dbContext.People.ApplyQueryKitFilter("Age < 10").ToList();
```

You can also pass a configuration like this. More on configuration options below.

```c#
var config = new QueryKitConfiguration(config =>
{
    config.Property<SpecialPerson>(x => x.FirstName)
            .HasQueryName("first")
      		.PreventSort();
});
var people = _dbContext.People
  		.ApplyQueryKitFilter("""first == "Jane" && Age < 10""", config)
  		.ToList();
```

### Logical Operators

When filtering, you can use logical operators `&&` for `and` as well as `||` for `or`. For example:

```c#
var input = """FirstName == "Jane" && Age < 10""";
var input = """FirstName == "Jane" || FirstName == "John" """;
```

### Order of Operations

You can use order of operation with parentheses like this:

```c#
var input = """(FirstName == "Jane" && Age < 10) || FirstName == "John" """;
```

### Comparison Operators

There's a wide variety of comparison operators that use the same base syntax as [Sieve](https://github.com/Biarity/Sieve)'s operators. To do a case-insensitive operation, just append a ` *` at the end of the operator.

| Name                  | Operator | Case Insensitive Operator | Count Operator |
| --------------------- | -------- | ------------------------- | -------------- |
| Equals                | ==       | ==*                       | #==            |
| Not Equals            | !=       | !=*                       | #!=            |
| Greater Than          | >        | N/A                       | #>             |
| Less Than             | <        | N/A                       | #<             |
| Greater Than Or Equal | >=       | N/A                       | #>=            |
| Less Than Or Equal    | <=       | N/A                       | #<=            |
| Starts With           | _=       | _=*                       | N/A            |
| Does Not Start With   | !_=      | !_=*                      | N/A            |
| Ends With             | _-=      | _-=*                      | N/A            |
| Does Not End With     | !_-=     | !_-=*                     | N/A            |
| Contains              | @=       | @=*                       | N/A            |
| Does Not Contain      | !@=      | !@=*                      | N/A            |
| Sounds Like           | ~~       | N/A                       | N/A            |
| Does Not Sound Like   | !~       | N/A                       | N/A            |
| Has                   | ^$       | ^$*                       | N/A            |
| Does Not Have         | !^$      | !^$*                      | N/A            |
| In                    | ^^       | ^^*                       | N/A            |
| Not In                | !^^      | !^^*                      | N/A            |

> `Sounds Like` and `Does Not Sound Like` requires a soundex configuration on your DbContext. For more info see [the docs below](#soundex)

Here's an example for the `in` operator:

```c#
var input = """(Age ^^ [20, 30, 40]) && (BirthMonth ^^* ["January", "February", "March"]) || (Id ^^ ["6d623e92-d2cf-4496-a2df-f49fa77328ee"])""";
```

A quoted list item can hold a comma. For example, `Title ^^ ["Warm, with syrup", "Cold"]` has two items: `Warm, with syrup` and `Cold`.

The in operators also read a quoted list as a list, so `Title ^^ "[Pancakes, Beef Stew]"` has two items. For every other operator, a quoted `[...]` is text. For example, `Title == "[draft]"` compares `Title` with the text `[draft]`.

An unquoted `null` in a list means null. For example, `Title ^^ [null, "salt"]` finds the recipes with no title and the recipes with the title `salt`. Quote it to find the text: `Title ^^ ["null", "salt"]`.

### Property List Grouping

Property list grouping allows you to apply a single comparison operation across multiple properties, making it easy to search for a value in any of several fields without writing repetitive conditions.

#### Basic Syntax

Use parentheses with comma-separated property names followed by an operator and value:

```c#
// Search for "paul" in either FirstName OR LastName
var input = """(FirstName, LastName) @=* "paul" """;

// Equivalent to:
// FirstName @=* "paul" || LastName @=* "paul"
```

#### How It Works

Property list grouping uses different logical operators depending on whether you're using positive or negative comparison operators:

**Positive Operators** (uses **OR** logic - match if found in ANY field):
- `==`, `@=`, `@=*`, `_=`, `_=*`, `_-=`, `_-=*`, `^$`, `^^`
- Match if the condition is true for **at least one** property

**Negative Operators** (uses **AND** logic - match if NOT found in ALL fields):
- `!=`, `!@=`, `!@=*`, `!_=`, `!_=*`, `!_-=`, `!_-=*`, `!^$`, `!^^`
- Match only if the condition is true for **every** property

#### Examples

**Case-insensitive search across multiple text fields:**
```c#
var input = """(FirstName, LastName, Email) @=* "john" """;
// Finds records where "john" appears in FirstName OR LastName OR Email
```

**Exact match on any of several properties:**
```c#
var input = """(Status, Type, Category) == "Active" """;
// Finds records where Status, Type, OR Category equals "Active"
```

**Numeric comparison across multiple fields:**
```c#
var input = """(Age, Rating, Score) > 25""";
// Finds records where Age, Rating, OR Score is greater than 25
```

**Negative operators (NOT contains):**
```c#
var input = """(FirstName, LastName) !@=* "test" """;
// Finds records where "test" is NOT in FirstName AND NOT in LastName
// Both fields must not contain "test"
```

**Not equals:**
```c#
var input = """(Status, Type) != "Inactive" """;
// Finds records where Status != "Inactive" AND Type != "Inactive"
// Both fields must not equal "Inactive"
```

#### Advanced Usage

**Combined with other conditions:**
```c#
var input = """(FirstName, LastName) @=* "smith" && Age > 25 && Status == "Active" """;
// Search for "smith" in name fields AND apply additional filters
```

**Multiple property lists in one query:**
```c#
var input = """(FirstName, LastName) @=* "john" && (Email, Phone) @=* "555" """;
// Search across different property groups
```

**Complex logical expressions:**
```c#
var input = """((FirstName, LastName) @=* "smith" || Age == 30) && Status == "Active" """;
// Combine property list grouping with parentheses and other operators
```

**Nested properties:**
```c#
var input = """(Author.Name, Author.Email, Title) @=* "john" """;
// Search across nested object properties
```

**With numeric comparisons:**
```c#
var input = """(Age, YearsOfExperience, Rating) >= 5""";
// Find records where any numeric field meets the criteria
```

#### Use Cases

Property list grouping is particularly useful for:

1. **Search functionality** - Search across multiple text fields (name, email, title, etc.)
2. **Multi-field validation** - Ensure a value doesn't appear in any of several fields
3. **Status checks** - Check if any status field has a particular value
4. **Flexible filtering** - Allow users to search without knowing which specific field contains the data

#### Notes

- Works with **all comparison operators** listed in the comparison operators table
- Can include the **same property multiple times** if needed: `(FirstName, FirstName, LastName)`
- Supports **any number of properties** in the list
- Handles **whitespace** around commas gracefully: `( FirstName , LastName )`
- **Type safety** - All properties in the list should be compatible with the comparison value type
- **Nullable properties** are handled automatically

### Filtering Notes

* Wrap a `string` value in double quotes. `Title == salt` throws a `ParsingException`, because `salt` is not a value and not a property. See [Unquoted Words](#unquoted-words).

  * `null` doesn't need quotes: `var input = "Title == null";`

  * A collection that is not nullable, such as `List<string> Tags`, cannot be compared with `null`. `Tags == null` throws a `QueryKitParsingException`. Use `Tags #== 0` to find an empty collection.

  * `==*` and `!=*` on a text, and `^$*` and `!^$*` on a collection, do not accept `null`, because a null value has no case. `Title ==* null` throws a `QueryKitParsingException`. Use the operator without `*` to compare with null.

  * Double quotes can be escaped by using a similar syntax to raw-string literals introduced in C#11:

    ```c#
    var input = """""Title == """lamb is great on a "gee-ro" not a "gy-ro" sandwich""" """"";
    // OR 
    var input = """""""""Title == """"lamb is great on a "gee-ro" not a "gy-ro" sandwich"""" """"""""";
    ```

  * The full run of quotes at the start of the value is the opening delimiter. The closing delimiter has the same number of quotes. Thus a quote at the start of the value becomes part of the delimiter. For example, `""""hi""""` is the value `hi` with a delimiter of four quotes. It is not the value `"hi"`.

  * To write a value that starts or ends with a double quote, put one space between each delimiter and the value. If the value starts with a space, ends with a space, and has a character that is not a space, QueryKit removes one space from each end. Only the space character counts. QueryKit does not remove tabs. The rule applies to every operator and to the items of a list, for example `Title ^^ [""" "a" """, "b"]`. A quoted item keeps its other spaces, so `Title ^^ [" salt "]` compares `Title` with `salt` and one space on each side.

    | Value in the filter | Value that QueryKit uses |
    | ------------------- | ------------------------ |
    | `""" "hi" """` | `"hi"` |
    | `""" "hi" now """` | `"hi" now` |
    | `""" say "hi" """` | `say "hi"` |
    | `"""  x  """` | `x` with one space on each side |
    | `""" x"""` | `x` with one space before it. Only one end has a space, so QueryKit removes no space. |
    | `"""   """` | Three spaces. QueryKit does not change a value of only spaces. |

    ```c#
    var input = """"Title == """ "hi" """ """";
    ```

* Dates and times use ISO 8601 format and should be surrounded by double quotes:

  * `DateOnly`: `var filterInput = """Birthday == "2022-07-01" """;`
  * `DateTimeOffset`: 
    * `var filterInput = """Birthday == "2022-07-01T00:00:03Z" """;` 
    * QueryKit converts a `DateTimeOffset` value to UTC. `"2022-07-01T00:00:03+01:00"` becomes the same instant with offset 0: `2022-06-30T23:00:03Z`.
  * `DateTime`: `var filterInput = """Birthday == "2022-07-01" """;`
    * `var filterInput = """Birthday == "2022-07-01T00:00:03" """;` 
    * `var filterInput = """Birthday == "2022-07-01T00:00:03+01:00" """;` 
    * QueryKit reads a value without an offset, for example `"2022-07-01T00:00:03"`, as UTC. A value with an offset becomes its UTC time. For a `timestamp without time zone` column, see [Date and Time Values Without an Offset](#date-and-time-values-without-an-offset).

  * `TimeOnly`: 
    * `var filterInput = """Time == "12:30:00" """;`
    * `var filterInput = """Time == "12:30:00.678722" """;`
    * A time fraction keeps every digit. For example, `"12:30:00.5"` is 12:30:00 and 500 milliseconds.
  * In a date and time value, write the zone after the fraction: `2022-07-01T00:00:03.5Z`. An unquoted value with the zone before the fraction (`2022-07-01T00:00:03Z.5`) throws a `ParsingException`.

* `bool` properties need to use `== true`, `== false`, or the same using the `!=` operator. they can not be standalone properies: 

  * ❌ `var input = """Title == "chicken & waffles" && Favorite""";` 
  * ✅ `var input = """Title == "chicken & waffles" && Favorite == true""";` 

#### Unquoted Words

QueryKit accepts a word without quotes on the right side only when the word is one of these values:

* `null` in lowercase, `true`, or `false`.
* A number, a `Guid`, a date, or a time.
* A name of the enum that the left side has, such as `BirthMonth == January`.
* The name of a property that the filter can use. See [Property-to-Property Comparisons](#property-to-property-comparisons).

Any other word throws a `ParsingException`. The same rule applies to each item of a list. In a list and after a property list, the name of a property also throws, because QueryKit does not compare properties there. To compare with the text of a word, quote it: `Title == "salt"`.

#### Complex Example

```c#
var input = """(Title == "lamb" && ((Age >= 25 && Rating < 4.5) || (SpecificDate <= "2022-07-01T00:00:03Z" && Time == "00:00:03")) && (Favorite == true || Email.Value _= "hello@gmail.com"))""";
```

### Property-to-Property Comparisons

QueryKit supports comparing one property directly to another property on the same entity. This allows for dynamic filtering where the comparison value is another field rather than a literal value:

```c#
// Compare two string properties
var input = """FirstName == LastName""";

// Compare numeric properties  
var input = """Age > Rating""";

// Use in complex expressions
var input = """(FirstName != LastName && Age > Rating) || (Score1 <= Score2)""";

// Combine with regular filters
var input = """FirstName == LastName && Age > 21""";
```

Property-to-property comparisons work with all comparison operators and automatically handle type conversions between compatible numeric types (e.g., comparing `int` with `decimal`).

#### Child Property Comparisons

You can also compare child properties to root properties or other child properties:

```c#
// Compare child property to root property
var input = """Author.Name == Title""";

// Compare nested child properties
var input = """Email.Value == CollectionEmail.Value""";

// Mix child and root properties in complex expressions
var input = """Author.Name != Title && Rating > Author.Score""";
```

Child property comparisons work with:
- **Nested Objects**: `Author.Name`, `Email.Value`
- **All Operators**: `==`, `!=`, `>`, `<`, `>=`, `<=`
- **Type Conversion**: Automatic conversion between compatible types
- **Complex Expressions**: Can be combined with logical operators and parentheses

An unquoted dotted name on the right side is always a property path. If it does not resolve to a property, the filter throws `UnknownFilterPropertyException`. A path through a collection (`Ingredients.Name`) also throws. To compare with the literal text, quote it: `Title == "foo.bar"`.

### Arithmetic Expressions

QueryKit supports arithmetic expressions in filters, allowing you to perform calculations directly within your queries. This enables powerful filtering capabilities based on computed values.

#### Basic Arithmetic Operations

```c#
// Addition: Find records where Age + Rating is greater than 50
var input = "(Age + Rating) > 50";

// Subtraction: Find records where Age - Rating is positive
var input = "(Age - Rating) > 0";

// Multiplication: Find records where Price * Quantity exceeds 1000
var input = "(Price * Quantity) > 1000";

// Division: Find records where Total / Count is less than 100
var input = "(Total / Count) < 100";

// Modulo: Find records where ID is even
var input = "(Id % 2) == 0";
```

#### Operator Precedence

Arithmetic expressions follow standard mathematical operator precedence:

```c#
// Multiplication and division before addition and subtraction
var input = "(Price + Tax * Rate) > 100";  // Tax * Rate is calculated first

// Use parentheses to override precedence
var input = "((Price + Tax) * Rate) > 100"; // Addition happens first
```

#### Mixing Properties and Literals

You can combine entity properties with literal numeric values:

```c#
// Property with literal
var input = "(Age - 18) >= 0";   // Age minus 18

// Multiple properties with literals
var input = "(Price * 1.1 + ShippingCost) <= Budget";
```

#### Complex Arithmetic Expressions

Arithmetic expressions can be combined with logical operators and used in complex scenarios:

```c#
// Arithmetic with logical operators
var input = """(Price - Cost) > 300 && Category == "Electronics" """;

// Multiple arithmetic comparisons
var input = "(Score1 + Score2) > 150 && (Score1 - Score2) < 20";

// Nested arithmetic expressions
var input = "((Revenue - Expenses) / Revenue) > 0.1";
```

#### Supported Features

- **All Numeric Types**: `int`, `decimal`, `double`, `float`, `long`, `short`, `byte` and their nullable variants
- **Automatic Type Conversion**: Compatible numeric types are automatically converted for calculations
- **Parentheses**: Use parentheses to control calculation order and group expressions
- **Entity Framework Translation**: All arithmetic expressions are translated to efficient SQL queries
- **Property-to-Property**: Can mix property references with literal values in the same expression
- **Unknown Properties**: An unknown property in an arithmetic expression throws `UnknownFilterPropertyException`, like any other filter property. When `AllowUnknownProperties` is `true`, QueryKit ignores the clause. Arithmetic supports only entity members, so a derived property or a custom operation name is unknown here
- **Collections**: Arithmetic cannot read a property through a collection. `(Rating + 1) == Parts.Stock` throws a `ParsingException`, also when `AllowUnknownProperties` is `true`

#### Examples

```c#
// Calculate profit margin and filter
var profitableItems = _dbContext.Products
    .ApplyQueryKitFilter("((Price - Cost) / Price) > 0.2")
    .ToList();

// Find orders with high shipping ratio
var expensiveShipping = _dbContext.Orders
    .ApplyQueryKitFilter("(ShippingCost / TotalAmount) > 0.15")
    .ToList();

// Complex business logic in one filter
var qualifiedCustomers = _dbContext.Customers
    .ApplyQueryKitFilter("""
        (TotalPurchases / NumberOfOrders) > 500 && 
        (TotalPurchases - TotalRefunds) >= 1000
    """)
    .ToList();
```

#### Filtering Projections
You can also filter on queryable projections like so:
```csharp
var input = $"""info @=* "{fakeAuthorOne.Name}" """;

var config = new QueryKitConfiguration(config =>
{
    config.Property<RecipeDto>(x => x.AuthorInfo).HasQueryName("info");
});

var queryableRecipe = testingServiceScope.DbContext().Recipes
    .Include(x => x.Author)
    .Select(x => new RecipeDto
    {
        Id = x.Id,
        Title = x.Title,
        AuthorName = x.Author.Name,
        AuthorInfo = x.Author.Name + " - " + x.Author.InternalIdentifier
    });
var appliedQueryable = queryableRecipe.ApplyQueryKitFilter(input, config);
var recipes = await appliedQueryable.ToListAsync();
```

#### Filtering Raw SQL Projections

QueryKit can also be used with raw SQL queries via EF Core's `SqlQueryRaw`. This is particularly useful when you need to work with complex SQL queries that include joins, aggregations, or database-specific functions. 

> 💡 You can use projections without using raw sql

Here's an example using a school domain:

```csharp
public class StudentEnrollmentDto
{
    public Guid Id { get; set; }
    public string StudentFirstName { get; set; }
    public string StudentLastName { get; set; }
    public string StudentFullName { get; set; }
    public int StudentAge { get; set; }
    public Guid CourseId { get; set; }
    public string CourseName { get; set; }
    public DateTime EnrolledOn { get; set; }
    public DateTime? CourseStartDate { get; set; }
}

var sql =
$"""
SELECT
    e.id as "Id",
    COALESCE(s.first_name, '') as "StudentFirstName",
    COALESCE(s.last_name, '') as "StudentLastName",
    COALESCE(s.first_name, '') || ' ' || COALESCE(s.last_name, '') as "StudentFullName",
    s.age as "StudentAge",
    e.course_id as "CourseId",
    c.name as "CourseName",
    e.enrolled_on as "EnrolledOn",
    c.start_date as "CourseStartDate"
FROM enrollments e
LEFT JOIN students s ON e.student_id = s.id
LEFT JOIN courses c ON e.course_id = c.id
WHERE e.is_deleted = false
""";

var projection = dbContext.Database.SqlQueryRaw<StudentEnrollmentDto>(sql);

var queryKitConfig = new QueryKitConfiguration(config =>
{
    config.Property<StudentEnrollmentDto>(x => x.StudentFirstName).HasQueryName("studentFirstName");
    config.Property<StudentEnrollmentDto>(x => x.StudentLastName).HasQueryName("studentLastName");
    config.Property<StudentEnrollmentDto>(x => x.StudentFullName).HasQueryName("studentName");
    config.Property<StudentEnrollmentDto>(x => x.StudentAge).HasQueryName("studentAge");
    config.Property<StudentEnrollmentDto>(x => x.CourseId).HasQueryName("courseId");
    config.Property<StudentEnrollmentDto>(x => x.CourseName).HasQueryName("courseName");
    config.Property<StudentEnrollmentDto>(x => x.EnrolledOn).HasQueryName("enrolledOn");
    config.Property<StudentEnrollmentDto>(x => x.CourseStartDate).HasQueryName("courseStartDate");
});

var queryKitData = new QueryKitData
{
    Filters = request.QueryParameters.Filters,
    SortOrder = request.QueryParameters.SortOrder,
    Configuration = queryKitConfig
};

var appliedCollection = projection.ApplyQueryKit(queryKitData);
var results = await appliedCollection.ToListAsync();
```

**Key Points:**
- Raw SQL projections work seamlessly with QueryKit's filtering and sorting
- You can include computed fields (like `StudentFullName`) and nested fields from joins (like `CourseStartDate`)
- Property mappings allow you to use friendly query names that differ from the DTO property names
- The resulting queryable can be further filtered and sorted by QueryKit before materializing to a list

#### Filtering Collections

You can also filter into collections with QueryKit by using most of the normal operators. For example, if I wanted to filter for recipes that only have an ingredient named `salt`, I could do something like this:

```csharp
var input = """"Ingredients.Name == "salt" """";
```

By default, QueryKit will use `Any` under the hood when building this filter, but if you want to use `All`, you just need to prefix the operator with a `%`:

```csharp
var input = """"Ingredients.Stock %>= 1"""";
```

Nested collections can also be filtered:

```csharp	
var input = $"""preparations == "{preparationOne.Text}" """;
var config = new QueryKitConfiguration(settings =>
{
    settings.Property<Recipe>(x => x.Ingredients
        .SelectMany(y => y.Preparations)
        .Select(y => y.Text))
        .HasQueryName("preparations");
});

// Act
var queryableRecipes = testingServiceScope.DbContext().Recipes;
var appliedQueryable = queryableRecipes.ApplyQueryKitFilter(input, config);
var recipes = await appliedQueryable.ToListAsync();
```

If you want to filter a primitve collection like `List<string>` you can use the `Has` or `DoesNotHave` operator (can be case insensitive with the appended `*`):

```csharp
var input = """Tags ^$ "winner" """;
// or
var input = """Tags !^$ "winner" """;
```

If you want to filter on the count of a collection, you can prefix some of the operators with a `#`. For example, if i wanted to get all recipes that have more than 0 ingredients:

```csharp
var input = """"Ingredients #>= 0"""";
```

#### Filtering Enums

You can filter enums with their respective integer value, or with their name. The name is case-sensitive, and the quotes around it are optional:

```csharp
var input = "BirthMonth == 1";
// or
var input = "BirthMonth == January";

public enum BirthMonthEnum
{
    January = 1,
    February = 2,
    //...
}
```

### Settings

#### Property Settings

Filtering is set up to create an expression using the property names you have on your entity, but you can pass in a config to customize things a bit when needed.

* `HasQueryName()` to create a custom alias for a property. For exmaple, we can make `FirstName` aliased to `first`.
* `PreventFilter()` to prevent filtering on a given property. The setting applies in every place that a filter can use the property: the left side, the right side, arithmetic, and a property list, in any letter case. It also applies to derived properties and custom operations. The members below the property are closed too. See [Members Below a Prevented Property](#members-below-a-prevented-property).

```c#
var input = $"""first == "Jane" || Age > 10""";
var config = new QueryKitConfiguration(config =>
{
    config.Property<SpecialPerson>(x => x.FirstName)
            .HasQueryName("first");
    config.Property<SpecialPerson>(x => x.Age)
      		.PreventFilter();
});
```

You can use a query name on the left side of a comparison, in a property list, and in an arithmetic expression. For example, `(first, LastName) == "Jane"` compares `FirstName` and `LastName` with `Jane`. QueryKit does not change text inside a quoted value. For example, `LastName == "first == x"` compares `LastName` with the text `first == x`. A query name ignores case with the rules of the invariant culture, so `FIRST` matches `first` in every culture, also in `tr-TR`.

#### Members Below a Prevented Property

`PreventFilter()` and `PreventSort()` also close each path that goes through the property. When you prevent `Author`, a filter cannot use `Author.Name` or `Author.Address.City`. The same applies to the items of a collection, such as `Ingredients.Name`, and to the members of a .NET type, such as `CreatedAt.Year`.

To open one of these paths, give it its own `Property` mapping:

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.Property<Recipe>(x => x.Author).PreventFilter().PreventSort();
    config.Property<Recipe>(x => x.Author.Name);
});
```

- The nearest mapping on the path decides. Here, `Author.Name` and `Author.Name.Length` are open, and `Author.Id` is closed.
- Each mapping counts, also one that sets only a query name or a maximum depth.
- `PreventFilter` and `PreventSort` are independent. A property that has only `PreventFilter` does not close a sort. So below a prevented property, a mapping with only `PreventFilter` opens the sort by that member.
- A mapping applies to its path in every type that uses the configuration. If two types need different rules for `Author`, use two configurations.
- A derived property or a custom operation can read a prevented property. You write its lambda, so you decide what it shows. Give it a query name that is not the path of a member.
- A prevented derived property closes only its own name. To close a member and the members below it, use `Property`.
- A mapping for the `Length` of an array does not open it. Use a derived property with a query name.

#### Derived Properties

You can also expose custom derived properties for consumption. Just be sure that Linq can handle them in a db query if you're using it that way.

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.DerivedProperty<Person>(p => p.FirstName + " " + p.LastName).HasQueryName("fullname");
    config.DerivedProperty<Person>(p => p.Age >= 18 && p.FirstName == "John").HasQueryName("adult_johns");
});

var input = $"""(fullname @=* "John Doe") && age >= 18""";
// or
var input = $"""adult_johns == true""";
```

#### Custom Operations

For more complex business logic that can't be expressed as simple derived properties, you can define custom operations. These allow you to encapsulate sophisticated filtering logic that can access related data, perform calculations, or implement domain-specific rules.

```csharp
var config = new QueryKitConfiguration(config =>
{
    // Define a custom operation that checks if a book has sold more than X units in the last 10 days
    config.CustomOperation<Book>((x, op, value) => 
        x.Orders.Where(y => y.OrderDate > DateTime.UtcNow.AddDays(-10))
               .Sum(o => o.Quantity) > (int)value)
        .HasQueryName("SoldUnitsMoreThan10Days");
    
    // Custom operation for VIP customer detection
    config.CustomOperation<Customer>((x, op, value) => 
        (bool)value ? 
            (x.TotalPurchases > 10000 && x.AccountAge > 365 && x.FirstName.Contains("VIP")) :
            !(x.TotalPurchases > 10000 && x.AccountAge > 365 && x.FirstName.Contains("VIP")))
        .HasQueryName("isVipCustomer");
    
    // Custom operation with date parameter handling
    config.CustomOperation<Order>((x, op, value) => 
        x.OrderDate > (DateTime)value)
        .HasQueryName("isAfterDate");
});

// Usage examples:
var input = """SoldUnitsMoreThan10Days > 100""";        // Books that sold more than 100 units
var input = """isVipCustomer == true""";                // VIP customers only
var input = """isAfterDate == "2023-06-15T00:00:00Z" """; // Orders after specific date
```

**Custom Operation Features:**

- **Business Logic Encapsulation**: Complex domain logic can be centralized and reused
- **Related Data Access**: Can navigate to related entities and collections (e.g., `x.Orders`, `x.Items`)
- **Operator Access**: The operation receives the comparison operator being used
- **Type-Safe Parameters**: Automatic conversion of string values to appropriate types (bool, int, decimal, DateTime, etc.)
- **Entity Framework Compatible**: Generated expressions translate to efficient SQL queries

**Common Use Cases:**

- **Performance Metrics**: Calculate efficiency ratios, averages, or complex aggregations
- **Business Intelligence**: Revenue calculations, customer scoring, inventory analysis
- **Time-Based Logic**: Recent activity checks, age calculations, expiration rules
- **Customer Segmentation**: VIP status, loyalty tiers, purchase behavior patterns
- **Quality Control**: Average ratings, compliance checks, threshold validations

**Parameter Type Conversion:**

Custom operations automatically handle common data types:

```csharp
// Boolean parameters
var input = """isEligible == true""";      // Converts "true" to bool

// Numeric parameters  
var input = """totalScore > 85.5""";       // Converts "85.5" to decimal/double
var input = """itemCount >= 10""";         // Converts "10" to int

// Date parameters
var input = """lastLoginAfter == "2023-12-01T00:00:00Z" """; // Converts to DateTime

// String parameters (with quotes)
var input = """categoryMatches == "electronics" """; // Keeps as string
```

Custom operations provide a powerful way to extend QueryKit's filtering capabilities while maintaining type safety and Entity Framework compatibility.

#### Custom Operators

You can also add custom comparison operators to your config if you'd like:
```csharp
var config = new QueryKitConfiguration(config =>
{
    config.EqualsOperator = "@@$";
    config.CaseInsensitiveAppendix = "$";
    config.AndOperator = "and";
});
```

If you want to use it globally, you can make a base implementation like this:

```csharp
public class CustomQueryKitConfiguration : QueryKitConfiguration
{
    public CustomQueryKitConfiguration(Action<QueryKitSettings>? configureSettings = null)
        : base(settings => 
        {
            settings.EqualsOperator = "eq";
            settings.NotEqualsOperator = "neq";
            settings.GreaterThanOperator = "gt";
            settings.GreaterThanOrEqualOperator = "gte";
            settings.LessThanOperator = "lt";
            settings.LessThanOrEqualOperator = "lte";
            settings.ContainsOperator = "ct";
            settings.StartsWithOperator = "sw";
            settings.EndsWithOperator = "ew";
            settings.NotContainsOperator = "nct";
            settings.NotStartsWithOperator = "nsw";
            settings.NotEndsWithOperator = "new";
            settings.AndOperator = "and";
            settings.OrOperator = "or";
            settings.CaseInsensitiveAppendix = "i";

            configureSettings?.Invoke(settings);
        })
    {
    }
}

// ---

var input = """Title eqi "Pancakes" and Rating gt 10""";
var config = new CustomQueryKitConfiguration();
var filterExpression = FilterParser.ParseFilter<Recipe>(input, config);
```

> **Note**
> Spaces must be used around the comparison operator when using custom values.
> `Title @@$ "titilating"` ✅ 
> `Title@@$"titilating"` ❌

QueryKit ignores an operator that you set to an empty text, and the default text still works.

QueryKit reads a custom operator only where an operator can stand. Operator text inside a quoted value does not change. For example, `Title eq "salt and pepper"` compares `Title` with `salt and pepper`.

#### Allow Unknown Properties

By default, QueryKit will throw an error if it doesn't recognize a property name, If you want to loosen the reigns here a bit, you can set `AllowUnknownProperties` to `true` in your config. When active, unknown properties will be ignored in the expression resolution.
```csharp
var config = new QueryKitConfiguration(config =>
{
    config.AllowUnknownProperties = true;
});
var filterExpression = FilterParser.ParseFilter<Recipe>(input, config);
```

#### Allow List

By default, a filter or a sort can use every member of the type. This includes a member of a member, such as `StartsAt.Ticks`. Set `UseAllowList` to `true` to limit filters and sorts to the properties that your configuration names. A property is on the list when it has a `Property` mapping, or when it is a derived property or a custom operation.

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.UseAllowList = true;
    config.Property<Recipe>(x => x.Title);
    config.Property<Recipe>(x => x.Rating).PreventSort();
    config.Property<Recipe>(x => x.Author.Name).HasQueryName("chef");
});
```

- A mapping allows only its own path. `Author.Name` does not allow `Author` or `Author.Id`, and `CreatedAt` does not allow `CreatedAt.Year`.
- A property that is not on the list is unknown. A filter on it throws `UnknownFilterPropertyException`, and a sort on it throws `SortParsingException`. For a filter, when `AllowUnknownProperties` is `true`, `IgnoredClauseBehavior` decides what happens to the clause.
- A sort on a custom operation throws `SortParsingException`, because a custom operation has no sort expression.
- `PreventFilter` and `PreventSort` still apply to a property on the list. For example, `Rating` above can filter but cannot sort.
- On the right side of a comparison, one word that is not on the list throws a `ParsingException`, the same as any unknown word. `Title == Sku` throws when `Sku` is not on the list.

`UseAllowList` comes from the `IQueryKitAllowList` interface, so a custom configuration class can implement it directly.

#### Case-Insensitive Comparison Mode

By default, QueryKit uses `ToLower()` (which EF Core translates to `LOWER()` in SQL) for case-insensitive string operators like `@=*`, `_=*`, `==*`, etc. If your data is normalized to uppercase, you can switch to `ToUpper()` / `UPPER()` to maintain index efficiency.

```csharp
var config = new QueryKitConfiguration(settings =>
{
    settings.CaseInsensitiveComparison = CaseInsensitiveMode.Upper;
});
```

This is particularly useful when:
- Data is stored in uppercase for consistency
- Database indexes are defined on uppercase column values (e.g., `CREATE INDEX ON people (UPPER(email))`)
- You need SARGable queries for better performance

**Per-property override.** You can also set the mode for one property. This setting overrides the global setting:

```csharp
var config = new QueryKitConfiguration(settings =>
{
    settings.CaseInsensitiveComparison = CaseInsensitiveMode.Lower; // global default
    settings.Property<Person>(x => x.Email).HasCaseInsensitiveMode(CaseInsensitiveMode.Upper);
});
```

#### Max Property Depth

You can limit the depth of nested property access to prevent deeply nested queries. This is useful for security and performance reasons when exposing QueryKit to external consumers.

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.MaxPropertyDepth = 2; // Allow up to 2 levels of nesting (e.g., Author.Address.City)
});

// These will work:
// "Author.Name" (depth 1)
// "Author.Address.City" (depth 2)

// This will throw QueryKitPropertyDepthExceededException:
// "Author.Address.Country.Name" (depth 3)
```

You can also override the global depth limit for specific properties:

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.MaxPropertyDepth = 1; // Global limit of 1
    config.Property<Book>(x => x.Author).HasMaxDepth(2); // Allow Author to go deeper
});

// "Title" works (depth 0)
// "Author.Name" works (depth 1, within global limit)
// "Author.Address.City" works (depth 2, uses per-property override)
// "Publisher.Address.City" throws (depth 2, exceeds global limit of 1)
```

The override applies only to the property and the paths below it. For example, `HasMaxDepth` on `Address` does not apply to `AddressBackup.State`, so `AddressBackup.State` uses the global limit.

**Depth Calculation:**
- `Title` = depth 0 (root property)
- `Author.Name` = depth 1 (one level of nesting)
- `Author.Address.City` = depth 2 (two levels of nesting)

Setting `MaxPropertyDepth = 0` only allows root-level properties. A `null` value (default) allows unlimited depth.

The limit applies to every property path in a filter, also to a property path inside an arithmetic expression. For example, `(Author.Rating + 0) > 1` throws when `MaxPropertyDepth = 0`.

#### Parameterize Filter Values

By default (`ParameterizeFilterValues = true`), QueryKit sends filter values as SQL parameters. Parameters let EF Core reuse one compiled query and one database plan across calls that differ only in their filter values. Set `ParameterizeFilterValues` to `false` to write each filter value into the SQL as a literal constant.

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.ParameterizeFilterValues = false;
});
var filterExpression = FilterParser.ParseFilter<Recipe>(input, config);
```

#### Date and Time Values Without an Offset

`DateTimeKindForValuesWithoutOffset` sets the `DateTimeKind` of a `DateTime` filter value that has no offset, for example `"2024-01-15T08:00:00"`. The setting applies to a single value, a quoted value, a value in a `^^` list, and a custom operation value.

| Value | A value without an offset | A value with an offset | Use it for |
|---|---|---|---|
| `DateTimeKind.Utc` (default) | UTC, same wall-clock time | Its UTC time, kind `Utc` | A `timestamp with time zone` (`timestamptz`) column |
| `DateTimeKind.Unspecified` | Same wall-clock time, kind `Unspecified` | Its UTC time, kind `Unspecified` | A `timestamp without time zone` column |
| `DateTimeKind.Local` | The server time zone, kind `Local` | Its server-local time, kind `Local` | A column that holds server-local times |

Npgsql needs a `Utc` value for a `timestamptz` column and rejects a `Utc` value for a `timestamp without time zone` column. The setting applies to every `DateTime` property in the filter. Thus one filter cannot compare a `timestamptz` column and a `timestamp without time zone` column on Npgsql.

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.DateTimeKindForValuesWithoutOffset = DateTimeKind.Unspecified;
});
var filterExpression = FilterParser.ParseFilter<Recipe>(input, config);
```

With `Unspecified` or `Local`, and with `ParameterizeFilterValues = false`, a list with two or more items fails on a `timestamp without time zone` column. EF Core writes the wrong SQL type for a constant list of dates. The default, SQL parameters, does not have this fault.

A `DateTimeOffset` value is always UTC. With `DateTimeKind.Local`, QueryKit reads a `DateTimeOffset` value without an offset in the server time zone and then converts it to UTC. With the other values, QueryKit reads it as UTC.

#### Ignored Clause Behavior

`IgnoredClauseBehavior`, `ParameterizeFilterValues`, and `DateTimeKindForValuesWithoutOffset` all come from the `IQueryKitFilterBehavior` interface. `QueryKitConfiguration` implements this interface, so a custom configuration class can implement `IQueryKitFilterBehavior` directly instead.

`IgnoredClauseBehavior` controls what QueryKit does with a clause on a property that has `PreventFilter`, or on an unknown property when `AllowUnknownProperties` is `true`. The default is `IgnoredClauseBehavior.Remove`, which drops the clause, so a logical operator with a removed side keeps only its other side. Set `IgnoredClauseBehavior` to `IgnoredClauseBehavior.ReplaceWithTrue` to keep the shape of the expression. This value replaces the clause with `true == true`, so an `||` beside it is then true for every row. With `ReplaceWithTrue`, a property-list clause (for example `(FirstName, Title) @=* "x"`) where every property is prevented gives a plain `true` instead, not `true == true`.

With the default, the client gets no error, and a filter that has only removed clauses returns every row. Set `IgnoredClauseBehavior` to `IgnoredClauseBehavior.Throw` to refuse the filter instead. A clause on a property that has `PreventFilter` then throws a `PreventedPropertyException`, and a sort on a property that has `PreventSort` throws the same exception. Its `PropertyName` holds the property as the client wrote it. A clause on an unknown property throws `UnknownFilterPropertyException`, also when `AllowUnknownProperties` is `true`.

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.AllowUnknownProperties = true;
    config.IgnoredClauseBehavior = IgnoredClauseBehavior.ReplaceWithTrue;
});
var filterExpression = FilterParser.ParseFilter<Recipe>(input, config);
```

#### Parse Limits

A filter can have up to 100 terms, up to 100 levels of nested parentheses, and up to 5,000 characters. Three settings change these limits:

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.MaxTerms = 50;
    config.MaxNestingDepth = 5;
    config.MaxInputLength = 20_000;
});
var filterExpression = FilterParser.ParseFilter<Recipe>(input, config);
```

- `MaxTerms` is a number of terms in the whole filter. A term is one name in a property path, or one name or number in arithmetic. A filter that goes over the limit throws a `QueryKitTermCountExceededException`. The default is 100. To turn the limit off, use `int.MaxValue`.
- `MaxNestingDepth` is a number of levels of parentheses. A logical group, an arithmetic group, and a property list each count as one level. A `(` or `)` inside a quoted value does not count. A filter that goes over the limit throws a `QueryKitNestingDepthExceededException`. The default is 100. To turn the limit off, use `int.MaxValue`.
- `MaxInputLength` is a number of characters. A filter that goes over the limit throws a `QueryKitInputLengthExceededException` before parsing starts. The default is 5,000. To turn the limit off, use `int.MaxValue`. A list of about 127 GUIDs in quotes has 5,000 characters, so an app that sends longer lists needs a higher limit.

| Filter | Terms |
|---|---|
| `Age > 25` | 1 |
| `Author.Recipe.Title == "salt"` | 3 |
| `Age > Rating` | 2 |
| `(Title, Author.Name) == "salt"` | 3 |
| `(Age + 1 + 1) > 5` | 3 |
| `Age ^^ [1, 2, 3, 4]` | 1 |

The values in a list do not count. So to compare one property with many values, use one `^^` with a list, and not many `==` clauses. An unquoted word on the right side, such as an enum value, counts as a name. The words `true`, `false`, and `null` do not count.

`MaxTerms` protects the process. EF Core reads the expression tree with recursion, and each clause, each arithmetic operand, and each step of a path makes the tree deeper. A filter with too many of them overflows the stack inside EF Core. That stops the process, and your app cannot catch it. A list with `AsQueryable()` has the same risk. When a filter or a sort needs more stack than the thread has for the code of QueryKit itself, QueryKit throws a `ParsingException`.

The limit of 100 terms is for threads with a stack of 1 MB or more. In our tests on 1 MB, EF Core overflowed at a little over 400 clauses. For the steps of one path, the lowest value was 162, and most tests overflowed at about 200. So the default keeps more than a third of the stack free, also in the worst case that we found. Before you set a higher limit, check the stack size of the threads that run your queries, and test your longest filters on such a thread. Some hosts, such as IIS in-process hosting, run queries on threads with a small stack. On 512 KB, 100 ordinary clauses still pass, but a filter of only path steps can overflow the stack. For these threads, set a lower limit in proportion, such as 50 for 512 KB and 25 for 256 KB.

`MaxTerms` does not cover these cases:

- A query name that you map to a long path. `HasQueryName("chef")` on `Author.Recipe.Author.Name` counts as one name. Keep such paths short, or set a lower limit.
- A derived property or a custom operation. Each one also counts as one name, whatever the size of its lambda.
- A sort. The limits apply only to filters. If your app accepts sorts from users, check the length of the sort string.

For rows in memory, LINQ reads the rows after `ApplyQueryKitFilter` returns. If your app reads them on a thread with a smaller stack, QueryKit throws an `InsufficientExecutionStackException` there. For a sort with thousands of keys, LINQ itself can overflow the smaller stack.

The settings come from the `IQueryKitParseLimits` interface. `QueryKitConfiguration` implements this interface, so a custom configuration class can implement `IQueryKitParseLimits` directly instead. A custom configuration class that does not implement it gets the default limits.

### Nested Objects

Say we have a nested object like this:

```C#

public class SpecialPerson
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public EmailAddress Email { get; set; }
}

public class EmailAddress : ValueObject
{
    public EmailAddress(string? value)
    {
        Value = value;
    }
    
    public string? Value { get; private set; }
}
```

To actually use the nested properties, you can do something like this:

```c#
var input = $"""Email.Value == "{value}" """;

// or with an alias...
var input = $"""email == "hello@gmail.com" """;
var config = new QueryKitConfiguration(config =>
{
    config.Property<SpecialPerson>(x => x.Email.Value).HasQueryName("email");
});
```

Note, with EF core, your QueryKit configuration depends on how you've configured the property:

```c#
public sealed class PersonConfiguration : IEntityTypeConfiguration<SpecialPerson>
{
    public void Configure(EntityTypeBuilder<SpecialPerson> builder)
    {
        builder.HasKey(x => x.Id);

      	// Option 1 (as of .NET 8) - ComplexProperty
      	// QueryKit: config.Property<SpecialPerson>(x => x.Email.Value).HasQueryName("email");
      	builder.ComplexProperty(x => x.Email,
            x => x.Property(y => y.Value)
                .HasColumnName("email"));

      	// Option 2 - HasConversion (see HasConversion support below)
      	// QueryKit: config.Property<SpecialPerson>(x => x.Email).HasQueryName("email").HasConversion<string>();
        builder.Property(x => x.Email)
            .HasConversion(x => x.Value, x => new EmailAddress(x))
            .HasColumnName("email");

        // Option 3 - OwnsOne
        // QueryKit: config.Property<SpecialPerson>(x => x.Email.Value).HasQueryName("email");
        builder.OwnsOne(x => x.Email, opts =>
        {
            opts.Property(x => x.Value).HasColumnName("email");
        }).Navigation(x => x.Email)
            .IsRequired();
    }
}
```

**Key Distinction:**
- **HasConversion**: Use `x => x.Email` in QueryKit (point to parent property)
- **ComplexProperty/OwnsOne**: Use `x => x.Email.Value` in QueryKit (point to nested property)

### HasConversion Support

For properties configured with EF Core's `HasConversion`, QueryKit provides special support that allows you to filter against the property directly without needing to access nested values. Use the `HasConversion<TTarget>()` configuration method:

```c#
// EF configuration with HasConversion
builder.Property(x => x.Email)
    .HasConversion(x => x.Value, x => new EmailAddress(x))
    .HasColumnName("email");

// QueryKit configuration for HasConversion properties
var config = new QueryKitConfiguration(config =>
{
    config.Property<SpecialPerson>(x => x.Email)  // Point to Email property, NOT Email.Value
        .HasQueryName("email")
        .HasConversion<string>(); // Specify the target type used in HasConversion
});

// Now you can filter directly against the property:
var input = """email == "hello@gmail.com" """;
var people = _dbContext.People
    .ApplyQueryKitFilter(input, config)
    .ToList();
```

This allows you to use `Email == "value"` syntax instead of `Email.Value == "value"` when the property is configured with HasConversion in EF Core. The `HasConversion<TTarget>()` method tells QueryKit what the conversion target type is so it can handle the type conversion properly.

QueryKit finds the conversion by the property, with or without a query name. A `null` value, such as `email == null`, compares the property against null. A nullable struct property also uses the conversion. QueryKit reads a number, an enum, or a Guid by its own type, so `HasConversion<string>()` on these properties does not change the filter.

> **Important:** When using `HasConversion` in EF Core, you MUST configure the property in QueryKit using `x => x.Email`, not `x => x.Email.Value`. The conversion is on the parent property, so pointing to the nested `.Value` property will cause EF Core translation errors. Use `x => x.Email.Value` only when using `ComplexProperty` or `OwnsOne` without HasConversion.

## Sorting

Sorting is a more simplistic flow. It's just an input with a comma delimited list of properties to sort by. 

### Rules

* use `asc` or `desc` to designate if you want it to be ascending or descending. If neither is used, QueryKit will assume `asc`
* You can use Sieve syntax as well by prefixing a property with `-` to designate it as `desc`. The `-` decides the order, so `-Age asc` is also descending
* Spaces after commas are optional

So all of these are valid:

```c#
var input = "Title";
var input = "Title, Age desc";
var input = "Title desc, Age desc";
var input = "Title, Age";
var input = "Title asc, -Age";
var input = "Title, -Age";
```

### Property Settings

Sorting is set up to create an expression using the property names you have on your entity, but you can pass in a config to customize things a bit when needed.

* Just as with filtering, `HasQueryName()` to create a custom alias for a property. For exmaple, we can make `FirstName` aliased to `first`.
* `PreventSort()` to prevent sorting on a given property. The setting applies in any letter case, also when the sort uses the member name of a property that has a query name. It also applies to derived properties. The members below the property are closed too. See [Members Below a Prevented Property](#members-below-a-prevented-property).

```c#
var input = "Age desc, first";
var config = new QueryKitConfiguration(config =>
{
    config.Property<SpecialPerson>(x => x.FirstName)
          .HasQueryName("first")
          .PreventSort();
});
```

## Aggregate QueryKit Application

If you want to apply filtering and sorting in one fell swoop, you can do something like this:

```csharp
var config = new QueryKitConfiguration(config =>
{
    config.Property<Person>(x => x.FirstName).HasQueryName("first");
});
var people = _dbContext.People
  	.ApplyQueryKit(new QueryKitData() 
        {
            Filters = """first == "Jane" && Age > 10""",
            SortOrder = "first, Age desc",
            Configuration = config
        })
  	.ToList();
```

## Using QueryKit on Enumerables
You can use QueryKit on any `IEnumerable<T>` as well. Just be sure to use the `ApplyQueryKitFilter` and `ApplyQueryKitSort` methods off of the enumerable.

For example
```csharp
var recipeOne = new FakeRecipeBuilder().Build();
var recipeTwo = new FakeRecipeBuilder().Build();
var listOfRecipes = new List<Recipe> { recipeOne, recipeTwo };

var input = $"""{nameof(Recipe.Title)} == "{recipeOne.Title}" """;

var filteredRecipes = listOfRecipes.ApplyQueryKitFilter(input).ToList();
````

A null on the path of a filter does not throw. It is a null value, and a null collection has no items, as in a database. For example, `Author.Name == "salt"` does not match a recipe with no `Author`, and `Author.Name != "salt"` matches it. Load each relation that a filter reads, because QueryKit cannot see the difference between a relation that is null and one that your app did not load.

A list with `AsQueryable()` runs the expression that a database gets, so a null on the path throws a `NullReferenceException` there.


## How QueryKit Finds Your Types

QueryKit reads your types with generated code, not with reflection. The source generator in the package looks for each QueryKit call in your project, such as `ApplyQueryKitFilter`, and generates the code for the type that the call names. It also follows your own generic methods. If `Search<T>` calls `ApplyQueryKitFilter`, then `Search<Order>` is enough for `Order`.

The method and its use can be in different projects. If one project has `IRepository<T>`, another project implements it with `ApplyQueryKitFilter`, and a service has the constructor `GetOrders(IRepository<Order> orders)`, then your app can filter `Order`. QueryKit reads the public signatures of the projects that your app references. It cannot read their method bodies.

A filter can use the public fields of a type, and the public properties that have a public getter. QueryKit cannot filter a type that is `private`, `protected`, or `file`. Make such a type `internal` or `public`.

Reference each project whose types you filter. A filter cannot find a member when your project does not reference the assembly of its type.

The build tells you when QueryKit cannot read a type or a member that a filter needs. The message has the fix. When QueryKit is not sure, the message is information. An editor shows it, and `dotnet build` does not. To see it in a build, set its level in a `.globalconfig` file, for example `dotnet_diagnostic.QK012.severity = warning`.

### Register a Type With `QueryKitType`

The generator cannot find a type that no code in your project names. An example is a type that your app picks at run time. Such a filter throws a `QueryKitMetadataException`. Its message has the line to add:

```csharp
using QueryKit;

[assembly: QueryKitType(typeof(Order))]
```

You need this line in these cases:

* Only run-time code, such as `MakeGenericMethod`, picks the type. For `dynamic` rows, the information `QK012` tells you.
* Only a method body of another project gives the type to a generic interface, such as `IRepository<T>`. The information `QK013` tells you when QueryKit finds no use of the interface.
* Only a derived property returns the type, and its lambda is in another assembly. The information `QK012` tells you.
* A library filters the type, and the library was built without the generator of QueryKit 2.0. A build warning (`QK014`) tells you.
* The type is used only in a `.razor` file, or in other code that a source generator writes. One generator cannot read the output of another. A build error (`QK007`) or a build warning (`QK008`) gives you the line.
* The path goes more than one member into a .NET type, and a type in the middle is not a `string`, a number, a date, a time, or a `Guid`. For example, a filter on `Site.Host.Length` needs no line, because `Host` is a `string`.
* `DbContextType` is a closed generic type, such as `AppDbContext<Tenant>`.

For a member that another generator makes, such as a property from `[ObservableProperty]` on a field, the attribute does not help. Declare the member in your own code, for example as a partial property. A build warning (`QK009`) tells you about each one.

### F# and Visual Basic

A source generator writes C#, so it does not run in an F# or a Visual Basic project. Put the registration in a small C# project:

1. Put the types that you filter in a library project, such as `Domain`.
2. Add a C# project, such as `Shop.Registration`, that references `QueryKit` and `Domain`.
3. In the C# project, add one line for each type that you filter:

    ```csharp
    [assembly: QueryKit.QueryKitType(typeof(Domain.Invoice))]
    ```

4. Reference the C# project from your app, and call its `Load` method before the first filter:

    ```fsharp
    QueryKit.Generated.Shop_RegistrationShapes.Load()
    let large = invoices.AsQueryable().ApplyQueryKitFilter("Total > 5").ToList()
    ```

The name of the class is the assembly name of the C# project, and then `Shapes`. An underscore replaces each character that C# does not allow in a name, such as the dot in `Shop.Registration`.

Also add a line for a type that only a derived property returns, and for a `DbContext` that has a `SoundsLike` method.

### Native AOT

QueryKit works in an app that you publish with Native AOT. The app can parse filters and sorts, and it can filter and sort an `IEnumerable<T>`.

**EF Core cannot run a QueryKit filter under Native AOT.** EF Core supports only queries that it can read from your source code at build time. Its documentation says that [dynamic queries are not supported](https://learn.microsoft.com/en-us/ef/core/performance/nativeaot-and-precompiled-queries#dynamic-queries-are-not-supported). A filter that arrives as text is a dynamic query. If your app queries a database through EF Core, publish it without Native AOT.

For rows in memory, call QueryKit on the `IEnumerable<T>`. Do not call `AsQueryable()` first, because .NET marks that method as unsafe for Native AOT.

## Error Handling

If you want to capture errors to easily throw a `400`, you can add error handling around these exceptions:

* A `QueryKitException` is the base class for all of the exceptions listed below. This can be caught to catch
any exception thrown by QueryKit.
* A `ParsingException` will be thrown when there is an invalid operator, bad syntax is used, or a value does not fit the property. An unquoted string value, such as `Title == salt`, is bad syntax. See [Unquoted Words](#unquoted-words).
* An `UnknownFilterPropertyException` will be thrown if a property is not recognized during filtering
* A `SortParsingException` will be thrown if a property or operation is not recognized during sorting
* A `PreventedPropertyException` will be thrown for a filter or sort on a prevented property when `IgnoredClauseBehavior` is `Throw`. See [Ignored Clause Behavior](#ignored-clause-behavior).
* A `QueryKitDbContextTypeException` will be thrown when trying to use a `DbContext` specific workflow without passing that context (e.g. SoundEx)
* A `SoundsLikeNotImplementedException` will be thrown when trying to use `soundex` on a `DbContext` that doesn't have it implemented.
* A `QueryKitMetadataException` will be thrown when the source generator did not find the type. See [How QueryKit Finds Your Types](#how-querykit-finds-your-types). This is a fault in the app, not in the input of the client, so do not answer it with a `400`.
* A `QueryKitParsingException` is a more generic error that will include specific details on a more granular error in the parsing pipeline.
* A `QueryKitPropertyDepthExceededException` will be thrown when a property path exceeds the configured `MaxPropertyDepth` limit.
* A `QueryKitInputLengthExceededException` will be thrown when a filter string exceeds the configured `MaxInputLength` limit.
* A `QueryKitNestingDepthExceededException` will be thrown when a filter string exceeds the `MaxNestingDepth` limit. The default limit is 100 levels.
* A `QueryKitTermCountExceededException` will be thrown when a filter string exceeds the `MaxTerms` limit. The default limit is 100 terms.

Read the data of an exception from its properties, not from its message. A message can change in a later version.

| Exception | Properties |
|---|---|
| `UnknownFilterPropertyException` | `PropertyName` |
| `SortParsingException` | `PropertyName` |
| `PreventedPropertyException` | `PropertyName` |
| `QueryKitMetadataException` | `Type` |
| `ParsingException` | `PropertyName`, `TargetType`, and `Value` for a value that does not convert. `Line` and `Column` for a syntax failure. |
| `QueryKitParsingException` | `Reason` (a `QueryKitParsingReason`, for example `NeedsList` or `RefusesNull`) and `Operator` |

`ParsingException.Value` is the text that the client sent. Treat it as user input, for example before you write it to a log.

## SoundEx

The `Sounds Like` and `Does Not Sound Like` operators require a soundex configuration on any `DbContext` that contain your `DbSet` being filtered on. Something like the below should work. The `SoundsLike` method does not need to implement anything and is just used as a pointer to the db method.

```csharp
public class ExampleDbContext : DbContext
{
    public ExampleDbContext(DbContextOptions<TestingDbContext> options)
        : base(options)
    {
    }
    
    [DbFunction (Name = "SOUNDEX", IsBuiltIn = true)]
    public static string SoundsLike(string query) => throw new NotImplementedException();

    public DbSet<People> MyPeople { get; set; }
    
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasPostgresExtension("fuzzystrmatch");
    }
}
```

> ⭐️ Note that with Postgres, something like `modelBuilder.HasPostgresExtension("fuzzystrmatch");` will need to be added like the example along with a migration for adding the extension.

You can even use this on a normal `IQueryable` like this: 
```csharp
var waffleRecipes = _dbContext.MyPeople
  .Where(x => ExampleDbContext.SoundsLike(x.LastName) == ExampleDbContext.SoundsLike("devito"))
  .ToList();
```

### Usage

Once your `DbContext` is configured to allow soundex, you'll need to provide that `DbContext` type in your QueryKit config. This is because, as of now, there is no reliable way to get the `DbContext` from an `IQueryable`.

```csharp
var input = $"""LastName ~~ "devito" """;

// Act
var queryablePeople = testingServiceScope.DbContext().People;
var appliedQueryable = queryablePeople.ApplyQueryKitFilter(input, new QueryKitConfiguration(o =>
{
    o.DbContextType = typeof(TestingDbContext);
}));
var people = await appliedQueryable.ToListAsync();
```

## Community Projects
- [Fluent QueryKit](https://github.com/CLFPosthumus/fluent-querykit) for easy usage in javascript or typescript projects.
- [QueryKit Builder](https://github.com/notlimey/querykit-builder) a TypeScript query builder designed to work with