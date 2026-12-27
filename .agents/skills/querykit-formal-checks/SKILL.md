---
name: querykit-formal-checks
description: Exhaustive checks of three parts of QueryKit. One runs the filter and sort reader in QueryKit/Syntax on every token sequence up to a bound. One checks a TLA+ model of the type registration in every order of threads. One runs the linked steps of a filter in memory on every and/or tree up to a bound. Use it when you change a file in QueryKit/Syntax, the grammar in docs/v2/design.md section 4, QueryKit/Generated/QueryKitMetadata.cs, QueryKit/Generated/TypeShape.cs, QueryKit/Generated/Step.cs, QueryKit/Memory/StepRange.cs, QueryKit/Memory/StepBuilder.cs, or QueryKit.Generator/RegistrationEmitter.cs, when tools/formal.sh or the Formal Checks workflow is red, or when you add a formal check for another part of QueryKit.
---

# QueryKit formal checks

| Target | What it checks | How |
|---|---|---|
| `parser` | The filter and sort reader | Runs the real code on every text of a stated finite set |
| `registration` | The type metadata that many assemblies register while threads read it | Runs TLC on a TLA+ model, in every order of the threads |
| `steps` | The links between the clauses of a filter for rows in memory | Runs the real code on every and/or tree of a stated finite set, with every result of its clauses |

No mature verifier runs on C#. No check uses random input or a time limit.

| Command | What it does |
|---|---|
| `tools/formal.sh` | The guard, then the full check of each target |
| `tools/formal.sh guard` | Tells in less than a second whether covered code changed after the last confirmation. It needs only git and a shell |
| `tools/formal.sh check <target>` | The full check of one target |
| `tools/formal.sh mutate <target>` | Breaks the code or the model in a temporary copy, one patch at a time. Each patch must turn the check red |
| `tools/formal.sh confirm <target>` | Runs the full check, then moves the record |
| `tools/formal/parser/check.sh real clauses` | One scope in one build, for a fast loop. The builds are `counted` and `real` |
| `tools/formal/registration/check.sh triples` | One scope of the model: `pairs`, `triples`, or `ends` |
| `tools/formal/steps/check.sh blocks` | One scope of the trees: `small`, `blocks`, `parts`, `combs`, or `long` |

Each command exits with 1 on a failure, and uses 4 threads.

- `parser` and `steps` need the exact SDK in `tools/formal/global.json` and a .NET 10 runtime.
- `registration` runs Java from a pinned Docker image. Without Docker, it uses the Java of the machine, version 11 or later. It downloads one version of `tla2tools.jar` to `~/.cache/querykit-formal`, and compares its checksum before each use.

## Target: parser

An app passes filter text from its own users to QueryKit. A wrong parse returns wrong rows. An unexpected exception or a parse that does not end harms the app.

It covers `QueryKit/Syntax/*.cs`. The code of the check is in `tools/formal/parser/`.

| Property | What holds for each text | Harm when it breaks |
|---|---|---|
| a | Reading ends, and throws only `QueryKitException` types | The app hangs, or gets an exception that it does not catch |
| b | The nodes are one tree, each text span and error position is inside the text, and each pooled array is returned one time | The binder reads wrong nodes or crashes, or two parses share one array |
| c | The tree equals the tree of `Reference.cs`, and both reject the same texts | The filter means something else, so the app shows wrong rows |
| d | The reader looks at no more characters than a fixed number for each character of the text, plus 120 | A long filter from a user blocks a CPU |

`Reference.cs` is the grammar of `docs/v2/design.md` sections 4.2 and 4.3, as a slow parser with one method for each rule. `SortReference.cs` is the same for a sort. Neither uses code from `QueryKit/Syntax`.

The check has two builds:

- `counted` compiles the same source files against a span that counts reads and a pool that tracks arrays (`Counted/`). It checks a, b, and d. It stops a parse that does not end, so it runs first. When it is red, the real build does not run.
- `real` calls `QueryKit.dll`. It checks a, b without the pool, and c.

### Bounds

`Scopes.cs` lists each scope: its tokens, the reason for them, its configuration, and its length. A `Sequences` scope holds every sequence of its tokens up to that length, in each frame. A `Repeats` scope holds long texts `u...u m v...v`, to show a cost that is not linear.

