# QueryKit v2 design

QueryKit v2 parses the same filter and sort strings as v1.18.0 and gives the same results. It allocates less, uses no reflection, and runs under Native AOT. This document sets the types, the signatures, and the order of work. Section 9 lists every breaking change.

Four decisions came with the task and are not argued here:

- A source generator supplies all type information. There is no reflection fallback.
- QueryKit keeps no cache of parsed filters.
- An unquoted word on the right side throws `ParsingException`, unless it is a property, `true`, `false`, `null`, a number, a date, a Guid, or an enum name (#111).
- The targets are net10.0 and net11.0.

## 1. The design in one page

```
text -> FilterReader -> SyntaxNode[] -> FilterBinder -> TreeBuilder -> Expression<Func<T, bool>>   (IQueryable)
                                             |      \-> StepBuilder -> Step chain                  (IEnumerable)
                                        TypeShape<T>
                                   (from the generator)
```

1. `FilterReader` turns the text into a flat array of small structs. It knows the grammar and the configured names. It knows nothing about `T`.
2. `FilterBinder` resolves names against `TypeShape<T>`, converts values, and applies the rules for allow lists, depth, and ignored clauses.
3. The binder calls one of two builders. `TreeBuilder` makes an expression tree with v1's shape. `StepBuilder` makes a chain of small objects that test rows directly.

Two limits hold whatever we build, so they come first.

**EF Core cannot run a QueryKit filter under Native AOT today.** EF's documentation says that its Native AOT support is experimental, and that [dynamic queries are not supported](https://learn.microsoft.com/en-us/ef/core/performance/nativeaot-and-precompiled-queries#dynamic-queries-are-not-supported). A filter that arrives as text is always a dynamic query. Under AOT, v2 promises parsing, tree building, and in-memory filters and sorts. If EF adds dynamic queries under AOT, v2 should need no change, but nobody can test that today.

**"No `Compile()`" and "never slower at any row count" cannot both hold.** v2 was faster than v1 in every measured case up to 20,000 rows. From about 100,000 in-memory rows, a filter with several cheap clauses is slower, by up to 2 times. Section 6 has the numbers, and section 10 asks the user to accept the gap.

## 2. Public API

Every public member of v1.18.0 is in this section. "Same" means the same name, signature, and behavior, apart from the breaks in section 9.

### QueryKit

| v1 member | v2 | Reason |
|---|---|---|
| `QueryKitExtensions.ApplyQueryKit` (2 overloads) | Same | |
| `QueryKitExtensions.ApplyQueryKitFilter` (2 overloads) | Same | The in-memory overload no longer compiles a tree |
| `QueryKitExtensions.ApplyQueryKitSort` (2 overloads) | Same | The in-memory overload no longer compiles a tree |
| `FilterParser.ParseFilter<T>` | Same | |
| `FilterParser.LogicalOperatorParser` | Removed | Its type comes from Sprache, and v2 does not use Sprache |
| `SortParser.ParseSort<T>` | Same | |
| `SortParser.SortExpressionInfo<T>` with `Expression`, `IsAscending` | Same | |
| `QueryKitPropertyMappings.Property`, `DerivedProperty`, `CustomOperation` | Same | |
| `QueryKitPropertyMappings.GetPropertyInfo`, `GetPropertyInfoByQueryName`, `GetDerivedPropertyInfoByQueryName`, `GetCustomOperationInfoByQueryName`, `GetPropertyPathByQueryName`, `GetMaxDepthForProperty` | Same | |
| `QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths` | Removed | The parser stopped using it. Only two tests call it |
| `QueryKitPropertyMapping<TModel>`: constructor, `PreventFilter`, `PreventSort`, `HasQueryName`, `HasConversion<TTarget>`, `HasMaxDepth`, `HasCaseInsensitiveMode` | Same | |
| `QueryKitCustomOperationMapping<TModel>`: `HasQueryName`, `PreventFilter` | Same | |
| `QueryKitPropertyInfo`: `Name`, `CanFilter`, `CanSort`, `QueryName`, `CaseInsensitiveComparison` | Same | |

### QueryKit.Configuration

| v1 member | v2 | Reason |
|---|---|---|
| `CaseInsensitiveMode` (`Lower`, `Upper`) | Same | |
| `IgnoredClauseBehavior` (`ReplaceWithTrue`, `Remove`, `Throw`) | Same | |
| `IQueryKitConfiguration` (all members) | Same | |
| `IQueryKitAllowList` (`UseAllowList`) | Same | Merging it into `IQueryKitConfiguration` would break types that implement the interface |
| `IQueryKitFilterBehavior` (`ParameterizeFilterValues`, `IgnoredClauseBehavior`) | Same | As above |
| `IQueryKitParseLimits` (`MaxNestingDepth`, `MaxInputLength`) | Same | As above |
| `QueryKitConfiguration` (constructor and all properties) | Same | Consumers subclass it |
| `QueryKitSettings` (all properties, `Property`, `DerivedProperty`, `CustomOperation`, `DefaultMaxNestingDepth`, `DefaultMaxInputLength`) | Same | |
| `QueryKitData` (`Filters`, `SortOrder`, `Configuration`) | Same | |

The settings on both `IQueryKitConfiguration` and `QueryKitSettings` are the operator texts (`EqualsOperator`, `NotEqualsOperator`, `GreaterThanOperator`, `LessThanOperator`, `GreaterThanOrEqualOperator`, `LessThanOrEqualOperator`, `ContainsOperator`, `StartsWithOperator`, `EndsWithOperator`, `NotContainsOperator`, `NotStartsWithOperator`, `NotEndsWithOperator`, `InOperator`, `NotInOperator`, `SoundsLikeOperator`, `DoesNotSoundLikeOperator`, `HasCountEqualToOperator`, `HasCountNotEqualToOperator`, `HasCountGreaterThanOperator`, `HasCountLessThanOperator`, `HasCountGreaterThanOrEqualOperator`, `HasCountLessThanOrEqualOperator`, `HasOperator`, and `DoesNotHaveOperator`), `CaseInsensitiveAppendix`, `AndOperator`, `OrOperator`, `AllowUnknownProperties`, `DbContextType`, `MaxPropertyDepth`, `CaseInsensitiveComparison`, and `PropertyMappings`.

### QueryKit.Exceptions

| v1 member | v2 | Reason |
|---|---|---|
| `QueryKitException` and its derived types: `ParsingException`, `PreventedPropertyException`, `QueryKitDbContextTypeException`, `QueryKitInputLengthExceededException`, `QueryKitNestingDepthExceededException`, `QueryKitParsingException`, `QueryKitPropertyDepthExceededException`, `SortParsingException`, `SoundsLikeNotImplementedException`, `UnknownFilterPropertyException` | Same types, constructors, and properties | A grammar error has no Sprache `InnerException` (section 4.4) |
| `QueryKitParsingReason` (`Other`, `UnsupportedOperator`, `NeedsList`, `RefusesNull`, `NeedsCollection`) | Same | |
| `ParsingException`: `Value`, `PropertyName`, `TargetType`, `Line`, `Column` | Same | |
| `QueryKitParsingException`: `Reason`, `Operator` | Same | |
| - | New: `QueryKitMetadataException : QueryKitException` with `Type Type` | Thrown when the generator did not serve a type. The message names the fix |

### QueryKit.Operators

| v1 member | v2 | Reason |
|---|---|---|
| `ComparisonOperator`: 24 factory methods (`EqualsOperator(bool caseInsensitive = false, bool usesAll = false)` and so on) | Same | |
| `ComparisonOperator`: 24 `CaseSensitive...Operator` fields | Changed to `readonly` | Any code could replace `==` for the whole process |
| `ComparisonOperator`: `GetByOperatorString`, `Operator()`, `IsCountOperator()`, `IsStringComparisonOperator`, `CaseInsensitive`, `UsesAll`, `CaseSensitiveAppendix`, `AllPrefix` | Same | Custom operations receive an operator and read these |
| `ComparisonOperator.GetExpression<T>` | Removed | It builds trees by reflection. `TreeBuilder` does this work |
| `ComparisonOperator` protected constructor | Removed, and the class is sealed | The parser cannot call a consumer's operator. `CustomOperation` is the supported way |
| `LogicalOperator`: `AndOperator`, `OrOperator`, `GetByOperatorString`, `Operator()` | Same | |
| `LogicalOperator`: `GetExpression`, constructor | Removed, and the class is sealed | As for `ComparisonOperator` |
| `ArithmeticOperator`: `Symbol`, `Precedence`, `FromSymbol`, `Add`, `Subtract`, `Multiply`, `Divide`, `Modulo` | Same | |
| `ArithmeticOperator`: `GetExpression`, protected constructor | Removed, and the class is sealed | Only the parser used them |
| From SmartEnum: `Name`, `Value`, `List`, `ToString`, equality, `FromName`, `TryFromName`, `FromValue`, `TryFromValue`, conversions to and from `int` | Same | Declared on the operator classes. A failed lookup throws `QueryKitParsingException`, not `SmartEnumNotFoundException` |
| From SmartEnum: `CompareTo`, `<`, `<=`, `>`, `>=`, `When`, `Then` | Removed | The order of operators has no meaning, and a C# `switch` does the work of `When` |

```csharp
public sealed class ComparisonOperator : IEquatable<ComparisonOperator>
{
    public const char CaseSensitiveAppendix = '*';
    public const char AllPrefix = '%';

    public static IReadOnlyCollection<ComparisonOperator> List { get; }
    public string Name { get; }                      // "=="
    public int Value { get; }                        // 0 to 23, unchanged from v1
    public bool CaseInsensitive { get; }
    public bool UsesAll { get; }
    public bool IsStringComparisonOperator { get; }

    public static readonly ComparisonOperator CaseSensitiveEqualsOperator;   // and 23 more
    public static ComparisonOperator EqualsOperator(bool caseInsensitive = false, bool usesAll = false); // and 23 more

    public static ComparisonOperator GetByOperatorString(string op, bool caseInsensitive = false, bool usesAll = false);
    public string Operator();                        // Name, plus "*" when case-insensitive
    public bool IsCountOperator();
    // FromName, TryFromName, FromValue, TryFromValue, int conversions.
    // Equality compares Value only, as SmartEnum does: "==" equals "==*".
}
```

The factories return shared instances. There are 24 operators and 4 flag combinations, so 96 objects exist per process.

### QueryKit.Expressions

`ArithmeticExpression` (`ToLinqExpression`, `GetExpressionType`), `BinaryArithmeticExpression` (`Left`, `Operator`, `Right`), `GroupedArithmeticExpression` (`Inner`), `LiteralArithmeticExpression` (`Value`, `ValueType`), and `PropertyArithmeticExpression` (`PropertyPath`) are removed. They were the parser's own nodes. No public method accepted or returned one.

### New members

```csharp
namespace QueryKit;

/// Asks the generator for a type that no QueryKit call in the source names.
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class QueryKitTypeAttribute(Type type) : Attribute;
```

The `QueryKit.Generated` namespace holds the types that generated code calls. They are public because generated code lives in the consumer's assembly. Each has `[EditorBrowsable(EditorBrowsableState.Never)]`. They stay binary-compatible inside a major version, because a library built against 2.0 carries generated code that calls them.

## 3. Type metadata and the generator

### 3.1 The metadata model

One `TypeShape<T>` describes one type. It holds members, not strings to look up later. The probe in `shape/` ran hand-written shapes through 12 filters. The trees matched v1 by text, by EF's own expression comparer, by SQL, and by rows.

```csharp
namespace QueryKit.Generated;

public static class QueryKitMetadata
{
    // Idempotent. The first call for a type wins.
    public static void Register<T>(Func<TypeShape<T>> create);
    public static void RegisterSoundsLike<TContext>(Expression<Func<string, string>> template, Func<string, string> call);
}

public abstract class TypeShape
{
    public abstract Type Type { get; }
    public MemberShape? Find(ReadOnlySpan<char> name);   // ignores case, declaration order
}

public sealed class TypeShape<T> : TypeShape
{
    public TypeShape(MemberShape[] members, TextConstructor<T>? fromText = null, ValueReader<T>? read = null);
}

// What the binder and both builders can ask of a member. No caller sees the type arguments.
public abstract class MemberShape
{
    public string Name { get; }
    public bool AllowsNull { get; }                      // from the nullable annotation, for #211
    public abstract TypeShape Value { get; }             // the element type for a collection

    internal abstract Expression On(Expression owner);   // TreeBuilder
    internal abstract Step? Test(in BoundClause clause);  // StepBuilder
    internal abstract SortKey SortKey();                 // in-memory sort
}
```

The member types are sealed:

| Type | Serves |
|---|---|
| `ValueMember<TOwner, V, TKind, TGet>` | Numbers, `bool`, `char`, enums, dates, `Guid`, and user structs |
| `NullableMember<TOwner, V, TKind, TGet>` | `V?` |
| `TextMember<TOwner, TGet>` | `string` |
| `ObjectMember<TOwner, V, TGet>` | Any other class or interface |
| `CollectionMember<TOwner, TCollection, TItem, TGet>` | `IEnumerable<TItem>` other than `string` |
| `InnerMember<TOwner, V, TKind, TGet>` | A member of a struct, read by reference with no boxing |

`TGet` is a generated struct with one static method:

```csharp
public interface IValueGet<V> where V : struct { static abstract V Get(object row); }
public interface INullableGet<V> where V : struct { static abstract V? Get(object row); }
public interface IObjectGet { static abstract object? Get(object row); }
public interface IInnerGet<TOwner, V> where TOwner : struct { static abstract V Get(in TOwner owner); }
```

`TKind` says which comparisons the value type has, because `int` has `>`, `DateTime` has only `CompareTo` as an interface, and an enum has neither. The generator picks the kind, and the member asks it for a step:

```csharp
public interface IValueKind<V> where V : struct
{
    // null when the type does not have the operator. The binder then throws ParsingException.
    static abstract Step? Step<TMaker>(TMaker maker, ComparisonOperator op, V value) where TMaker : struct, IStepMaker<V>;
}
public interface IStepMaker<V> where V : struct { Step Make<TTest>(TTest test) where TTest : struct, ITest<V>; }

public readonly struct Numbers<V> : IValueKind<V> where V : struct, INumber<V>;                       // C# operators
public readonly struct Ordered<V> : IValueKind<V> where V : struct, IComparable<V>, IEquatable<V>;    // dates, Guid
public readonly struct EqualOnly<V> : IValueKind<V> where V : struct;                                 // bool, enums
```

A user struct with its own operators gets a generated kind that calls them. The `kinds/` probe ran 14 clauses under AOT. 13 gave C#'s answer, and `>` on an enum was refused, as in v1.

**No class that tests rows may take a reference type as a type argument.** The .NET runtime shares one compiled body between all reference types, and the shared body calls `Get` indirectly. The disassembly showed two indirect calls per clause with a reference type argument, and one without. That is why `Get` takes `object`.

The expression template is a lambda that the C# compiler turns into a tree:

```csharp
// Generated code for Order.Total
new ValueMember<Order, decimal, Numbers<decimal>, OrderTotal>("Total", static () => x => x.Total)

file struct OrderTotal : IValueGet<decimal>
{
    public static decimal Get(object row) => Unsafe.As<Order>(row).Total;
}
```

`On(owner)` calls `MemberExpression.Update(owner)` on the template body. No code names a `PropertyInfo` or a `MethodInfo`. The same method serves `Select`, `Any`, `Contains`, and every other call that v1 found by reflection. The template is built on first use and kept.

`Unsafe.As` is safe here because the row type is fixed by the registration. Debug builds of QueryKit's own tests assert the type.

**Best alternative: `MethodInfo` and `PropertyInfo` fields that the generator fills with `typeof(T).GetProperty(...)`.** It loses because the team standard bans `System.Reflection`, and because the trimmer must then be told to keep each member.

### 3.2 What a shape holds

| Need | What the generator emits |
|---|---|
| `HasConversion<string>` | `TextConstructor<T>`: a public `T(string)` constructor as a tree template and as a delegate. A type with no such constructor gets none, and v2 throws v1's error |
| `HasConversion<TTarget>` for another target | Nothing. The library holds the readers for built-in types. The generator reads `TTarget` from the call when it is an enum |
| Enums | `ValueReader<T>`: `Enum.TryParse<T>`, which is AOT-safe. Matching is case-sensitive, and numbers are accepted |
| `Nullable<T>` | `NullableMember`. `HasValue` and `Value` resolve as members |
| Collections | `CollectionMember` with typed `Select`, `SelectMany`, `Any`, `All`, `Count`, and `Contains` templates |
| Two collections in one path | `SelectMany` from the outer member. The typed call needs both type arguments, so the generator emits it for each collection whose item type has a collection |
| User-defined operators (`Money + Money`, record `==`) | One operator template and one delegate for each public operator |
| Arithmetic conversions | Nothing. The library has a fixed table from pairs of numeric types to the result type, with v1's ranks |
| `SoundsLike` | `RegisterSoundsLike<TContext>` for each `typeof(X)` assigned to `DbContextType` that has a public static `SoundsLike(string)` |
| Derived properties | Nothing. The user's lambda is the template (section 5.4) |
| Custom operations | Nothing for the operation. `TModel` is discovered like any other type |

Members follow v1's order: declared members first, then inherited ones, and properties before fields. Lookup ignores case, and the first match wins. Indexers, static members, and non-public members are skipped.

The library has built-in shapes for `string`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, and the numeric types.

`QueryKitMetadata` has one static generic slot per type, so a lookup is a field read. There is no dictionary of types, except for the `DbContextType` lookup.

### 3.3 How types are discovered

The generator starts at the QueryKit calls that name a type: `ApplyQueryKit`, `ApplyQueryKitFilter`, `ApplyQueryKitSort`, `ParseFilter`, `ParseSort`, `Property`, `DerivedProperty`, and `CustomOperation`. If the type argument is a concrete type, it is a root. If the type argument is a type parameter, the method or type that declares it becomes a **carrier**, and the generator looks at each use of the carrier in turn.

```csharp
public static Page<T> Search<T>(this IQueryable<T> rows, string filter) => ...ApplyQueryKitFilter(filter)...; // carrier
db.Orders.Search(text);                                                                                       // root: Order
```

The set of names to look for grows until nothing new is found. Interface implementations and overrides carry through to the interface or base method. The rule over-approximates on purpose: `IHandler<ListQuery<T>, Page<T>>` marks `T`.

A library exports its carriers, so an app that calls `Search<Order>` gets a shape for `Order`:

```csharp
[assembly: QueryKitCarrier("M:Lib.Ext.Search``1(System.Linq.IQueryable{``0},System.String)#0")]
```

A library built with the generator that has no carrier exports an empty marker. A referenced assembly that uses QueryKit but has no marker was built without the generator. The generator treats each of its public type parameters as a carrier.

From each root, the generator walks public members to find the types a path can reach. Three rules bound the walk:

- A type from the consumer's code or a third-party package is walked fully.
- A framework type is described, but the types of its members are not, unless they have a built-in shape. `Uri.Host` works. `Uri.Host.Length` works because `string` is built in.
- A constructed generic type stops at five levels, so `Node<Node<...>>` ends. The generator reports QK003.

**Best alternative: an attribute on each filterable type.** It gives a smaller generator. It loses because every consumer would have to edit every entity, and the consumer API is meant to stay the same. `[assembly: QueryKitType(typeof(X))]` stays as the answer for types that only run-time code names.

### 3.4 Caching in the generator

The prototype reads `CompilationProvider` and scans everything on each edit. The shipping generator has four steps:

| Step | Input | Output |
|---|---|---|
| 1. Index names | One syntax tree | The simple names used in it. Kept per tree, so an edit reindexes one file |
| 2. Discover | The index and the compilation | Roots and carriers, as strings in equatable records |
| 3. Describe | One root | A `TypeModel` record with no Roslyn symbols |
| 4. Emit | One `TypeModel` | One source file |

Steps 3 and 4 run per type. Steps 1 to 4 register through `RegisterImplementationSourceOutput`, so the editor does not run them while the user types. Diagnostics come from a separate analyzer in the same package, because a generator that reports diagnostics must keep locations, and locations defeat the cache.

The `flow/` probe ran this on 3,000 files. An unrelated edit took 66 to 82 ms, and all 301 outputs came from the cache. The first run bound 300 calls in 0.26 to 0.44 s. A scan that binds every generic call bound 60,600 in 5.6 to 24 s. The machine was busy, so read these as orders of magnitude.

**Best alternative: `CreateSyntaxProvider` with a predicate on method names.** It is the standard shape. It loses because the carrier names are not known until discovery runs, so the predicate would have to accept every generic call.

### 3.5 Two assemblies that generate the same type

The content of a shape depends only on the type's public definition, which both assemblies read from the same metadata. The two shapes are equal, so the first registration wins and the second is a no-op. Registration stores a factory delegate and builds nothing.

`[ModuleInitializer]` runs before any other code in the module. A call that names the closed type sits in the assembly that generated the shape, so the shape is always registered in time.

If no shape exists, `ApplyQueryKitFilter<T>` throws:

```
QueryKitMetadataException: QueryKit has no metadata for 'Shop.Order'. The source generator did not find a
QueryKit call that names this type. Add [assembly: QueryKit.QueryKitType(typeof(Shop.Order))].
```

### 3.6 Packaging

The generator DLL ships in `analyzers/dotnet/cs/` of the `QueryKit` package. The probe built a package and three apps with SDK 10.0.405 and 11.0.101. The generator ran in all three: the app that references the package, the app that references a project that references it, and the app that references a package that depends on it.

That third result needs care. NuGet writes `exclude="Build,Analyzers"` for a dependency by default, so a reader would expect the generator not to flow. It flowed in both SDKs we tried. U7 therefore keeps this test in CI for each supported SDK.

**Best alternative: `buildTransitive/QueryKit.targets` with an explicit `<Analyzer Include>`.** It also reached all three apps, and it does not depend on NuGet's rules. It loses for now because it is a custom path that tools do not expect. It is the fallback if the CI test ever fails. Shipping both would run the generator twice.

The generator targets netstandard2.0 with Roslyn 5.0, the version in the .NET 10 SDK.

### 3.7 Diagnostics

| Id | Severity | Reported when |
|---|---|---|
| QK001 | Error | A root type, or a type it is nested in, is `private`, `protected`, or `file`. Generated code cannot name it |
| QK002 | Warning | `HasConversion<string>` is used for a type with no public `T(string)` constructor and no built-in reader. Comparing it with a value throws. Comparing it with `null` works, so this is not an error |
| QK003 | Warning | A generic type nests deeper than five levels. Deeper paths throw at run time |
| QK004 | Info | A member is skipped: a pointer, a ref struct, or a type that generated code cannot name |
| QK005 | Warning | `DbContextType` is assigned a value that is not `typeof(X)`, so `SoundsLike` cannot be found |
| QK006 | Error | The project's C# language version is below 11, which static abstract members need |

An open type parameter that no caller closes gets no diagnostic. In a library it is normal, and the exported carrier covers it.

A member marked `[Obsolete]` is served, and generated code turns off CS0612 and CS0618. For a member marked `[Obsolete(error: true)]`, no code can read it, so it gets QK004.

Generated code cannot name an anonymous type, but v1 filters lists of them. C# gives two anonymous objects one type when they are in the same assembly and have the same property names, types, and order. The generator therefore registers the shape from an example, `Register(new { Age = default(int) }, ...)`, and reads its members through delegates. No probe covers this. U4 tests it.

F# and Visual Basic do not run C# generators. A project in either language must keep its filterable types, or a list of `QueryKitType` attributes for them, in a C# project.

## 4. Lexer, parser, and syntax nodes

### 4.1 Data shapes

```csharp
internal enum NodeKind : byte
{
    And, Or,                                            // First and Next link the operands
    Compare,                                            // First is the left side, Operator the operator, Next the right side
    PropertyList,                                       // First is the first name
    Name, List, Text, Bare, Number, Date, Time, Guid, Null,
    Add, Subtract, Multiply, Divide, Modulo
}

internal readonly struct TextSpan(int start, int length);

internal struct SyntaxNode                              // 20 bytes
{
    public NodeKind Kind;
    public byte Operator;                               // ComparisonOperator.Value
    public NodeFlags Flags;                             // CaseInsensitive, UsesAll, Quoted, Raw, AtPrefix
    public TextSpan Text;
    public int First;                                   // index of the first child, or -1
    public int Next;                                    // index of the next sibling, or -1
}

internal ref struct SyntaxBuffer                        // rents from ArrayPool, returned in Dispose
{
    public int Add(SyntaxNode node);
    public readonly ref SyntaxNode this[int index] { get; }
}

internal ref struct FilterLexer(ReadOnlySpan<char> text, in NameTable names)
{
    public Token Next();                                // one token of look-ahead, no token list
}

internal ref struct FilterReader
{
    public static int Read(ReadOnlySpan<char> text, IQueryKitConfiguration config, ref SyntaxBuffer nodes); // returns the root
}
```

A chain `a && b && c` is one `And` node with three operands. The reader handles it in a loop, and so do both builders. A flat chain of any length uses constant stack.

`NameTable` is a `ref struct` that reads the operator texts and query names from the configuration at each parse. The configuration is mutable, and consumers do change it, so nothing is kept between parses. When an operator text is the default one, a reference comparison skips the alias search.

### 4.2 One read serves both outputs

The reader is not generic and does not know the output. The binder walks the nodes once and calls a builder:

```csharp
internal interface IFilterBuilder<TClause>
{
    TClause Compare(in BoundClause clause);
    TClause Arithmetic(in BoundArithmetic clause);
    TClause CustomOperation(CustomOperation operation, ComparisonOperator op, object? value);
    TClause Ignored();
    TClause Join(bool and, ReadOnlySpan<TClause> clauses);
}

internal readonly struct TreeBuilder : IFilterBuilder<Expression>;
internal readonly struct StepBuilder : IFilterBuilder<StepRange>;
```

A name, a value, and an error therefore mean the same thing in a database query and in memory.

**Best alternative: one generic pass with no node array**, as in the first spike. It saves one pooled array. It loses for two reasons. The parser would exist once per output type, and a grammar test would need a `TypeShape`. With nodes, the grammar is testable with a string and nothing else.

An opening parenthesis can start a group, an arithmetic expression, or a property list. v1 tries each and backtracks. v2 decides with one forward scan to the matching parenthesis: a top-level comma means a property list, and a comparison operator inside means a group. Otherwise it is arithmetic. One scan classifies every parenthesis nested inside, so the cost stays linear.

### 4.3 Grammar rules kept from v1

- Query names match first, longest first, and ignore case. A query name can contain any character.
- An operator alias needs whitespace or the end of the text after it. The default operator texts stay valid beside aliases.
- `*` after an operator ignores case, and `%` before it means "all".
- `"..."` has no escapes. A raw string has three or more quotes and loses one space at each end when both ends have one.
- `@` before a value stays part of the value.
- Arithmetic needs parentheses. `*`, `/`, and `%` bind tighter than `+` and `-`.
- A property list joins with "or" for a positive operator and with "and" for a negative one.
- The in operators also read a quoted `"[a, b]"` as a list.

Three grammar changes are planned: a bare word is an error (#111), a quoted list item keeps its spaces (#216), and the SoundsLike aliases work, which v1 left out of its alias table. The bare-word check runs in the binder, because an enum name is valid only for an enum property.

### 4.4 Errors and positions

- A grammar error is a `ParsingException` with `Line` and `Column` at the first character that cannot continue the filter. The end of the text counts as length + 1.
- v1 pointed at the end of the last complete clause, because Sprache backtracks. `Title == "a" && Count` reported column 14 in v1. It reports column 22 in v2.
- `InnerException` was a Sprache type. It is null in v2.
- A grammar error anywhere in the text wins over an unknown property or a bad value, because reading finishes before binding starts.
- A value error keeps v1's message, `Value`, `PropertyName`, and `TargetType`. `Line` and `Column` stay null for it, because v1 documents them as set only for a syntax failure.
- v1 leaked `ArgumentException` for `Count == null` and similar filters. v2 throws `ParsingException`.

### 4.5 Limits

`MaxInputLength` is checked before the first character is read. `MaxNestingDepth` counts every kind of parenthesis, as in v1, in a field of the reader. Both stay off by default.

A deep filter with no limit set could overflow the stack, which ends the process. The reader calls `RuntimeHelpers.TryEnsureSufficientExecutionStack` at each group and throws `ParsingException` when it returns false.

### 4.6 Culture

Numbers, dates, and names use the invariant culture. Three v1 rules look odd and are kept, because they decide results:

- `TimeSpan` parses with the current culture.
- Case-insensitive text uses `ToLower()` or `ToUpper()` with the current culture.
- A single `DateTime` ending in `Z` is UTC, and any other is local. In a list, a value with no offset keeps the kind `Unspecified`.

Values convert from `ReadOnlySpan<char>` through `ISpanParsable<T>`. The library has one closed table of value types, so no `Type` lookup happens for them.

## 5. Expression trees and EF Core

### 5.1 Where the tree shape must match v1 exactly

EF Core keys its query cache on the tree. A different shape gives different SQL or a cache miss. Tests also compare `ToString()`. These shapes are fixed:

| Clause | Shape |
|---|---|
| Parameters | `x` for the row, `y` in `Select` and `SelectMany`, `z` in `Any` and `All` |
| `Title @=* "a"` | `(x.Title != null) AndAlso x.Title.ToLower().Contains("a".ToLower())` |
| `Title !@= "a"` | `(x.Title == null) OrElse Not(x.Title.Contains("a"))` |
| `Tags == "a"` | `x.Tags.Any(z => z == "a")`, and `All` with `%` |
| `Kids.Title == "a"` | `x.Kids.Select(y => y.Title).Any(z => z == "a")` |
| `Tags #> 2` | `x.Tags.Count() > 2` |
| Guid with a text operator | `x.Id.ToString().Contains("a")` |
| `Age ^^ [1, 2]` | `Constant(InListValues<int>).Contains(x.Age)` |
| `HasConversion<string>` | `x.Email == new Email("a")` |
| `^^` and SoundsLike, custom operations, property lists | As v1, checked by the recorded corpus (section 8) |
| An ignored clause | `True == True` |

Unit tests in v1 pin these texts, and U5 runs all of them without edits to the expected text.

### 5.2 Values and the query cache

With `ParameterizeFilterValues`, a value is `Field(Constant(FilterValue<V>), "Value")`. EF turns it into a SQL parameter, so filters that differ only in values share one cache entry.

`InListValues<V>` compares by content, so two equal lists hit the same cache entry in constant mode. `DateTime` compares by ticks and kind, and `DateTimeOffset` by ticks and offset. Both types move to v2 unchanged. `null` stays a constant in both modes, because EF writes `IS NULL` for it.

### 5.3 Operators in trees

`Expression.GreaterThan(left, right)` finds a `decimal` operator by reflection. After trimming, it throws `The binary operator GreaterThan is not defined for the types 'System.Decimal'`. The publish gave no warning. The library therefore builds each operator from a compiled template and passes `template.Method` to `Expression.MakeBinary`.

Templates alone were not enough: 11 of 87 still failed, all for `decimal`. One `[DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]` on the template class fixed all 11. An AOT test covers each operator and type pair, because the compiler gives no warning for this fault.

### 5.4 Derived properties and custom operations

The user's lambda is already a tree, so v2 puts it into the filter with its parameter replaced. Two things change:

- `DerivedProperty` takes `Expression<Func<T, object>>`, so a number or date body arrives as `Convert(body, object)`. v1 compared the boxed value, and `doubled == 4` threw `ParsingException`. v2 removes the outer `Convert` and compares the real type.
- For a `bool` body, the SQL loses a cast. v1 wrote `CAST(r."Age" > 25 AND ... AS boolean)`. v2 writes `r."Age" > 25 AND ...`. The rows are the same, and PostgreSQL can use an index on the plain form.

The replacer also stops at the user's own inner lambdas. v1 replaced the parameter of `x.Kids.Any(k => k.Count > x.Count)` twice and compared `x.Count` with itself.

A custom operation keeps v1's `Expression.Invoke` shape and v1's value conversion.

### 5.5 Sorting

`ParseSort` returns `x => Convert(x.Age, object)` with v1's null checks on the path. The type `Expression<Func<T, object>>` is public API, so the boxing stays for databases, where it has no cost.

**Best alternative for section 5: give v2's trees a new, simpler shape.** For example, `Title @=* "a"` could drop its null check, because SQL does not need it. It loses because a new shape gives new SQL text, and consumers have indexes and query plans that depend on today's SQL.

## 6. In-memory evaluation

### 6.1 Linked steps

Each clause becomes one object. `&&` and `||` become links between the objects, so they cost no call.

```csharp
public abstract class Step                      // public only because generated kinds name it
{
    public Step? Yes, No;                       // null means the result is known
    public abstract bool Test(object? row);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected bool Go(bool result, object? row)
    {
        if (result) { var yes = Yes; return yes is null || yes.Test(row); }
        var no = No;
        return no is not null && no.Test(row);
    }
}

public interface ITest<V> { bool Is(V value); }              // GreaterThan<V>, In<V>, TextContains, ...

internal sealed class ValueStep<V, TGet, TTest>(TTest test) : Step
    where V : struct where TGet : struct, IValueGet<V> where TTest : struct, ITest<V>
{
    public override bool Test(object? row) => Go(test.Is(TGet.Get(row!)), row);
}
```

The other steps are `NullableStep`, `TextStep`, `PathStep` (an object on the way), `InnerStep` (a member of a struct), `CollectionStep` (any, all, and count), `PairStep` (property against property, and arithmetic), and `UserStep` (section 6.4).

For `a && b || c`, the links are `a.Yes = b`, `a.No = c`, `b.No = c`. The JIT turns the last call into a jump, which the disassembly confirmed. AOT compiles the same code, but nothing guarantees the jump there or in debug builds. `StepBuilder` therefore cuts a chain after 32 steps and puts a loop over the parts, so a long filter cannot overflow the stack.

The extension method hands the first step to LINQ:

```csharp
return source.Where<TEntity>(new Func<object, bool>(first.Test));
```

A `Func<object, bool>` is a valid `Func<TEntity, bool>` for a class, and `ApplyQueryKitFilter` requires a class. LINQ keeps its fast paths for `ToList`, `Count`, and arrays. The filter stays lazy, keeps its order, and throws at the same moment as v1.

### 6.2 Null rules, the same as v1

- A null on the path to a member throws `NullReferenceException`, as v1's compiled code did.
- A null collection throws `ArgumentNullException` with the parameter name `source`.
- `.Value` on an empty nullable throws `InvalidOperationException`.
- A null nullable compares as C# does: false for `<` and `>`, true for `!=` with a value.
- Text operators treat a null text as "does not contain".

`float` and `double` use the C# operators, so NaN behaves as it did. `DateTime`, `Guid`, and similar types do not implement the generic operator interfaces, so the `Ordered` kind uses `IComparable<V>` and `IEquatable<V>`.

`Title @=* "x"` keeps `ToLower()`. When both texts are ASCII and the culture is not Turkish or Azerbaijani, the step compares without allocating. The result is the same.

### 6.3 Large lists

v1 pays for `Compile()` on every call: 43 to 90 us for one clause, and 430 to 690 us for 20. v2 has no such cost, so it is far ahead on small lists. v1 then runs one compiled method per row, while v2 makes one indirect call per clause.

The table shows v2 time divided by v1 time for parse, filter, and `ToList`. Below 1 is faster than v1.

| Filter | 10,000 rows | 20,000 | 100,000 | 1,000,000 |
|---|---|---|---|---|
| One number | 0.32 | 0.53 | 0.96 | 1.21 |
| Typical (4 kinds of clause) | 0.16 | 0.20 | 0.66 | 1.04 |
| Nested path | 0.57 | 0.67 | 0.91 | 1.25 |
| `@=*` | 0.25 | 0.37 | 0.43 | 0.52 |
| 2 clauses | 0.42 | 0.49 | 0.88 | 1.24 |
| 5 clauses | 0.38 | 0.60 | 1.01 | 1.52 |
| 20 clauses | 0.40 | 0.53 | 1.14 | 1.47 |
| 6 clauses with "or" | 0.45 | 0.64 | 1.65 | 1.93 |

At 1 and 100 rows, every ratio is 0.02 or less. An earlier version of the same steps, run with `Count` in place of `ToList`, was up to 1.64 at 100,000 rows and 2.02 at 1,000,000.

These are medians of 9 batches of thread CPU time on an Apple M1 Max, with v1 and v2 interleaved. The machine was heavily loaded, so the ranges are wide. Trust the pattern more than the second decimal.

The gap is a near-constant 5 to 12 ns per row. The limit is the indirect calls: they stop the processor from working on several rows at once. On 1,000,000 rows and 5 clauses, v1 takes 16.6 ms and v2 takes 25.3 ms.

A list of 1,000 values in `^^` goes the other way. v2 tests a hash set and is 2.5 to 8 times faster, even at 1,000,000 rows.

We tried five ways to close the gap:

| Alternative | Why it loses |
|---|---|
| Call `Compile()` once a filter has seen 16,384 rows | It breaks the "no `Compile()`" rule, and it does not reach v1 either. At 1,000,000 rows it measured 1.42 for one clause, 1.22 for 5, and 1.23 for the "or" filter |
| QueryKit's own iterator that tests a window of rows at a time | LINQ's fast paths work only over its own iterators. `ToList` was up to 3.4 times slower than v1 |
| A generated `switch` that runs a small program per row | Slower than the steps, up to 2.4 times v1 |
| One step class per member, with the operator as a field | Slower per row, for 0.6 KB less per member |
| Closures joined with `&&` and `||` | One extra call for each join |

### 6.4 User-supplied expressions

A derived property or custom operation arrives as an `Expression`. Only `Compile()` can run it. v2 calls `Compile()` on that lambda alone, the first time an in-memory filter uses it, and keeps the delegate on the mapping. A database query never compiles it.

| | JIT | Native AOT |
|---|---|---|
| What `Compile()` does | Emits machine code, 54 us per lambda | Builds an interpreter, 2.6 us per lambda |
| 100,000 rows | 2.75 ms, against 0.67 ms for a plain member | 18.7 ms, against 8.2 ms for a plain member |

So the claim is exact this way: QueryKit never compiles a filter, and it compiles a user's lambda once per configuration object.

**Best alternative: C# interceptors that replace the `DerivedProperty` call and give the generator the lambda's source.** It would remove the last `Compile()`. It loses because a lambda can capture local variables, which an interceptor cannot reach. It can be added later with no API change.

`AsQueryable()` over a list is a third case. The .NET library compiles or interprets that tree itself, and v2 cannot change this.

### 6.5 Sorting

```csharp
internal abstract class SortKey
{
    public abstract IOrderedEnumerable<T> First<T>(IEnumerable<T> rows, bool descending) where T : class;
    public abstract IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> rows, bool descending) where T : class;
}
```

Each subclass knows its key type, so numbers and dates are not boxed. A null on the path gives a null key, as in v1. The `sort/` probe compared 5 sorts at 3 sizes. The order was the same in all 15 cases:

| Sort | Rows | v1 | v2 | v1 memory | v2 memory |
|---|---|---|---|---|---|
| `Age, Name desc` | 10 | 62.2 us | 0.3 us | 11,640 B | 936 B |
| `Age, Name desc` | 1,000 | 213.6 us | 98.2 us | 71,040 B | 36,576 B |
| `Age, Name desc` | 100,000 | 57.4 ms | 39.3 ms | 6.0 MB | 3.6 MB |

The v2 times use keys that were already built, so they leave out the parse of a short text. `ApplyQueryKitSort` also accepts structs. Those rows are boxed once each.

## 7. Files and modules

No file may pass 400 lines. CI checks this for `QueryKit/` and `QueryKit.Generator/`.

```
QueryKit/
  FilterParser.cs  SortParser.cs  QueryKitExtensions.cs            entry points, about 100 lines each
  QueryKitTypeAttribute.cs
  Configuration/   as v1, plus one file per interface
  Exceptions/      as v1, plus QueryKitMetadataException.cs
  Mappings/        QueryKitPropertyMappings.cs  QueryKitPropertyMapping.cs
                   QueryKitCustomOperationMapping.cs  QueryKitPropertyInfo.cs  MemberPath.cs
  Operators/       ComparisonOperator.cs  LogicalOperator.cs  ArithmeticOperator.cs
  Syntax/          NameTable.cs  FilterLexer.cs  FilterReader.cs  ParenthesisScan.cs
                   SyntaxNode.cs  SyntaxBuffer.cs  SortReader.cs  ParseError.cs
  Binding/         FilterBinder.cs  PathBinder.cs  ValueBinder.cs  ValueReaders.cs
                   ArithmeticBinder.cs  BoundClause.cs  IFilterBuilder.cs
  Trees/           TreeBuilder.cs  TextTrees.cs  CollectionTrees.cs  ArithmeticTrees.cs
                   OperatorTemplates.cs  CallTemplates.cs  FilterValue.cs  InListValues.cs  LambdaBody.cs
  Memory/          StepBuilder.cs  ValueSteps.cs  TextSteps.cs  CollectionSteps.cs
                   PairSteps.cs  UserStep.cs  TextTests.cs  SortKeys.cs
  Generated/       QueryKitMetadata.cs  TypeShape.cs  MemberShape.cs  Members.cs  Getters.cs  ValueKinds.cs
                   Step.cs  BuiltInShapes.cs  QueryKitCarrierAttribute.cs
QueryKit.Generator/   netstandard2.0
  QueryKitGenerator.cs  NameIndex.cs  Discovery.cs  Carriers.cs  TypeDescriber.cs
  TypeModel.cs  ShapeEmitter.cs  SoundsLikeEmitter.cs  Diagnostics.cs  DiagnosticAnalyzer.cs
QueryKit.Generator.Tests/
QueryKit.AotTests/        a console app that CI publishes and runs
QueryKit.PackageTests/    builds the package and the consumer apps
QueryKit.Benchmarks/
```

`Syntax` depends on nothing in QueryKit except configuration and exceptions. `Binding` depends on `Syntax` and `Generated`. `Trees` and `Memory` depend on `Binding` and never on each other.

`MemberPath.cs` reads the path from a mapping lambda such as `x => x.Address.City`. It reads `MemberExpression.Member.Name`, which is a `System.Reflection` type. It is the only file with a suppression of the reflection ban.

`Microsoft.CodeAnalysis.BannedApiAnalyzers` enforces that ban at 4.14.0 or later. Version 3.3.4 accepts the namespace entry and reports nothing.

Sprache and Ardalis.SmartEnum are no longer dependencies. The package then has none.

## 8. Order of work

v1 stays in the tree until U7, so each unit merges with a green build. The new code is internal until then.

The checks compare v2 with recorded v1 results. A small program references the published 1.18.0 package, runs a corpus of filters, and writes one JSON file with the tree text, the matching row ids, the SQL, or the exception type, message, and position. The corpus holds every filter in the existing tests plus the ones from the design probes. The two versions cannot load side by side, because both assemblies are named `QueryKit`.

| Unit | Contents | It is done when |
|---|---|---|
| U3 | `Syntax/`, the corpus recorder, and the recorded results | The reader accepts and rejects the same texts as v1, except for the breaks in section 9. Each rejection has a test for its position. Reading a typical filter allocates 0 bytes. 10 minutes of random input gives no exception other than `QueryKitException` |
| U4 | `Generated/`, `QueryKit.Generator/`, the package layout | The generator tests pass for each row of sections 3.2 and 3.7. An unrelated edit leaves every output cached. The package reaches the three consumer apps on both SDKs. An AOT publish has no warnings, and every operator template runs |
| U5 | `Binding/`, `Trees/`, the new operator classes. `ParseFilter`, `ParseSort`, and the `IQueryable` methods switch to v2 | All unit tests pass with no edit to an expected tree text, except for section 9. The PostgreSQL tests pass. The SQL equals the recorded SQL. The query cache tests pass |
| U6 | `Memory/`. The `IEnumerable` methods switch to v2 | The rows and exceptions equal v1's for the whole corpus over random rows, on JIT and in the AOT app. The benchmark reproduces section 6.3 on a quiet machine, and no cell up to 20,000 rows is above 1 |
| U7 | Delete v1's parser and expression code and both dependencies. Targets, README, release notes | The public API equals section 2, checked by `Microsoft.CodeAnalysis.PublicApiAnalyzers`. No file passes 400 lines. The reflection ban is an error. `verify-querykit` passes against the packed 2.0 package |

U3 and U4 touch no common file and can run at the same time. U5 needs both. U6 needs U5 for the binder.

About 29 private nested types in the tests must become `internal` in U5, because of QK001.

**Best alternative: build one operator end to end, then add the rest.** It shows a working filter sooner. It loses because the parser, the generator, and the binder each have a check that needs the whole of that part, and the recorded v1 results give an early signal without it.

## 9. Breaking changes

### Planned before this design

1. Only net10.0 and net11.0 are supported.
2. A bare word on the right side throws `ParsingException`, unless it is one of the values listed at the top (#111).
3. The operator classes do not inherit SmartEnum.
4. `FilterParser.LogicalOperatorParser` is gone.
5. Non-public members do not resolve. Public fields still do (#108).
6. `== null` on a collection property that is declared non-nullable throws `QueryKitParsingException` (#211).
7. `^$*` and `!^$*` with `null` throw `QueryKitParsingException` with the reason `RefusesNull` (#212).
8. A quoted list item keeps the spaces at its ends (#216).
9. A value that does not convert on a `HasConversion<string>` property throws `ParsingException` (#219).
10. The code that copies v1.14.2's exceptions is gone.

### Found necessary by this design

API:

11. `ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` are sealed. `GetExpression`, the constructors, the ordering operators, `When`, and `Then` are gone. The `CaseSensitive...` fields are `readonly`. A failed `FromName` or `FromValue` throws `QueryKitParsingException`.
12. The five public `QueryKit.Expressions` types are gone.
13. `QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths` is gone.

Types that QueryKit can serve:

14. A private, protected, or file-local type cannot be filtered or sorted. It is a compile error.
15. A type that only run-time code names needs `[assembly: QueryKitType(typeof(X))]`. Without it, the call throws `QueryKitMetadataException`.
16. F# and Visual Basic projects need their types registered from a C# project.
17. A path that goes more than one member into a framework type needs the attribute too, unless the next type has a built-in shape.
18. A consumer project needs C# 11 or later. That is the default for both targets.

Errors:

19. A grammar error has a null `InnerException`, and its position is where the text goes wrong.
20. A grammar error is reported before an unknown property or a bad value in the same text.
21. `Count == null` and similar filters throw `ParsingException`, not `ArgumentException`.
22. A filter nested deeply enough to overflow the stack throws `ParsingException`. In v1 it ended the process.

v1 faults that v2 fixes, so results change:

23. A derived property with a number or date body can be compared. v1 threw.
24. A derived property whose lambda contains an inner lambda compares the right parameters.
25. A path through two collections to a collection of values, such as `Kids.Kids.Tags`, works. v1 built a tree that failed when it ran.
26. The configured `SoundsLikeOperator` and `DoesNotSoundLikeOperator` texts work. v1 ignored them.

SQL text:

27. A derived `bool` property loses its `CAST(... AS boolean)`. The rows are the same.

Two costs are not breaks, but users will see them. Under AOT, a member adds about 2.7 KB to the app (200 types with 10 members each added 5.3 MB). And hot reload does not pick up a new property until the app restarts.

## 10. Open question for the user

**Is it acceptable that v2 is up to 2 times slower than v1 for a filter with several cheap clauses over more than about 100,000 in-memory rows?**

- Yes, which is the recommendation. The worst measured case adds 11 ms to a scan of 1,000,000 rows. Below 20,000 rows, v2 wins every case. QueryKit then has one in-memory path, the same on JIT and AOT.
- No. The only other option we found is one late `Compile()` on JIT, which breaks a stated goal. It narrows the gap for some filters and does not close it.

Nothing before U6 depends on the answer.

## 11. Evidence

The probes are throwaway programs in `/private/tmp/qkv2/design`. They are not part of the repository.

| Probe | Question | Result |
|---|---|---|
| `v1facts`, `pos` | What does v1 do at the edges? | The rules in sections 4 and 9 |
| `surface` | What is v1's public API? | 291 members, all in section 2 |
| `eval` to `eval8` | Which in-memory shape is fastest? | Linked steps. Section 6.3 |
| `shape` | Can generated members give v1's trees with no reflection? | 12 filters, 0 differences in text, EF equality, SQL, or rows |
| `shape`, AOT publish | Does it run under AOT? | 0 warnings, 0 differences |
| `kinds` | Can one member type serve numbers, dates, and enums? | Yes. 13 clauses match C#, and `Kind > A` is refused as in v1 |
| `ops` | Do operator templates survive trimming? | 76 of 87 did. With one `DynamicDependency`, all 87 did |
| `flow` | Is discovery fast and complete? | Every reachable type found. 82 ms at most after an edit in 3,000 files |
| `pack`, `packanalyzers` | Does the generator reach transitive consumers? | Yes, by both routes, on both SDKs |
| `sort` | Do typed keys keep v1's order? | 15 of 15, and the same order on AOT |
