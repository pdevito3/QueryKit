# QueryKit 2.0

QueryKit 2.0 reads the same filter and sort strings as 1.18.0. It finds your types with a source generator, uses no reflection, and has no dependencies.

This version has breaking changes. Read the [migration guide](migration.md) before you upgrade.

## Do these things when you upgrade

- **Move to .NET 10 or .NET 11.** The package has no other targets. It needs C# 11 or later.
- **Quote text values in filters.** `Title == salt` throws a `ParsingException`. Write `Title == "salt"`.
- **Look for filters with more than 100 terms.** Such a filter throws a `QueryKitTermCountExceededException`. A term is one name in a property path, or one name or number in arithmetic. An unquoted word on the right side, such as an enum value, also counts. For many values of one property, use `^^` with a list. Set `MaxTerms` to change the limit.
- **Raise `MaxInputLength` if your app sends long filters that you trust.** A filter with more than 5,000 characters throws a `QueryKitInputLengthExceededException`. A list of about 127 GUIDs in quotes has this length.
- **Check dates that have no offset.** QueryKit reads them as UTC. If your `DateTime` columns have the type `timestamp without time zone`, set `DateTimeKindForValuesWithoutOffset` to `DateTimeKind.Unspecified`.
- **Fix the types that the build reports.** A filter needs types that are `internal` or `public`, and members that are `public`.
- **Register your types if your app is written in F# or Visual Basic.** This needs a small C# project.

## New

- `DateTimeKindForValuesWithoutOffset` sets the kind of a date that has no offset.
- A filter of a small list in memory is much faster, because QueryKit does not compile it. The first row of a typical filter comes after 0.8 us, and after 261 us with 1.18.0. For 100,000 rows, most filters take about the same time as before. The [design](design.md) has all the numbers and how we measured them.
- QueryKit works in an app that you publish with Native AOT. The app can parse filters and sorts, and it can filter and sort an `IEnumerable<T>`. EF Core cannot run a QueryKit filter under Native AOT, because EF Core does not support dynamic queries there.
- The `QueryKitType` attribute registers a type that only run-time code names: `[assembly: QueryKitType(typeof(Order))]`.
- `QueryKitMetadataException` tells you which type has no metadata, and which line to add.
- The package has an analyzer. It reports a type or a member that QueryKit cannot read, with the fix, as `QK001` to `QK014`.
- The package has no dependencies. `Ardalis.SmartEnum` and `Sprache` are gone.

## Changed