`Expected` is the exact number of texts, and the number of texts that read. The real build is red when either one differs, and the counted build when the first one differs. So a scope cannot shrink without a visible edit.

### What the parser check does not cover

- A text outside the scopes. A bug that needs more tokens, or tokens from two scopes, can pass.
- A comparison operator and a logical operator that are both arithmetic signs. The design accepts a quadratic cost there (section 4.2).
- Characters outside ASCII, line feeds, and cultures. `FilterReaderFuzzTests` reads random texts with them.
- The exact position of an error, `MaxInputLength`, and the stack limit for deep text. `FilterReaderErrorTests`, `FilterReaderTests`, and `FilterReaderLimitTests` cover them.
- The number of terms in the error of `MaxTerms`. The check compares only whether the reader refuses the text. `TermLimitTests` covers it.
- The work of a loop that reads no text. Property d does not count it. If such a loop does not end, the check does not end either.
- A caller that does not dispose its `SyntaxBuffer`. The check disposes the buffer itself.
- The binder and everything after it: property names, types, values, and rows.

## Target: registration

Generated code registers type metadata when an assembly starts, on any thread, and with no lock. If one order of the threads loses a type or a member, an app fails at random with "no metadata" or "unknown property". Tests rarely reach that order.

It covers `QueryKitMetadata.cs` and `TypeShape.cs` in `QueryKit/Generated`, and `QueryKit.Generator/RegistrationEmitter.cs`. The model is `tools/formal/registration/Registration.tla`. Its first comment tells which C# method each part stands for. Each label in it is one step of the code, such as one `Volatile.Read` or one `CompareExchange`.

| Property | What holds in each order | Harm when it breaks |
|---|---|---|
| `RegisteredIsFound` | After a registration returns, each later lookup finds the type and its members. This is true for `Of<T>`, for `Of(Type)`, for `SoundsLike`, and for `Find` on an older shape | A filter that worked fails |
| `ReachableIsFound` | A lookup finds what an added source registers, directly or through more sources. It waits when another thread still runs that source | The first filters of an app fail at random |
| `NothingIsLost` | No registration and no source disappears when two threads add at the same time | A type or a member is missing until the app restarts |
| `EveryOperationEnds` | No thread waits or tries again for ever | The app hangs at startup |

`ReachableIsFound` has one exception. A lookup inside a module initializer or a static constructor cannot wait for a registration that waits for that same initializer. The runtime then lets the lookup go on, and it can fail. A lookup on a thread that runs no initializer waits and succeeds.

**TLC does not run the C# code.** It checks the model, so the result is only as true as the model. For this reason each mutation changes the model, and its `Breaks:` line names the C# change that it stands for. `QueryKit.Generator.Tests/InitializerTests.cs` forces three of these orders in real apps, with the real generator. `AssemblyTests.many_threads_register_and_read_the_same_types` runs the races of `Register` at random. A deterministic test of those needs a pause inside `Register`, and the product code has none.

### Bounds of the model

Each `.cfg` file is one scope. `Expect` is its exact number of states, and the check is red when TLC finds a different number. TLC visits every state. The depth can differ between runs, because 4 workers search at the same time.

- **Assemblies.** `Shared` references `Domain`, and `Domain` references `Deep`. This gives a source that adds a source, one type with shapes from two assemblies, and a registration that starts another assembly. A longer chain repeats the same loop.
- **Types.** `Order` has two shapes, and `Part` has one. Different types share only `_sources` and the initializers.
- **Threads.** `pairs` runs every pair of operations. `triples` runs both starts and one lookup. An exchange fails because of one other thread, and two threads close a cycle of initializers. A cycle that needs three threads and three assemblies that filter is not in a scope.
- **Operations.** Each thread does one operation, with one `Find` after it. A lookup changes nothing for a later one, except that it runs sources, and the scopes start them in every order.

### What the registration check does not cover

