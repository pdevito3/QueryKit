#!/usr/bin/env bash
# Copies the tests, their entities, and the README of one fixed commit into the Differential project, so that the corpus
# stays the v1 corpus when v2 changes the tests. The tests then run on in-memory rows, and each QueryKit call is recorded.
set -euo pipefail
commit=80fb0df
root=$(cd "$(dirname "$0")/.." && pwd)
corpus=$root/tools/Differential/obj/corpus

rm -rf "$corpus" && mkdir -p "$corpus"
git -C "$root" archive "$commit" README.md QueryKit.UnitTests QueryKit.IntegrationTests/Tests SharedTestingHelper/Fakes \
    QueryKit.WebApiTestProject/Entities QueryKit.WebApiTestProject/ValueObject.cs | tar -x -C "$corpus"

git -C "$root" show "$commit":QueryKit.WebApiTestProject/Database/PersonConfiguration.cs > "$corpus/../PersonConfiguration.cs"

# Not harvested: these files measure allocations or the EF Core query cache. ExpressionDisplay is replaced by a shim.
rm "$corpus"/QueryKit.UnitTests/{FilterParserAllocationTests,ExpressionDisplay}.cs "$corpus"/QueryKit.IntegrationTests/Tests/InListQueryCacheTests.cs

# The tests of that commit use Bogus and AutoBogus, and the corpus uses LeanFake. Shims.cs has the recipes for these files.
rm "$corpus"/SharedTestingHelper/Fakes/{Author/FakeAuthorFor{Creation,Update},Ingredients/FakeIngredientForCreation,Recipes/FakeRecipeForCreation,IngredientPreparations/FakeIngredientPreparation}.cs
perl -0pi -e 's/new AutoFaker<TestingPerson>\(\).*?\.Generate\(\)/new FakeTestingPerson().Generate()/s' \
    "$corpus"/SharedTestingHelper/Fakes/FakeTestingPersonBuilder.cs

# - The shims in namespace QueryKit.Harvest hide the QueryKit entry points, TestBase, and the database.
# - Each test starts from one seed, so both sides see the same rows and the same filter text.
# - Two tests take a random operator from ComparisonOperator.List, which v1 sorts by name and v2 by value (break 3).
# - V1Configuration takes back three new defaults.
# - A source generator cannot see a private type, so each private test type becomes internal.
find "$corpus" -name '*.cs' -print0 | xargs -0 perl -pi -e '
    s/^namespace QueryKit\.(UnitTests|IntegrationTests)/namespace QueryKit.Harvest.$1/;
    s/^public class (\w+Tests)\b/[QueryKit.Harvest.SameSeed] public class $1/;
    s/\bprivate ((?:sealed |readonly |abstract )*(?:class|record|struct|enum) )/internal $1/;
    s/(?<![\w."])QueryKitConfiguration\b(?!")/QueryKit.Harvest.V1Configuration/g;
    s/\bGuid\.NewGuid\(\)/QueryKit.Harvest.Fixed.NewGuid()/g;
    s/\bDateTime\.UtcNow\b/QueryKit.Harvest.Fixed.UtcNow/g;
    s/^using (?:Auto)?Bogus;//;
    s/\bnew (?:Bogus\.)?Faker\(\)/QueryKit.Harvest.Fixed.Gen/g;
    s/\bnew (Fake\w+)\(\)\.Generate\(\)/$1.New.Create(QueryKit.Harvest.Fixed.Gen)/g;
    s/\bComparisonOperator\.List\b/$&.OrderBy(x => x.Value)/g;'

# v2 does not have ReplaceAliasesWithPropertyPaths (break 13). Its two tests parse no filter.
perl -0pi -e 's/    \[Fact\]\r?\n    public void alias_replacement_does_not_\w+\(\)\r?\n    \{.*?\n    \}\r?\n//gs' \
    "$corpus"/QueryKit.UnitTests/PropertyResolverTests.cs
