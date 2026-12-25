# Filtering

A developer passes a filter string to `ApplyQueryKitFilter`. QueryKit parses the string into a LINQ predicate. The same string gives the same rows from an in-memory list and from a Postgres table through EF Core.

## Sub-features

- `filter-compare` compares a property with a literal (`==`, `!=`, `>`, `<`, `>=`, `<=`).
- `filter-string` matches text (`@=`, `_=`, `_-=`, and the negated forms).
- `filter-case-insensitive` adds `*` to a string operator (`@=*`, `==*`).
- `filter-logic` combines conditions with `&&`, `||`, and parentheses.
- `filter-in` matches a list of values (`^^`, `!^^`).
- `filter-typed` filters `bool`, enum (by integer value), `DateTime`, and nullable values.
- `filter-group` applies one comparison to a list of properties (`(A, B) @=* "x"`).
- `filter-property-compare` compares two properties (`Rating > Price`).
- `filter-arithmetic` compares an arithmetic expression (`(Price * 2) > 10`).

## How to get to it (user POV)

- Call `queryable.ApplyQueryKitFilter(filter, config?)` on an EF Core `IQueryable<T>`.
- Call `enumerable.ApplyQueryKitFilter(filter, config?)` on an `IEnumerable<T>`.
- Call `FilterParser.ParseFilter<T>(filter, config?)` to get the `Expression<Func<T, bool>>`. The driver prints this expression as `expression`.

## Driving it with qk

Preconditions:

- A run is up and `qk doctor` prints only `ok` lines.
- The seed data matches `features/README.md`.

- **Compare and case-insensitive contains.** Filter on two conditions. Run `qk run filtering-contains --filter 'Title @=* "salt" && Rating > 3'`. Exit `0`. Both targets give `["Salt Bread"]`. The `sql` contains `WHERE lower(r."Title") LIKE '%salt%' AND r."Rating" > 3`.
- **Bounds.** Run `qk run filtering-bounds --filter 'Rating >= 3 && Rating <= 4'`. Both targets give `["Beef Stew", "Salt Bread"]`. Each row is on a bound, so a wrong operator loses a row.
- **Starts with.** Run `qk run filtering-starts-with --filter 'Title _= "P"'`. Both targets give `["Pancakes", "Plain Water"]`.
- **Logic and parentheses.** Run `qk run filtering-logic --filter '(IsVegetarian == true && Rating < 2) || Title == "Beef Stew"'`. Both targets give `["Beef Stew", "Plain Water"]`.
- **In operator.** Run `qk run filtering-in --filter 'Rating ^^ [3, 5]'`. Both targets give `["Pancakes", "Beef Stew"]`.
- **Null in a list.** Run `qk run filtering-in-null --filter 'Directions ^^ [null, "Whisk and fry"]'`. Both targets give `["Pancakes", "Plain Water"]`. Then run `qk run filtering-not-in-null --filter 'Serving !^^ [null, "Hot"]'`. Both targets give `["Pancakes", "Salt Bread"]`. `Directions ^^ ["null"]` gives `[]`, because quotes mean a text.
- **In operator with one value.** Run `qk run filtering-in-one-value --filter 'Title ^^ "Pancakes"'`. Both targets give `error.type` `QueryKit.Exceptions.QueryKitParsingException` with `isQueryKitException` true. The message says that the operator needs a list value.
- **Quoted list form.** Run `qk run filtering-quoted-list --filter 'Title @=* "[a]"'`. Both targets give `[]` with no error, because a quoted `[...]` is a string. Then drive `Title ^^ "[Pancakes, Beef Stew]"`. Both targets give `["Pancakes", "Beef Stew"]`, because the in operators read a quoted `[...]` as a list.
- **Enum by integer.** Run `qk run filtering-enum --filter 'Visibility == 2'`. Both targets give `["Salt Bread", "Plain Water"]`. The `expression` shows `x.Visibility == Private`.
- **Date and null.** Run `qk run filtering-date-null --filter 'CreatedAt >= "2024-03-01T00:00:00Z" && DateOfOrigin != null'`. Both targets give `["Salt Bread"]`.
- **Null for a Guid.** Run `qk run filtering-nullable-guid --filter 'NextId ==* null'`. Both targets give `["Pancakes", "Beef Stew"]`.
- **Word that starts with n.** Run `qk run filtering-word-n --filter 'Rating < number'`. Both targets give `["Plain Water"]`.
- **Whitespace and parentheses.** Run `qk run filtering-spaces --filter '( (Title, Directions) @=* "bake" ) || Rating ^^ [ 3 ] || ((Price * 2)) < 1'`. Both targets give `["Beef Stew", "Salt Bread", "Plain Water"]`.
- **Property grouping.** Run `qk run filtering-group --filter '(Title, Directions) @=* "bake"'`. Both targets give `["Salt Bread"]`.
- **Property to property.** Run `qk run filtering-property-compare --filter 'Rating > Price'`. Both targets give `["Pancakes", "Salt Bread", "Plain Water"]`.
- **Guid to Guid.** Run `qk run filtering-guid-compare --filter 'Id == NextId'`. Both targets give `["Plain Water"]`.
- **Arithmetic.** Run `qk run filtering-arithmetic --filter '(Price * 2) > 10'`. Both targets give `["Beef Stew"]`.

## Gotchas

- Without `--sort`, both targets return rows in seed order. The Postgres order comes from the `ORDER BY r."Id"` that EF Core adds, not from QueryKit.
- An unquoted value such as `Title == salt` throws `ParsingException`. An unquoted word on the right side is a property (`Title == Sku`), an enum name (`Visibility == Public`), a number, a date, a Guid, `true`, `false`, or `null`.
- `Title @= null` throws `QueryKitParsingException` on both targets. The message tells the client to use `==` or `!=` for null. `Title ==* null` and `Title !=* null` throw the same way.
- `Rating > "abc"` throws `ParsingException` on both targets (see `error-handling.md`).
- The case-insensitive operators use `lower()` in SQL by default. The `upper` preset changes this (see `configuration.md`).