- Filter values are SQL parameters by default. Set `ParameterizeFilterValues` to `false` to get constants. For a `float` property in a `real` column of PostgreSQL, or in SQLite, `F == 0.1` now finds a row with the value `0.1f`, as in memory.
- `PreventFilter` and `PreventSort` also close the members below the property. When you prevent `Author`, a user can no longer filter by `Author.Name`. To open a member again, give it its own `Property` mapping.
- QueryKit removes a clause on a prevented property, or on an unknown property that you allow. It replaced the clause with `true` before, so an `||` beside it returned every row. Set `IgnoredClauseBehavior` to `ReplaceWithTrue` to get the old result.
- A date that has no offset is UTC. Before, a `DateTimeOffset` and a single `DateTime` were in the time zone of the server, and a `DateTime` in a list had no time zone. A single `DateTime` value with an offset is now the clock time in UTC, and not the clock time of the server.
- A filter with more than 5,000 characters throws a `QueryKitInputLengthExceededException`. There was no limit by default before. Set `MaxInputLength` to change the limit.
- A filter with more than 100 terms throws a `QueryKitTermCountExceededException`. Before, a filter with many clauses or a very long path could stop the process inside EF Core. Set `MaxTerms` to change the limit.
- `ArithmeticOperator.FromSymbol` is obsolete. QueryKit does not use it.
- A filter with more than 100 levels of parentheses throws a `QueryKitNestingDepthExceededException`. There was no limit by default before. Set `MaxNestingDepth` to change the limit.
- `null` for a collection that is not nullable throws a `QueryKitParsingException`. Use `Tags #== 0` to find an empty collection.
- `^$*` and `!^$*` with `null` throw a `QueryKitParsingException`.
- A quoted list item keeps the spaces at its ends.
- An operator, a type, and a value that do not fit together throw a `ParsingException` and not an `ArgumentException`.
- A value that a `HasConversion<string>` type refuses throws a `ParsingException` before QueryKit reads any row.
- A grammar error has the position where the text goes wrong, and it has no inner exception. QueryKit reports it before any other error in the text.
- A `Guid` in a collection compares as a `Guid` and not as text. Uppercase letters do not matter, and a text that is not a `Guid` throws a `ParsingException`. The SQL has no cast to text.
- Quotes beside arithmetic mean a text. `(Price + 1) > "Stock"` throws a `ParsingException`.
- In a sort, only `asc` or `desc` can stand after `-Price`. Another word throws a `QueryKitParsingException`.
- For rows in memory, a null on the path of a filter does not throw. `Author.Name == "salt"` skips a row with no author, and `Author.Name != "salt"` finds it, as in a database. A null collection has no items. **A relation that your app did not load no longer shows as an error**, so make sure that you load it. A list with `AsQueryable()` still throws.
- In a database, a null item of a collection does not match a null property when the filter ignores case. `Parts.Name ==* Title` no longer finds a row with no title because one of its parts has no name.
- An unquoted name beside a `Guid` is a property, also with a text operator. `Id @= ParentId` looks for the text of the property `ParentId`. Write `"ParentId"` to look for that text.
- An unquoted `null` in a list means null. `Title ^^ [null, "salt"]` finds the rows with no title. Write `"null"` to find the text.
- An operator alias ignores case in the same way in each culture.
- `Length` of a `string[]` or an `ImmutableArray<string>` throws an exception on the right side of a comparison and in arithmetic. Use a count operator, such as `Tags #> 1`, or a derived property.
- For rows in memory, a comparison of two delegates, and an in operator on a list of lists, throw an exception. Use a custom operation.
- `ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` are sealed, and they do not inherit from `SmartEnum`.

## Removed

- `FilterParser.LogicalOperatorParser`
- `QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths`
- The five public types of the `QueryKit.Expressions` namespace
- `When` and `Then` on the operator classes

## Fixed

- You can compare a derived property that returns a number or a date.
- You can use the in operators, such as `^^`, with a derived property that returns a `bool`.
- The count operators, such as `#>`, work on a collection that is a struct, such as an `ImmutableArray<string>`.
- A derived property can contain an inner lambda that has its own parameter.
- A path through two collections to a collection of values works, such as `Kids.Kids.Tags`.
- A path through three collections works in EF Core.
- A word that starts with `n`, such as the property name `nickname`, works on the right side.
- Spaces after `[`, before `]`, and before a property list do not matter.
- Two pairs of parentheses around arithmetic work, such as `((Price + Stock)) > 5`.
- A `Guid?` accepts `null` with each comparison.
- Two `Guid` properties compare, such as `Id == ParentId`.
- An item of a collection compares with a property that differs only in null, such as an `int` with an `int?`.
- A null text in a collection does not stop a filter of rows in memory. It does not contain any text.
- A negative number compares correctly with a `uint` or another unsigned number for rows in memory, and unsigned arithmetic can give a negative number. In a database, `(Stock + -1) > 0` and `(Stock + (1 - 5)) > 0` work for a `uint`.
- For rows in memory, two properties of a derived class compare with the operator that the base class declares, as in C#. `BillTo == ShipTo` finds two addresses that are equal, and not only the same object.
- In a database, a null array has no items when a filter compares it with another array. `Tags !^^ Author.Tags` finds a row with a null `Tags`.
- A filter or a sort that reads the items of a type that is a collection of itself, such as a `JObject`, throws a `QueryKitParsingException`. In 1.18.0 it did not end.
- The texts that you set in `SoundsLikeOperator` and `DoesNotSoundLikeOperator` work.
- A filter or a sort that is too deep or too long for the stack in QueryKit's own code throws a `ParsingException`. If a thread with a smaller stack reads rows in memory, it throws an `InsufficientExecutionStackException`. Both stopped the process before.
