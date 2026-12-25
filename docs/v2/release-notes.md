# QueryKit 2.0

QueryKit 2.0 reads the same filter and sort strings as 1.18.0. It finds your types with a source generator, uses no reflection, and has no dependencies.

This version has breaking changes. Read the [migration guide](migration.md) before you upgrade.

## Do these things when you upgrade

- **Move to .NET 10 or .NET 11.** The package has no other targets. It needs C# 11 or later.
- **Quote text values in filters.** `Title == salt` throws a `ParsingException`. Write `Title == "salt"`.
- **Set `MaxInputLength` if your app accepts filters from users.** A filter with many clauses can overflow the stack inside EF Core and stop the process.
- **Fix the types that the build reports.** A filter needs types that are `internal` or `public`, and members that are `public`.
- **Register your types if your app is written in F# or Visual Basic.** This needs a small C# project.

## New

- QueryKit works in an app that you publish with Native AOT. The app can parse filters and sorts, and it can filter and sort an `IEnumerable<T>`. EF Core cannot run a QueryKit filter under Native AOT, because EF Core does not support dynamic queries there.
- The `QueryKitType` attribute registers a type that only run-time code names: `[assembly: QueryKitType(typeof(Order))]`.
- `QueryKitMetadataException` tells you which type has no metadata, and which line to add.
- The package has an analyzer. It reports a type or a member that QueryKit cannot read, with the fix, as `QK001` to `QK010`.
- The package has no dependencies. `Ardalis.SmartEnum` and `Sprache` are gone.

## Changed

- A filter with more than 100 levels of parentheses throws a `QueryKitNestingDepthExceededException`. There was no limit by default before. Set `MaxNestingDepth` to change the limit.
- `null` for a collection that is not nullable throws a `QueryKitParsingException`. Use `Tags #== 0` to find an empty collection.
- `^$*` and `!^$*` with `null` throw a `QueryKitParsingException`.
- A quoted list item keeps the spaces at its ends.
- An operator, a type, and a value that do not fit together throw a `ParsingException` and not an `ArgumentException`.
- A value that a `HasConversion<string>` type refuses throws a `ParsingException` before QueryKit reads any row.
- A grammar error has the position where the text goes wrong, and it has no inner exception. QueryKit reports it before any other error in the text.
- `ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` are sealed, and they do not inherit from `SmartEnum`.

## Removed

- `FilterParser.LogicalOperatorParser`
- `QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths`
- The five public types of the `QueryKit.Expressions` namespace
- `When` and `Then` on the operator classes

## Fixed

- You can compare a derived property that returns a number or a date.
- A derived property can contain an inner lambda that has its own parameter.
- A path through two collections to a collection of values works, such as `Kids.Kids.Tags`.
- A filter or a sort that reads the items of a type that is a collection of itself, such as a `JObject`, throws a `QueryKitParsingException`. In 1.18.0 it did not end.
- The texts that you set in `SoundsLikeOperator` and `DoesNotSoundLikeOperator` work.
- A filter or a sort that is too deep or too long for the stack in QueryKit's own code throws a `ParsingException`. If a thread with a smaller stack reads rows in memory, it throws an `InsufficientExecutionStackException`. Both stopped the process before.
