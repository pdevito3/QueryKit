# Measuring instruments

These developer tools compare the QueryKit source in this tree (the `working` side) with the published package QueryKit 1.18.0 (the `v1` side). They are not in `QueryKit.sln` and they are not packed.

Both assemblies are named `QueryKit`. For that reason each side has its own build output and its own process. `Directory.Build.props` and `Directory.Build.targets` hold the `Side` property that picks the side.

## Results: `./diff.sh`

`diff.sh` runs one corpus of filters and sorts through both sides and compares:

- the expression text, and the tree with its types and constants
- the matching rows, or the row order, in memory
- the exception type, message, and public data

The corpus has two parts:

- `harvest.sh` copies the tests and the README of commit `80fb0df` and records each QueryKit call that they make.
- `MatrixTests.cs` adds the product of operators, properties, values, cultures, and configurations, and typing mistakes from a fixed seed.

The exit code is 1 in each of these cases:

- A difference is not in `Differential/allowed-differences.json`.
- An entry in that file covers a different number of differences than its `Count`. An unused entry covers 0.
- The number of cases differs from `Differential/expected-counts.json`.

An allowed difference looks like this. `Id` and `Field` are regular expressions. `V1` and `Working` are optional regular expressions for the two values. The case ids and the field names are in `results/differences.txt`.

```json
{ "Id": "^operator/.* filter: Ratio @=", "Field": "^error type$", "Count": 12, "Reason": "v2 throws a QueryKitException for an operator that the type does not support" }
```

About 60 harvested tests fail their own assertions, because they run on memory instead of PostgreSQL. `diff.sh` reads only the recorded calls, so this is not a failure.

## Grammar: `./grammar.sh [folder]`

`grammar.sh` runs each text of the same corpus through the v2 reader in `QueryKit/Syntax` and compares it with the recorded v1 results: what is a filter or a sort, and what is not. The folder holds `v1.jsonl` and `v1-harvest.jsonl` from `diff.sh`, and the default is `results`. v1 stops at its first error, so the script also asks the grammar of the published v1 package about each text that v1 refused. It then gives 20,000 generated texts to both sides, and `QK_SEEDS` changes that number. The output is the number of cases for each group and result. The exit code is 1 when a case disagrees or is missing.

## SQL: `./sql.sh [folder]`

`sql.sh` starts a PostgreSQL container and runs each case of the same corpus on it through EF Core, one time for each side. It compares the SQL, the parameters, and the rows. It also runs two filters that differ only in values for each operator, and compares how many queries EF Core compiles for the second one. The folder holds `v1-harvest.jsonl` from `diff.sh`, and the default is `results`. `SqlCheck/allowed-differences.json` and `SqlCheck/expected-counts.json` have the same rules as the files of `diff.sh`.

## Exhaustive checks: `./formal.sh`

`formal.sh` runs three checks. The skill `.agents/skills/querykit-formal-checks` describes them.

- `parser` runs the reader in `QueryKit/Syntax` on every token sequence up to a bound.
- `registration` checks a TLA+ model of `QueryKit/Generated/QueryKitMetadata.cs` in every order of the threads. It needs Docker or Java.

## Speed and memory: `./bench.sh`

- `./bench.sh cpu [rounds]` measures the CPU time and the allocated bytes of the calling thread. Use it on a loaded machine. The rounds alternate between the sides, and the default is 5 rounds.
- `./bench.sh full [options]` runs BenchmarkDotNet. It reads wall time, so use it on a quiet machine. Example: `./bench.sh full --short --filter '*StringToExpression*'`

## Native AOT: `./aot.sh [working|v1]`

`aot.sh` runs a smoke app on the JIT, to prove its expected results, and then as a Native AOT binary. The exit code is 1 on a wrong result or an exception.

## Baseline

`baseline/` holds the recorded v1 output of `./bench.sh cpu 5` and `./aot.sh v1`.

## A source generator on the working side

When the working tree needs a source generator, add its `ProjectReference` with `OutputItemType="Analyzer"` to `Directory.Build.targets`.