- Runtimes other than CoreCLR. `InitializerTests` proves on .NET 10 and 11 that a compiled call does not wait for a module initializer, and that the runtime breaks a cycle of two threads.
- The effect of weak memory. The model runs one step at a time. The code uses `Volatile` and `Interlocked` for each shared field, except the read after an exchange in `Entry<T>.Shape`.
- A source or an initializer that throws, and types that the loaded assemblies do not have. `AssemblyTests` has these.
- What `Merge` puts in a shape, and the built-in types.
- The constructor, the reader, and the operators of a shape. A lookup that finds a shape without one of them does not run the sources, as `Find` does for a member.
- The time that a lookup waits. If an initializer waits for a thread, and that thread filters, the app hangs. This is true for each .NET initializer.
- A module initializer that filters in the same assembly as the generated code. It runs first, so the lookup fails each time and not at random. The app can call `<Assembly>Shapes.Load()` first.

## Target: steps

A filter for rows in memory has no expression tree and no `Compile()`. Each clause is a step with a link for true and a link for false. The links are the `&&` and the `||`. A wrong link returns wrong rows, or runs a clause that a null check before it protects.

It covers `StepRange.cs` and `StepBuilder.cs` in `QueryKit/Memory`, and `QueryKit/Generated/Step.cs`. The check calls the real `StepBuilder.Join`. Its own clause only writes down that the filter reads it.

| Property | What holds for each tree and each result of its clauses | Harm when it breaks |
|---|---|---|
| a | The steps give the result of `&&` and `||` in C# | The app shows wrong rows |
| b | The steps read the same clauses as C#, in the same order | `Home != null && Home.City == "x"` throws, because the second clause runs for a null |
| c | No more clauses than a fixed number are on the stack at the same time | A long filter overflows the stack, which stops the process |

`Checker.InCSharp` is the reference. It runs `&&` and `||` of C# on the tree. The check does not run each combination of results. It runs each way through the tree: the clauses that C# reads, with their results. One way stands for every combination of the clauses that C# does not read. The check adds these up, and it is red when the sum is not 2 to the power of the number of clauses.

### Bounds of the trees

`StepRange` links up to 32 clauses. A larger part gets a `LoopStep`, which runs its parts one after the other. `Scopes.cs` lists each scope:

- `small` is every tree with up to 9 clauses. It has no loop.
- `blocks` is one, two, or three chains, with lengths near the bound of 32 and its multiples. So each side of a join is a clause, a chain, or a loop.
- `parts` is a chain near the bound, with the same small tree of 2, 3, or 4 clauses as each part.
- `combs` is a tree of 31 to 34 clauses with one clause on one side of each join. The operator changes after a fixed number of joins.
- `long` is a chain of 1,000 clauses.

Each scope states its exact number of trees and of ways, and the check is red when a number differs.

### What the steps check does not cover

- A tree outside the scopes. A bug that needs four chains with loops can pass.
- What a clause does with a row. `QueryKit.AotTests` compares about 89,000 filters and sorts with the result of the expression tree.
- The order in which `FilterBinder` joins the clauses. `QueryKit.UnitTests` covers it.
- The depth of nested parentheses. `FilterBinder` refuses a filter that is nested too deep.
- A long path or a long sum, and the checks of the stack in them. `StackLimitTests` covers them.
- The links of an item of a collection. A clause on items is one step here.

## When covered code changes

The guard is red after each edit of a covered file, also after a harmless one. Do these steps:

1. Read the diff of the covered files since the commit in `coverage/<target>.txt`. If a squash merge removed that commit, use `git diff <recorded hash> <file>`, because each recorded hash is a git blob.
2. Decide whether the check still describes the code.
   - `parser`: A new grammar rule needs a rule in `Reference.cs`, written from the design and not from the reader. A new kind of token or operator needs a token in a scope of `Scopes.cs`.
   - `registration`: Compare each changed method with the labels that have its name in `Registration.tla`. A new read or write of a shared field needs its own label. An edit of the operators, the members, or the LINQ calls of a shape needs nothing. The check stays green when the model is out of date, so only this comparison finds it.
   - `steps`: When the bound of 32 changes, change `Cut` in `Scopes.cs` to the same number. A new way to join two parts needs a scope that has trees on both sides of its condition.
3. Run `tools/formal.sh check <target>`. If it is red, read the next section.
4. Run `tools/formal.sh mutate <target>`. If a patch does not apply, make the same break again and write the patch again. If the change adds a decision that no patch breaks, add a patch.
5. Commit the code. Then run `tools/formal.sh confirm <target>`, and commit the record.

