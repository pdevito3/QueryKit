# Collections and nested objects

A developer filters on a property of a related object with a dotted path, and on child collections. By default a collection filter matches when any child matches. A `%` prefix makes it match only when all children match. A `#` prefix compares the count of the collection.

## Sub-features

- `nested-navigation` filters on a navigation property (`Author.Name`).
- `nested-null` treats a null on the path as a null value (`Reviewer.Name`).
- `collection-any` matches when any child matches (`Ingredients.Name == "salt"`).
- `collection-all` matches when all children match (`Ingredients.Stock %>= 1`).
- `collection-count` compares the number of children (`Ingredients #== 0`).
- `collection-primitive-has` matches a value in a primitive list (`Tags ^$`, `Tags ^$*`, `Tags !^$`).
- `collection-primitive-compare` compares each value in a primitive list with a comparison operator (`Tags == "dinner"`, `Tags != "dinner"`, `Tags _= "br"`). The filter matches when any value matches.
- `collection-primitive-null` refuses to compare a list with null when its type is not nullable (`Tags == null`, `Tags != null`).
- `collection-array` gives the same results on an array property (`Labels`) as on a list property (`Tags`).
- `collection-in` matches when any value of a list is in the given list (`Tags ^^ ["dinner", "sweet"]`). `%^^` needs all values in the list. `!^^` matches when no value is in the list.
- `collection-guid` compares a `Guid` of a child as a `Guid`. A text operator reads its text.
- `collection-null-item` treats a null text in a list as a text that contains nothing (`Notes @=`, `Notes !@=`).

## How to get to it (user POV)

- Call `ApplyQueryKitFilter` with a dotted property path or a collection operator.
- The same syntax works on `IQueryable<T>` and on `IEnumerable<T>`.

## Driving it with qk

Preconditions:

- A run is up and `qk doctor` prints only `ok` lines.
- The seed data matches `features/README.md`.

- **Navigation property.** Run `qk run collections-navigation --filter 'Author.Name == "Julia Child"'`. Both targets give `Pancakes` and `Salt Bread`. The `sql` has `INNER JOIN "Authors"` and a `WHERE` on `a."Name"`.
- **Null on the path.** Run `qk run collections-null-path --filter 'Reviewer.Name == "Gordon Ramsay"'`. Both targets give `["Pancakes"]`, and the `sql` has `LEFT JOIN "Authors"`. Then run `qk run collections-null-path-not --filter 'Reviewer.Name != "Gordon Ramsay"'`. Both targets give `["Beef Stew", "Salt Bread", "Plain Water"]`. `Reviewer.Name == null` gives `["Beef Stew", "Plain Water"]`.
- **Any child.** Run `qk run collections-any --filter 'Ingredients.Name == "salt"'`. Both targets give `Beef Stew` and `Salt Bread`. The `expression` contains `.Any(`.
- **All children.** Run `qk run collections-all --filter 'Ingredients.Stock %>= 1'`. Both targets give `Beef Stew`, `Salt Bread`, and `Plain Water`. The `expression` contains `.All(`.
- **Count.** Run `qk run collections-count --filter 'Ingredients #== 0'`. Both targets give `["Plain Water"]`.
- **Primitive list, case-insensitive.** Run `qk run collections-has --filter 'Tags ^$* "winner"'`. Both targets give `["Salt Bread"]`. The stored tag is `Winner`.
- **Primitive list, compare.** Run `qk run collections-compare --filter 'Tags == "dinner"'`. Both targets give `["Beef Stew"]`. The `expression` contains `.Any(`. Then run `qk run collections-compare-not --filter 'Tags != "dinner"'`. Both targets give `Pancakes` and `Salt Bread`.
- **Primitive list, null.** Run `qk run collections-null --filter 'Tags != null'`. Exit `2`. Both targets have `error.type` `QueryKit.Exceptions.QueryKitParsingException` with `error.data.Reason` `RefusesNull`. The message names `#== 0` for an empty collection.
- **Array property.** Run each filter above again with `Labels` in place of `Tags`. Each filter gives the same `titles` as the `Tags` filter. The `sql` reads the `text[]` column `r."Labels"`.
- **In operator on a collection.** Run `qk run collections-in --filter 'Tags ^^ ["dinner", "sweet"]'`. Both targets give `Pancakes` and `Beef Stew`. The `sql` has `IN ('dinner', 'sweet')` inside `unnest(r."Tags")`. Then run `qk run collections-in-nested --filter 'Ingredients.Name ^^ ["salt"]'`. Both targets give `Beef Stew` and `Salt Bread`.
- **Guid of a child.** Run `qk run collections-guid --filter 'Ingredients.Id == "{00000000-0000-0000-0000-000000000201}"'`. Both targets give `["Beef Stew"]`. The `sql` compares `i."Id"` with no cast. Then run `qk run collections-guid-text --filter 'Ingredients.Id _-= "201"'`. Both targets give `["Beef Stew"]`, and the `sql` has `i."Id"::text`.
- **Child against a nullable property.** Run `qk run collections-guid-nullable --filter 'Ingredients.Id != NextId'`. Both targets give `["Pancakes", "Beef Stew", "Salt Bread"]`.
- **Null text in a list.** Run `qk run collections-null-text --filter 'Notes @= "crisp"'`. Both targets give `["Pancakes"]`. Then run `qk run collections-null-text-all-not --filter 'Notes %!@= "crisp"'`. Both targets give `["Pancakes", "Beef Stew"]`.

## Gotchas

- `All` is true for an empty collection. So `Plain Water`, which has no ingredients, matches `Ingredients.Stock %>= 1`.
- `Tags ^$ "winner"` without `*` does not match `Winner`. Use `^$*` for a case-insensitive match.
- `Tags != "dinner"` matches a recipe that has any tag other than `dinner`. It does not match a recipe with no tags. Use `!^$` to get the recipes that do not have the tag.
- `Tags !^^ ["dinner"]` is the negation of `Tags ^^ ["dinner"]`, so it matches a recipe with no tags. This is different from `Tags != "dinner"`.
- The driver adds `Include` for `Author`, `Reviewer`, and `Ingredients` after QueryKit runs. The first statement in `sql` is the filter query. EF Core loads the ingredients in a second statement.
