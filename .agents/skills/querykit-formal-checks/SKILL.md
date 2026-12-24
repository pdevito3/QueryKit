---
name: querykit-formal-checks
description: Exhaustive checks of the QueryKit filter and sort reader in QueryKit/Syntax. They run the real code on every token sequence up to a bound. Use it when you change a file in QueryKit/Syntax or the grammar in docs/v2/design.md section 4, when tools/formal.sh or the Formal Checks workflow is red, or when you add a formal check for another part of QueryKit.
---

# QueryKit formal checks

An app passes filter text from its own users to QueryKit. A wrong parse returns wrong rows. An unexpected exception or a parse that does not end harms the app.

No mature verifier runs on this C# code. So the checks run the real code on every input of a stated finite set. They use no random input, no time limit, and no model of the code.

| Command | What it does |
|---|---|
| `tools/formal.sh` | The guard, then the full check of each target |
| `tools/formal.sh guard` | Tells in less than a second whether covered code changed after the last confirmation. It needs only git and a shell |
| `tools/formal.sh check parser` | The full check |
| `tools/formal.sh mutate parser` | Breaks the code in a temporary copy, one patch at a time. Each patch must turn the check red |
| `tools/formal.sh confirm parser` | Runs the full check, then moves the record |
| `tools/formal/parser/check.sh real clauses` | One scope in one build, for a fast loop. The builds are `counted` and `real` |
| `tools/formal/parser/check.sh v1` | Compares the reference grammar with the parser of v1. Each scope is one token shorter. v1 gives no answer for 249,392 of the 5,543,403 texts, most of them sorts with an unknown name. Unit U7 deletes v1, `tools/formal/parser/V1/`, this mode, and its CI step |

Each command exits with 1 on a failure. The checks need the exact SDK in `tools/formal/global.json` and a .NET 10 runtime. It uses 4 threads.

## Target: parser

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

### What the check does not cover

- A text outside the scopes. A bug that needs more tokens, or tokens from two scopes, can pass.
- A comparison operator and a logical operator that are both arithmetic signs. The design accepts a quadratic cost there (section 4.2).
- Characters outside ASCII, line feeds, and cultures. `FilterReaderFuzzTests` reads random texts with them.
- The exact position of an error, `MaxInputLength`, and the stack limit for deep text. `FilterReaderErrorTests`, `FilterReaderTests`, and `FilterReaderLimitTests` cover them.
- The work of a loop that reads no text. Property d does not count it. If such a loop does not end, the check does not end either.
- A caller that does not dispose its `SyntaxBuffer`. The check disposes the buffer itself.
- The binder and everything after it: property names, types, values, and rows.

## When covered code changes

The guard is red after each edit of a covered file, also after a harmless one. Do these steps:

1. Read the diff of the covered files since the commit in `coverage/parser.txt`. If a squash merge removed that commit, use `git diff <recorded hash> <file>`, because each recorded hash is a git blob.
2. Decide whether the check still describes the code. A new grammar rule needs a rule in `Reference.cs`, written from the design and not from the reader. A new kind of token or operator needs a token in a scope of `Scopes.cs`.
3. Run `tools/formal.sh check parser`. If it is red, read the next section.
4. Run `tools/formal.sh mutate parser`. If a patch does not apply, make the same break in the new code and write the patch again. If the change adds a decision that no patch breaks, add a patch.
5. Commit the code. Then run `tools/formal.sh confirm parser`, and commit the record.

`confirm` records a commit and the hash of each covered file. It cannot know that you did step 2. Do not edit the record by hand to make the guard green.

If only a member of `ReadOnlySpan` is missing in the `counted` build, add it to `Counted/CountedSpan.cs` with the number of characters that it looks at.

## When the check is red

The report gives the property, the scope, and the shortest text of the first length that fails:

```text
FAIL c: the reader Reads, and the reference Rejects
     scope: parentheses
     text:  ((a+a))==1
```

Decide who is right before you change anything:

1. Read the text with the rules in `docs/v2/design.md` section 4. Write down the tree that they give.
2. Compare with v1 while it is in the repository: `V1Grammar.Ask` tells if v1 reads the text. A break that section 9 of the design lists is not a bug.
3. Decide:
   - **The reader is wrong.** It is a real bug. Report the text and the harm. Do not weaken the reference, the scope, or the limit to make the check green.
   - **The reference is wrong.** Correct the rule in `Reference.cs`, and run `check.sh v1` while v1 exists.
   - **The grammar changed on purpose.** Name the section of the design that says so. Then change the reference and the numbers in `Expected`.

A red a, b, or d does not depend on the reference, so it is almost always a real bug. For d, look first for a loop that reads the same text again. Raise a limit only when you can say why the cost is still linear.

`expects ... texts` with no property letter means that a scope or the grammar changed. Find out which one before you change the number.

## Add a target

1. Make the folder `tools/formal/<target>/` with a `check.sh` that pins its tools, prints its scope and the number of cases, and exits with 1 on a failure.
2. Add at least one `mutations/<name>.patch` for each property. Its first lines are `Breaks:`, `Run:` (the arguments of `check.sh`), and `Expect:` (a text that the red output must contain). The patch paths start at the root of the repository.
3. Make `coverage/<target>.txt` with a first line that starts with `#`, and one `covers <git path pattern>` line for each pattern. Then run `tools/formal.sh confirm <target>`.
4. Add a section for the target to this skill.

`tools/formal.sh` finds the target by its folder. CI then runs it too.