`confirm` records a commit and the hash of each covered file. It cannot know that you did step 2. Do not edit the record by hand to make the guard green.

For `parser`, if only a member of `ReadOnlySpan` is missing in the `counted` build, add it to `Counted/CountedSpan.cs` with the number of characters that it looks at.

## When the parser check is red

The report gives the property, the scope, and the shortest text of the first length that fails:

```text
FAIL c: the reader Reads, and the reference Rejects
     scope: parentheses
     text:  ((a+a))==1
```

Decide who is right before you change anything:

1. Read the text with the rules in `docs/v2/design.md` section 4. Write down the tree that they give.
2. Ask the published v1 package if it reads the text, with the program below. A break that section 9 of the design lists is not a bug. Before v1 left the source tree, `Reference.cs` agreed with it on 5,543,403 texts.
3. Decide:
   - **The reader is wrong.** It is a real bug. Report the text and the harm. Do not weaken the reference, the scope, or the limit to make the check green.
   - **The reference is wrong.** Correct the rule in `Reference.cs`.
   - **The grammar changed on purpose.** Name the section of the design that says so. Then change the reference and the numbers in `Expected`.

To ask v1, save this file outside the repository as `ask.cs`, and run `dotnet run ask.cs -- '((a+a))==1'`:

```csharp
#:package QueryKit@1.18.0
using QueryKit;
using QueryKit.Configuration;
using QueryKit.Exceptions;

var config = new QueryKitConfiguration(settings => settings.AllowUnknownProperties = true);
foreach (var text in args)
{
    try
    {
        FilterParser.ParseFilter<object>(text, config);
        Console.WriteLine($"reads    {text}");
    }
    catch (ParsingException e) when (e.Line is not null)
    {
        Console.WriteLine($"rejects  {text}");
    }
}
```

A red a, b, or d does not depend on the reference, so it is almost always a real bug. For d, look first for a loop that reads the same text again. Raise a limit only when you can say why the cost is still linear.

`expects ... texts` with no property letter means that a scope or the grammar changed. Find out which one before you change the number.

## When the registration check is red

The report gives the property, and then each step with the place of each thread after it. A label starts with the name of its C# method:

```text
FAIL ReachableIsFound
  2 Operation                        then the threads are at Initialize_Enter, Operation
```

Read the result with the pdstack `/statechart` skill. Give it `Registration.tla` and the `.cfg` of the scope from `tools/formal/registration/bin/`, because that copy has the translation that TLC needs. The skill tells the shortest path in plain words.

Then find out who is right:

1. Write the path as steps of the C# code. Each step must be possible in the code and in the runtime.
2. Force the same order in a real app. `InitializerTests` shows how: an initializer opens a gate, and a thread reads behind it.
3. Decide:
   - **The app fails too.** It is a real bug. Report the steps and the harm. Do not weaken the property.
   - **The app does not fail.** The model permits a step that the code or the runtime does not. Correct that label.

`FAIL: scope ... expects ... states` with no property means that the model or a scope changed. Find out which one before you change `Expect`.

## When the steps check is red

The report gives the smallest tree, and the clauses with their results (1 is true) in the order of reading:

```text
FAIL b: C# reads c0=0, and the steps read c0=0 c1=0
     scope: small, 429,003 trees are red
     tree:  (c0 && c1)
```

The reference is `&&` and `||` of C#, so a red a or b is a real bug. Do not weaken the scope. For c, look for a join that makes a chain of links longer than the bound. `expects ... trees` with no property letter means that a scope changed.

## Add a target

1. Make the folder `tools/formal/<target>/` with a `check.sh` that pins its tools, prints its scope and the number of cases, and exits with 1 on a failure.
2. Add at least one `mutations/<name>.patch` for each property. Its first lines are `Breaks:`, `Run:` (the arguments of `check.sh`), and `Expect:` (a text that the red output must contain). The patch paths start at the root of the repository.
3. Make `coverage/<target>.txt` with a first line that starts with `#`, and one `covers <git path pattern>` line for each pattern. Then run `tools/formal.sh confirm <target>`.
4. Add a section for the target to this skill.

`tools/formal.sh` finds the target by its folder. CI then runs it too.
