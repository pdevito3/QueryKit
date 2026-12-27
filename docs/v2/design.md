# QueryKit v2 design

QueryKit v2 parses the same filter and sort strings as v1.18.0 and gives the same results. It allocates less, uses no reflection, and runs under Native AOT. This document sets the types, the signatures, and the order of work. The consumer API stays the same, except where v1 was wrong or where a member has no use left. Section 9 lists every breaking change.

Four decisions came with the task and are not argued here:

- A source generator supplies all type information. There is no reflection fallback.
- QueryKit keeps no cache of parsed filters.
- An unquoted word on the right side throws `ParsingException`, unless it is a property, `true`, `false`, `null`, a number, a date, a Guid, or an enum name (#111).
- The targets are net10.0 and net11.0.

## 1. The design in one page

```
text -> FilterReader -> SyntaxNode[] -> FilterBinder -> TreeBuilder -> Expression<Func<T, bool>>   (IQueryable)
                                             |      |-> StepBuilder -> Step chain                  (IEnumerable)
                                             |      \-> CompiledBuilder -> compiled code           (a large list, on the JIT)
                                        TypeShape<T>
                                   (from the generator)
```

1. `FilterReader` turns the text into a flat array of small structs. It knows the grammar and the configured names. It knows nothing about `T`.
2. `FilterBinder` resolves names against `TypeShape<T>`, converts values, and applies the rules for allow lists, depth, and ignored clauses.
3. The binder calls one of three builders. `TreeBuilder` makes an expression tree with v1's shape. `StepBuilder` makes a chain of small objects that test rows directly. `CompiledBuilder` uses both for a large list (section 6.3).

Three limits hold whatever we build, so they come first.

**EF Core cannot run a QueryKit filter under Native AOT today.** EF's documentation says that its Native AOT support is experimental, and that [dynamic queries are not supported](https://learn.microsoft.com/en-us/ef/core/performance/nativeaot-and-precompiled-queries#dynamic-queries-are-not-supported). A filter that arrives as text is always a dynamic query. Under AOT, v2 promises parsing, tree building, and in-memory filters and sorts. If EF adds dynamic queries under AOT, v2 should need no change, but nobody can test that today.

**A source generator never sees the output of another source generator.** A QueryKit call in a `.razor` file is such output, and so is a property that `[ObservableProperty]` makes from a field. An analyzer sees everything, so the package has one that compares the final compilation with the generated shapes. It turns each gap into a build error or warning that gives the fix (section 3.7).

**"No `Compile()`" and "never slower at any row count" cannot both hold.** The steps alone are slower than v1 from about 20,000 rows. The user chose to compile the filter of a large list on the JIT. A Native AOT app has no JIT, so it uses only the steps. Section 6.3 has the rule and the numbers. Section 6.6 has the final benchmark. The other times in this document come from the development on a loaded machine, so use them only to compare designs.

## 2. Public API

Every public member of v1.18.0 is in this section. "Same" means the same name, signature, and behavior, apart from the breaks in section 9.

### QueryKit

| v1 member | v2 | Reason |
|---|---|---|
| `QueryKitExtensions.ApplyQueryKit` (2 overloads) | Same | |
| `QueryKitExtensions.ApplyQueryKitFilter` (2 overloads) | Same | The in-memory overload compiles only the filter of a large list |
| `QueryKitExtensions.ApplyQueryKitSort` (2 overloads) | Same | The in-memory overload no longer compiles a tree |
| `FilterParser.ParseFilter<T>` | Same | |
| `FilterParser.LogicalOperatorParser` | Removed | Its type comes from Sprache, and v2 does not use Sprache |
| `SortParser.ParseSort<T>` | Same | |
| `SortParser.SortExpressionInfo<T>` with `Expression`, `IsAscending` | Same | |
| `QueryKitPropertyMappings.Property`, `DerivedProperty`, `CustomOperation` | Same | |
| `QueryKitPropertyMappings.GetPropertyInfo`, `GetPropertyInfoByQueryName`, `GetDerivedPropertyInfoByQueryName`, `GetCustomOperationInfoByQueryName`, `GetPropertyPathByQueryName`, `GetMaxDepthForProperty` | Same | |
| `QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths` | Removed | Obsolete. It was a step of an old parser that rewrote the filter text. The parser stopped using it, and it also rewrites names inside quoted values |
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
| `IQueryKitFilterBehavior` (`ParameterizeFilterValues`, `IgnoredClauseBehavior`, `DateTimeKindForValuesWithoutOffset`) | Same, with one new member | As above. The new member has a default, so a class that implements the interface still compiles. The other two have new defaults (breaks 64 and 65) |
| `IQueryKitParseLimits` (`MaxNestingDepth`, `MaxInputLength`) | Same, with the new member `MaxTerms` | As above. The new member has a default |
| `QueryKitConfiguration` (constructor and all properties) | Same | Consumers subclass it |
| `QueryKitSettings` (all properties, `Property`, `DerivedProperty`, `CustomOperation`, `DefaultMaxNestingDepth`, `DefaultMaxInputLength`) | Same | `DefaultMaxNestingDepth` is 100 (break 36), and `DefaultMaxInputLength` is 5,000 (break 67). `MaxTerms` and `DefaultMaxTerms` are new (break 69) |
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
| `ComparisonOperator`: 24 `CaseSensitive...Operator` fields | Changed to `readonly` | Any code could replace `==` for the whole process, and a parser reads these from many threads |
| `ComparisonOperator`: `GetByOperatorString`, `Operator()`, `IsCountOperator()`, `IsStringComparisonOperator()`, `CaseInsensitive`, `UsesAll`, `CaseSensitiveAppendix`, `AllPrefix` | Same | Custom operations receive an operator and read these |
| `GetExpression` on `ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` | Same | Each forwards to the code in `Trees/` that builds the same clause for a filter. An operand type with no shape throws `QueryKitMetadataException` |
| `LogicalOperator`: `AndOperator`, `OrOperator`, `GetByOperatorString`, `Operator()` | Same | |
| `ArithmeticOperator`: `Symbol`, `Precedence`, `FromSymbol`, `Add`, `Subtract`, `Multiply`, `Divide`, `Modulo` | Same. `FromSymbol` is obsolete (break 68) | |
| The protected constructors of the three classes, and the protected setters of `CaseInsensitive` and `UsesAll` | Removed, and the classes are sealed | Obsolete. No API accepts an operator that a consumer writes. `CustomOperation` is the supported way |
| From SmartEnum: `Name`, `Value`, `List`, `ToString`, `GetHashCode`, equality, `CompareTo`, `<`, `<=`, `>`, `>=`, `FromName`, `TryFromName`, `FromValue`, `TryFromValue`, and conversions to and from `int` | Same | Declared on the operator classes, with the same overloads. A failed lookup throws `QueryKitParsingException`, because `SmartEnumNotFoundException` is a type of the removed package |
| From SmartEnum: `When` and `Then` | Removed | They return types of the removed package. A C# `switch` does their work |

```csharp
public sealed class ComparisonOperator : IEquatable<ComparisonOperator>, IComparable<ComparisonOperator>
{
    public const char CaseSensitiveAppendix = '*';
    public const char AllPrefix = '%';

    public static IReadOnlyCollection<ComparisonOperator> List { get; }
    public string Name { get; }                      // "=="
    public int Value { get; }                        // 0 to 23, unchanged from v1
    public bool CaseInsensitive { get; }
    public bool UsesAll { get; }

    public static readonly ComparisonOperator CaseSensitiveEqualsOperator;   // and 23 more
    public static ComparisonOperator EqualsOperator(bool caseInsensitive = false, bool usesAll = false); // and 23 more

    public static ComparisonOperator GetByOperatorString(string op, bool caseInsensitive = false, bool usesAll = false);
    // Name, plus "*" when case-insensitive. The operators > < >= <= ~~ !~ have no "*" form and return Name.
    public string Operator();
    public bool IsCountOperator();
    public bool IsStringComparisonOperator();
    public Expression GetExpression<T>(Expression left, Expression right, Type? dbContextType, CaseInsensitiveMode caseMode = CaseInsensitiveMode.Lower);
    // FromName, TryFromName, FromValue, TryFromValue, int conversions, CompareTo, and < <= > >=.
    // Equality and order use Value only, as SmartEnum does: "==" equals "==*".
}
```

The factories return shared instances. There are 24 operators and 4 flag combinations, so 96 objects exist per process.

### QueryKit.Expressions

`ArithmeticExpression` (`ToLinqExpression`, `GetExpressionType`), `BinaryArithmeticExpression` (`Left`, `Operator`, `Right`), `GroupedArithmeticExpression` (`Inner`), `LiteralArithmeticExpression` (`Value`, `ValueType`), and `PropertyArithmeticExpression` (`PropertyPath`) are removed as obsolete. They were nodes of the old parser. No public method accepts or returns one, and `ToLinqExpression` finds members by reflection.

### New members

```csharp
namespace QueryKit;

/// Asks the generator for a type that no QueryKit call in the project's own source names.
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
    public static void Register<T>(Func<TypeShape<T>> create);      // adds to earlier shapes of T (section 3.5)
    public static void RegisterSoundsLike<R>(Type context, Expression<Func<string, R>> template, Func<string, R> call);
    public static void AddSource(Action load);                      // runs only when a lookup finds nothing
}

public abstract class TypeShape
{
    public abstract Type Type { get; }
    public MemberShape? Find(ReadOnlySpan<char> name);              // ignores case, declaration order
    public virtual TypeShape? Item => null;                         // the element type of a collection
    internal abstract MemberShape Derived(LambdaExpression lambda); // a member whose getter is the user's lambda
}

public class TypeShape<T>(MemberShape[] members, TextConstructor<T>? fromText = null, ValueReader<T>? read = null) : TypeShape;
public sealed class ValueShape<V, TKind> : TypeShape<V>;            // a value that clauses compare
public sealed class CollectionShape<TCollection, TItem> : TypeShape<TCollection> where TCollection : IEnumerable<TItem>;

// What the binder and both builders can ask of a member. No caller sees the type arguments.
public abstract class MemberShape
{
    public string Name { get; }
    public bool AllowsNull { get; }                      // from the nullable annotation, for #211
    public abstract TypeShape Shape { get; }             // the shape of the member's own type

    internal BoundPath Path { get; }                     // the path of this member alone, kept between filters
    internal abstract Expression On(Expression owner);   // TreeBuilder
    internal abstract Step? Test(in BoundClause clause);  // StepBuilder
    internal abstract SortKey SortKey();                 // in-memory sort
}
```

A `BoundPath` is an object and not a struct, because the copies of such a large struct took much of the time to bind a filter. Each member keeps the path of itself alone, so a name with no `.` allocates nothing. The member makes a new path after a later registration changes the shape of its type.

A filter and a sort read a path through a collection in different ways, as in v1. A filter takes the next name from `Shape.Item`: `Kids.Age` is the age of each kid, and `Tags.Count` is an unknown property. A sort takes the next name from `Shape` itself: `Tags.Count`, `Tags.Capacity`, and `Array.Length` are sort keys, and `Kids.Age` is not recognized. A sort that ends on a collection throws v1's `SortParsingException`, except for `byte[]`. A `CollectionShape` therefore holds the collection type's own members too.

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

`row` is the row object, or the boxed row when `TOwner` is a struct. Only sorts accept struct rows.

`TKind` says which comparisons the value type has, because `int` has `>`, `DateTime` has only `CompareTo` as an interface, and an enum has neither. The generator picks the kind, and the member asks it for a step:

```csharp
public interface IValueKind<V> where V : struct
{
    // null when the type does not have the operator. The binder then throws ParsingException.
    static abstract Step? Step<TMaker>(TMaker maker, ComparisonOperator op) where TMaker : struct, IComparisonMaker<V>;
}
public interface IComparison<V> where V : struct { static abstract bool Is(V left, V right); }
public interface IComparisonMaker<V> where V : struct { Step Make<TComparison>() where TComparison : struct, IComparison<V>; }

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

For a struct row, the getter reads `Unsafe.Unbox<TOwner>(row).Total`. Both calls are safe because the registration fixes the row type. Debug builds of QueryKit's own tests assert the type.

**Best alternative: `MethodInfo` and `PropertyInfo` fields that the generator fills with `typeof(T).GetProperty(...)`.** It loses because the team standard bans `System.Reflection`, and because the trimmer must then be told to keep each member.

### 3.2 What a shape holds

| Need | What the generator emits |
|---|---|
| `HasConversion<string>` | `TextConstructor<T>`: a public `T(string)` constructor as a tree template and as a delegate. A type with no such constructor gets none, and v2 throws v1's error. A type also gets none when C# must look at another constructor that has a type from an assembly that the project does not reference, because the generated `new T(text)` would not compile (CS0012). A type with `required` members gets none either, unless the constructor has `[SetsRequiredMembers]` |
| `HasConversion<TTarget>` for another target | Nothing. The library holds the readers for built-in types. The generator reads `TTarget` from the call when it is an enum |
| Enums | `ValueReader<T>`: `Enum.TryParse<T>`, which is AOT-safe. Matching is case-sensitive, and numbers are accepted |
| `Nullable<T>` | `NullableMember`. `HasValue` and `Value` resolve as members |
| Collections | `CollectionShape` with typed `Any`, `All`, `Count`, and `Contains` templates. `Select` and `SelectMany` come from the member that the path reads next |
| Two collections in one path | `SelectMany` from the outer member. The typed call needs both type arguments, so the generator emits it for each collection whose item type has a collection |
| User-defined operators (`Money + Money`, record `==`) | One operator template and one delegate for each public operator of the type and of its base types. `nint` and `nuint` get none, because C# finds two operators for them. As in v1, a filter can compare two such members and cannot compare one with a value |
| Arithmetic conversions | Nothing. The library has a fixed table from pairs of numeric types to the result type, with v1's ranks |
| `SoundsLike` | `RegisterSoundsLike` for each type that declares a public static `SoundsLike(string)`, in the project or in a referenced assembly. The value of `DbContextType` does not matter, so `db.GetType()` and `typeof(TContext)` work. As in v1, a static method of a base class is not found |
| Derived properties | A shape for the type that the lambda returns, before its conversion to `object`: `x => x.Kids.Count > 1 ? Size.Large : Size.Small` gives `Size`, and `x => x.Kids.Where(...)` gives a `CollectionShape<IEnumerable<Kid>, Kid>`. The lambda is the template (section 5.4) |
| Custom operations | Nothing for the operation. `TModel` is discovered like any other type |

Members follow v1's order: declared members first, then inherited ones, and properties before fields. Lookup ignores case, and the first match wins. Indexers, static members, non-public members, and properties with a private getter are skipped. So are members whose type is part of `System.Reflection`, and members whose type is an interface with a static abstract member that has no body, because C# refuses it as a type argument. Section 3.7 says which of these the analyzer reports.

The library has built-in shapes for `string`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, and the numeric types.

The generated code sits in a class with `[Obsolete]`, below a `#pragma warning disable` with no codes. Obsolete code can read a member with `[Obsolete(error: true)]`, and the pragma covers a custom `DiagnosticId` and `[Experimental]`. The code compiles with warnings as errors.

`QueryKitMetadata` has one static generic slot per type, so a lookup is a field read. Two lookups start from a `System.Type` and use a dictionary: the type that a derived property returns, and the type in `DbContextType`.

### 3.3 How types are discovered

The generator starts at the QueryKit calls that name a type: `ApplyQueryKit`, `ApplyQueryKitFilter`, `ApplyQueryKitSort`, `ParseFilter`, `ParseSort`, `Property`, `DerivedProperty`, and `CustomOperation`. If the type argument is a concrete type, it is a root. If the type argument is a type parameter, the method or type that declares it becomes a **carrier**, and the generator looks at each use of the carrier in turn.

```csharp
public static Page<T> Search<T>(this IQueryable<T> rows, string filter) => ...ApplyQueryKitFilter(filter)...; // carrier
db.Orders.Search(text);                                                                                       // root: Order
```

The set of names to look for grows until nothing new is found. Interface implementations and overrides carry through to the interface or base method. A type parameter of a C# 14 `extension` block makes a carrier of each method and property in the block, and of the static method that the compiler makes for it. The rule over-approximates on purpose: `IHandler<ListQuery<T>, Page<T>>` marks `T`. A use of `Page<T>` alone is a weak sign that a filter gets the type, so its reports are information (section 3.7).

A carrier is often an interface of another project. `Application` declares `IRepository<T>` and has `GetOrders(IRepository<Order> orders)`, `Infrastructure` implements the interface with `ApplyQueryKitFilter`, and `Web` references both. No source that the generator reads names `Order`. So for a carrier that is a generic type of a referenced assembly, the generator also reads the signatures in the metadata: base types, interfaces, constraints, fields, method parameters, and return types. Only an assembly that references the assembly of the carrier can name it, so only those are read, once each. An edit in the project keeps the symbols of its references, and the result with them.

Metadata does not show method bodies, and the compiler does not load private and internal members. When no use of such a carrier is in sight, an app gets the information QK013. A library does not, because its callers can have the use. The generator knows where a pattern comes from, so one use that it found is enough for no report.

Each lambda that a QueryKit call or a carrier takes as `Expression<Func<T, object>>` can be a derived property. The type that it returns is a root. The generator follows the argument for at most three steps: through a variable that no code assigns again, a property, a method that is not virtual, each branch of a condition, and the list of a `foreach`. When this does not end at a lambda, the generator takes each lambda of the project that has the same row type and is not an argument of a LINQ method such as `Where`. At worst, that gives a shape that no filter needs. When the argument comes from another assembly, or the project has no such lambda, the analyzer reports QK012. A generic method that passes its own parameter on gives no report, because each caller has the lambda. The generator also reads a call that a class such as `PersonMap : Map<Person>` makes to a method of `Map<T>` with a lambda.

A library exports its carriers, so an app that calls `Search<Order>` gets a shape for `Order`:

```csharp
[assembly: QueryKitCarrier("M:Lib.Ext.Search``1(System.Linq.IQueryable{``0},System.String)#0")]
```

For an extension block, the exported id is the id of the static method.

An assembly with `InternalsVisibleTo` also exports its internal carriers, so that its friends get the same.

To find `SoundsLike` in assemblies built without the generator, it reads the method names of each reference once. For 168 references (66 MB) that took 5 ms.

A library built with the generator that has no carrier exports an empty marker. A referenced assembly that uses QueryKit but has no marker was built without the generator. The generator treats each of its public type parameters as a carrier. That does not show which types the assembly filters itself, so the analyzer reports QK014.

From each root, the generator walks public members to find the types a path can reach. Three rules bound the walk:

- A type from the consumer's code or a third-party package is walked fully.
- A framework type is described, but the types of its members are not, unless they are an enum or have a built-in shape. `Uri.Host` and `Uri.HostNameType` work. `Uri.Host.Length` works because `string` is built in. The type arguments of a framework type follow their own rule, so `Dictionary<string, Order>` reaches `Order`.
- A generic type can nest five levels deeper than the root does. A type written in the source is served at any depth. The limit only ends a type that grows, such as `class Grow<T> { Grow<Grow<T>> Next; }`. The analyzer reports QK003.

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

The generator has three tracked steps in code: Plan (index and discover), Type, and Registration.

The `flow/` probe ran this on 3,000 files. An unrelated edit took 66 to 82 ms, and all 301 outputs came from the cache. The first run bound 300 calls in 0.26 to 0.44 s. A scan that binds every generic call bound 60,600 in 5.6 to 24 s. The machine was busy, so read these as orders of magnitude. That probe did not have the rules for extension blocks and derived-property lambdas, so U4 measures again.

The search for lambdas (section 3.3) must not bind each lambda of the project. With 3,000 files that made an edit about 100 times slower. The name index therefore keeps, for each lambda, the members that it reads from its parameter, and only a lambda whose row type has all of them is bound. The table compares the generator before and after the search for signatures and lambdas, with interleaved runs on a project of 3,000 files. The second row has 3,000 services in a referenced project. The number of services does not change the time of an edit, because their assembly is read once:

| Project | Median time of an edit, after / before |
|---|---|
| No interface of another project, all lambdas in the calls | 1.00 (0.98 to 1.01) |
| 300 entities that only signatures of a reference name | 0.88 (0.85 to 0.90). Before, the project named each entity with `QueryKitType`, to get the same output |
| A derived property that gets its lambda from a method | 1.25 (1.24 to 1.28). Before, the type was missing |

**Best alternative: `CreateSyntaxProvider` with a predicate on method names.** It is the standard shape. It loses because the carrier names are not known until discovery runs, so the predicate would have to accept every generic call.

### 3.5 Shapes from more than one assembly

Two libraries can be built against different versions of one entity assembly. Their shapes then differ, and only one version of the entity runs. The members of a type are the union of all registered shapes:

- The shape with the most members gives the order. The others add the members that it lacks.
- A member that the loaded version no longer has is left out. Its template throws `MissingMemberException` on first use, and the shape then treats the name as unknown. If the type of the member changed, the shape whose template works serves it.

Each slot holds an immutable array of factories. `Register` swaps in a longer array with `Interlocked.CompareExchange`, and the merged shape belongs to that array. A registration in any order, on any thread, therefore never leaves a stale shape. Registration builds nothing.

`[ModuleInitializer]` runs before any other code in the module, except the module initializers of the project itself. A call in the project's own source sits in the assembly that generated the shape, so the shape is registered in time. A project that filters in a module initializer of its own must first call `QueryKit.Generated.<AssemblyName>Shapes.Load()`.

A shape can also come from a referenced assembly, for example when a shared project holds the `QueryKitType` attributes. .NET runs that assembly's initializer only when some of its code runs. For this reason each generated assembly has a public class, `QueryKit.Generated.<AssemblyName>Shapes`, with one method, `Load()`. In the class name, `_` replaces each character that C# does not allow. The static constructor of that class passes the `Load` of each reference to `AddSource`, and then registers the shapes. QueryKit calls every source when a lookup of a type, a member, or a `SoundsLike` method finds nothing, and then looks again. A source that has finished does nothing. A source that another thread still runs makes the lookup wait. For this reason no flag says that a source is loaded. Native AOT runs every initializer at startup.

If no shape exists, `ApplyQueryKitFilter<T>` throws:

```
QueryKitMetadataException: QueryKit has no metadata for 'Shop.Order'. The source generator did not find a
QueryKit call that names this type. Add [assembly: QueryKit.QueryKitType(typeof(Shop.Order))].
```

### 3.6 Packaging

The generator DLL ships in `analyzers/dotnet/cs/` of the `QueryKit` package. The probe built a package and three apps with SDK 10.0.405 and 11.0.101. The generator ran in all three: the app that references the package, the app that references a project that references it, and the app that references a package that depends on it.

That third result needs care. `ExcludeAssets="analyzers"` on the reference does not stop the generator either. NuGet writes `exclude="Build,Analyzers"` for a dependency by default, so a reader would expect the generator not to flow. It flowed in both SDKs we tried. U7 therefore keeps this test in CI for each supported SDK.

**Best alternative: `buildTransitive/QueryKit.targets` with an explicit `<Analyzer Include>`.** It also reached all three apps, and it does not depend on NuGet's rules. It loses for now because it is a custom path that tools do not expect. It is the fallback if the CI test ever fails. Shipping both would run the generator twice.

The generator targets netstandard2.0 with Roslyn 5.0, the version in the .NET 10 SDK.

### 3.7 Diagnostics

The analyzer runs the same discovery as the generator, at the end of the compilation, when the output of every generator is there. Generated code carries `[assembly: QueryKitShape("Shop.Order", "Id,Total")]` for each shape. These are texts, so they keep nothing alive in a trimmed app. The analyzer reads them from the project and from each referenced assembly, so a shape that a reference registers gives no false report.

A warning is certain: a filter gets the type, and no shape serves it. A correct app must build with warnings as errors, so each case that can be correct is information. The exception at run time then names the line to add. `dotnet build` does not print information. To see it, set the level in a `.globalconfig` file, for example `dotnet_diagnostic.QK012.severity = warning`. An `.editorconfig` file has no effect on a report that has no place in the source, such as QK013.

| Id | Severity | Reported when |
|---|---|---|
| QK001 | Error | A QueryKit call names a type that is, or is nested in, a `private`, `protected`, or `file` type. Generated code cannot name it. For a type in an assembly that has only an extern alias, the message says to add the alias `global` |
| QK002 | Warning | `HasConversion<string>` is used for a type with no public `T(string)` constructor and no built-in reader, or with another constructor that names a type from an assembly that the project does not reference. Comparing it with a value throws. Comparing it with `null` works, so this is not an error |
| QK003 | Warning | A generic type nests more than five levels deeper than its root. Deeper paths throw at run time |
| QK004 | Info | A member is skipped, and the reason is clear from its declaration: a pointer, a ref struct, a `ref` return, or a private getter (break 5) |
| QK005 | Warning | A type with a public static `SoundsLike(string)` is private or generic, or the method returns a type that generated code cannot name. For a generic type, the fix is `QueryKitType` with the closed type. It is information when C# must know a type from an assembly that the project does not reference, because the app may not use the method |
| QK006 | Error | The project's C# language version is below 11, which static abstract members need |
| QK007 | Error | A QueryKit call names a type that has no shape, because the call is in the output of another generator. The message gives the line to add: `[assembly: QueryKit.QueryKitType(typeof(global::Shop.Order))]` |
| QK008 | Warning | As QK007, but a carrier names the type, so the type may never be filtered. When a library's own carrier is in generated code (a component with `@typeparam`), the message gives the `QueryKitCarrier` line. It is also reported when a library filters a type of its own that this project cannot name, such as an internal `Row<T>`, when a signature of a reference names such a type, and when a public generic method of a library filters an anonymous type. It is information when the code names only a part of the interface that the filter implements, such as `Page<T>` |
| QK009 | Warning | A type has a member that its shape lacks, because another generator makes the member. The fix is to declare the member in the project's own code, as in `[ObservableProperty] public partial int Size { get; set; }`, or to move the type to a referenced project |
| QK010 | Warning | A carrier names a private type, or a derived property returns one. If the type reaches a QueryKit call, the call throws. It is information in the same case as QK008 |
| QK011 | Warning | A filter in 1.18.0 could find a member, and the shape lacks it, because generated code cannot name the type of the member or its item type: the type is private, reflection, in two assemblies, or in an assembly that the project does not reference. The same is true when the type has a base type, an interface, or a constraint in such an assembly, and C# must know it to compile the generated code. A missing base type gives the same report for the members that a type inherits. The message has the fix |
| QK012 | Info | The analyzer cannot see the type that a derived property returns, or the rows are `dynamic`. The type can be one that needs no shape, such as `bool` |
| QK013 | Info | In an app: a filter of a referenced assembly implements a generic interface or base type of another project, and no use of it is in sight. A `QueryKitType` that fits the filter ends the report |
| QK014 | Warning | A referenced assembly uses QueryKit and was built without the generator, so nothing says which types it filters |

A type that a referenced shape already has gives no second report about its members. Members that a .NET type declares give no report, so an entity with a `Uri`, a `Type`, or a `Stream` builds with no warning.

The analyzer cannot see everything. These cases have no report. The filter throws, and for a type without metadata the message has the line to add:

- A type that only `MakeGenericMethod` or `MakeGenericType` picks (break 15).
- A path that goes two members into a .NET type (break 19), or into a member that `System.Type` gets from a reflection type, such as `Handler.Name` (break 33).
- A type that only a method body of another project gives to `IRepository<T>`, when another use of `IRepository<T>` is in sight (break 52). It does not matter if that project uses QueryKit.
- As above, when a package names an interface that a later version of its assembly forwards to another assembly. The generator does not read the signatures of that package.
- A derived property whose lambda run-time code builds, or that the generator cannot follow in three steps, when the project has another lambda with the same row type. An example is a list of the project that holds a lambda of another assembly.
- A lambda that a caller in another project gives to a method that is not generic, such as `Add(Expression<Func<Order, object>> rule)`. The build of the library can report QK012.
- `dynamic` rows that a generic method of the project gets.
- A generic method that calls itself with a larger type, such as `Walk<T>` with a call of `Walk<List<T>>`. The generator follows eight levels.
- Arithmetic or a comparison with an operator of a type of the app. When C# must read a type of an assembly without a reference to choose the operator, the generator leaves the operator out (break 53). The filter throws a `ParsingException` that does not name the assembly.
- A filter in an app that does not see QueryKit. This occurs when a library references the package with `PrivateAssets="compile"`. The generator does not run in the app, so the app needs its own reference to the package.

Two cases have no `QueryKitType` line that helps, so QK007 gives another fix. A call in a `.razor` file that filters an anonymous type must move to a `.cs` file. A type that another generator declares must move to a referenced project.

An open type parameter of the project that no caller closes gets no diagnostic. In a library it is normal, and the exported carrier covers it.

Generated code cannot name an anonymous type, but v1 filters lists of them. C# gives two anonymous objects one type when they are in the same assembly and have the same property names, types, and order. The generator therefore registers the shape from an example, `Register(new { Age = default(int) }, ...)`, and reads its members through delegates.

### 3.8 F# and Visual Basic

C# generators do not run in these languages. The route that works has three parts:

1. The filterable types are in a library project, not in the app project.
2. A C# project references that library and holds one `QueryKitType` attribute for each type. The list also needs each type that has a `SoundsLike` method, and each enum or collection type that only a derived property returns.
3. The app calls one method of the C# project before its first filter, for example the generated `QueryKit.Generated.ShopRegistrationShapes.Load()`.

Any static method in the C# project is enough, even an empty one, because the first call into a module runs its initializer. With no call, .NET never runs the initializer, and the first filter throws `QueryKitMetadataException`.

## 4. Lexer, parser, and syntax nodes

### 4.1 Data shapes

```csharp
internal enum NodeKind : byte
{
    And, Or,                                            // First and Next link the operands
    Compare,                                            // First is the left side, Operator the operator, and the Next of First is the right side
    PropertyList,                                       // First is the first name
    Name, List, Text, Bare, Number, Date, Time, Guid, Null,
    Add, Subtract, Multiply, Divide, Modulo
}

internal readonly struct TextSpan(int start, int length);

internal struct SyntaxNode                              // 20 bytes
{
    public NodeKind Kind;
    public byte Operator;                               // ComparisonOperator.Value
    public NodeFlags Flags;                             // CaseInsensitive, UsesAll, AtPrefix, Descending
    public TextSpan Text;
    public int First;                                   // index of the first child, or -1
    public int Next;                                    // index of the next sibling, or -1
}

internal struct SyntaxBuffer : IDisposable              // rents from ArrayPool, returned in Dispose
{
    public int Add(SyntaxNode node);
    public readonly ref SyntaxNode this[int index] { get; }
}

internal ref struct FilterLexer(ReadOnlySpan<char> text, NameTable names)
{
    // One method for each kind of token: TryName, TryPath, TryComparisonOperator, TryValue, and more.
    // The reader asks for the kind that it needs, because `-5` is a value in one place and a subtraction in another.
}

internal ref struct FilterReader
{
    public static int Read(ReadOnlySpan<char> text, IQueryKitConfiguration config, ref SyntaxBuffer nodes); // returns the root
}
```

A chain `a && b && c` is one `And` node with three operands. The reader handles it in a loop, and so do both builders. A flat chain of any length uses constant stack. A long sum is a deep tree that leans to the left, so the binder must not recurse on the left operand.

`NameTable` is a `readonly struct` that reads the operator texts and query names from the configuration at each parse. The configuration is mutable, and consumers do change it, so nothing is kept between parses. When an operator text is the default one, a reference comparison skips the alias search.

### 4.2 One read serves both outputs

The reader is not generic and does not know the output. The binder walks the nodes once and calls a builder:

```csharp
internal interface IFilterBuilder<TClause>
{
    TClause Compare(in BoundComparison comparison);
    TClause CompareArithmetic(ComparisonOperator op, List<BoundTerm> terms, Type? dbContextType);
    TClause CustomOperation(QueryKitPropertyInfo operation, ComparisonOperator op, object? value);
    TClause Ignored();                                  // a clause on a property that cannot be filtered
    TClause True();                                     // a clause that matches every row
    TClause Join(bool and, TClause left, TClause right);
}

internal readonly struct TreeBuilder : IFilterBuilder<Expression>;
internal readonly struct StepBuilder : IFilterBuilder<StepRange>;
```

A name, a value, and an error therefore mean the same thing in a database query and in memory.

**Best alternative: one generic pass with no node array**, as in the first spike. It saves one pooled array. It loses for two reasons. The parser would exist once per output type, and a grammar test would need a `TypeShape`. With nodes, the grammar is testable with a string and nothing else.

An opening parenthesis can start a group, an arithmetic expression, or a property list. v1 tries each and backtracks. v2 decides with one forward scan to the matching parenthesis. The scan reads query names in the same way as the lexer, because a query name can contain commas, spaces, and parentheses. The first rule that fits decides:

1. The parenthesis holds only names, one or more, and an operator follows it. It is a property list. `(Title) == "a"` is a list of one name.
2. It holds a comparison operator. It is a group.
3. Otherwise it is arithmetic, and it needs an arithmetic operator at its own level. `((Age) + 1) > 6` and `((Age + 1)) > 6` are valid. `(5) < Age` is an error, as in v1.

Whitespace before or inside the parenthesis changes nothing.

One scan classifies every parenthesis nested inside, so the cost stays linear. There is one exception: a configuration that uses arithmetic signs as the text of both a comparison and a logical operator, such as `-` and `+`. Its cost is quadratic, and `MaxInputLength` limits it.

### 4.3 Grammar rules

- Query names match first, longest first, and ignore case. A query name can contain any character.
- An operator alias needs whitespace or the end of the text after it. The default operator texts stay valid beside aliases. When two operators have the same alias, the operator with the lower `Value` wins.
- `*` after an operator ignores case, and `%` before it means "all".
- `"..."` has no escapes. A raw string has three or more quotes and loses one space at each end when both ends have one.
- `@` before a value stays part of the value. `@` before a list or before a path with a `.` is an error, as in v1.
- Only the exact word `null` is null, also as an item of a list. `nullable` and `new` are bare words, as any other word.
- Whitespace can stand at each side of a list item, also after `[` and before `]`.
- Arithmetic has no path through a collection. `(Age + 1) == Kids.Age` throws `ParsingException`, also with `AllowUnknownProperties`, because `Kids.Age` is known.
- Arithmetic needs parentheses. `*`, `/`, and `%` bind tighter than `+` and `-`.
- A property list joins with "or" for a positive operator and with "and" for a negative one. Its right side is always a value, never a property.
- Quotes mean a value. Beside arithmetic, `"Rating"` is a text and never the property `Rating`. A quoted number is still a number.
- In a sort, `-` means descending. A word after the name must be `asc` or `desc`, and it does not change the order.
- The in operators also read a quoted `"[a, b]"` as a list.

These rules differ from v1 in breaks 2, 8, 29, 37 to 41, 45, 46, 48, and 49. The bare-word check runs in the binder, because an enum name is valid only for an enum property.

### 4.4 Errors and positions

- A grammar error is a `ParsingException` with `Line` and `Column` at the first character that cannot continue the filter. The end of the text counts as length + 1.
- v1 pointed at the end of the last complete clause, because Sprache backtracks. `Title == "a" && Count` reported column 14 in v1. It reports column 22 in v2.
- `InnerException` was a Sprache type. It is null in v2.
- A grammar error anywhere in the text wins over an unknown property or a bad value, because reading finishes before binding starts.
- A value error keeps v1's message, `Value`, `PropertyName`, and `TargetType`. `Line` and `Column` stay null for it, because v1 documents them as set only for a syntax failure.
- For any text, `ParseFilter` and `ParseSort` throw only types that derive from `QueryKitException`. v1 leaked `System.ArgumentException` when an operator, a type, and a value do not fit together: `Age > null` on a non-nullable `int`, `Rating @= 5` on an `int?`, `Name @= ["a"]`, and `Age ~~ 9`. v2 throws `ParsingException`, as v1 did for `Price @= 10` on a non-nullable `decimal`.
- The binder runs the constructor of a `HasConversion<string>` type once. When the constructor throws, the filter throws `ParsingException`, with that exception as `InnerException`. v1 threw it when rows were read.

### 4.5 Limits

`MaxInputLength` is checked before the first character is read. `MaxNestingDepth` counts every kind of parenthesis, as in v1, in a field of the reader. `MaxInputLength` is 5,000 by default (break 67). `MaxNestingDepth` is 100 by default (break 36). `MaxTerms` is 100 by default (break 69).

With no limit on the depth, a deep filter can overflow the stack, which ends the process. The reader, the binder, and both builders call `RuntimeHelpers.TryEnsureSufficientExecutionStack` at each group, and throw `ParsingException` when it returns false. For rows in memory, a long path and a long sum are also a deep chain of calls. Section 6.1 describes their guard.

That check protects QueryKit's own code only. EF Core walks the finished tree with its own recursion, and so does `Compile()` behind `AsQueryable()`. Both overflow at a depth that QueryKit can still build. `MaxNestingDepth` is the protection against nested groups in a database query. `MaxTerms` is the protection against a long chain and a long path.

The default is 100 because it is below each limit of EF Core that we measured on a stack of 512 KB or more. With one clause at each level, EF Core still worked at these depths in a new process, in 5 filter shapes with EF Core 10 and Npgsql:

| Stack | macOS arm64 | Linux arm64 and x64 |
|---|---|---|
| 1 MB | 718 | 703 |
| 512 KB | 351 to 359 | 338 to 345 |
| 256 KB | 171 to 179 | 156 to 159 |

These values are not the worst case. In 6 of 60 runs of all integration tests in Debug on net10.0, EF Core overflowed on a 256 KB stack at 100 levels. Two of these runs kept the full stack, with 97 levels on it. A measurement of one query in a process never showed this, also after 2,000 queries or beside other queries. The probable cause is the JIT, which can give `VisitBinary` a larger frame after it optimizes the method. A level then needs about 2.6 KB in place of 1.5 KB. With 180 levels on 512 KB, 30 of 30 such runs passed. So plan with half of the values in the table, and set a limit below 100 for a stack of 256 KB.

The depth does not limit the number of clauses. A long chain of `&&` or `||`, a sum, and a property list are also deep trees for EF Core, and EF Core nests a join for each step of a path. 1.18.0 has the same fault. So `MaxTerms` is one count for the whole text. It counts each name of each path, on both sides of a comparison, and each operand of arithmetic. It does not count the values in a list, because lists of 5,000 values passed on a stack of 256 KB. The reader counts while it reads, and compares the count with the limit before the binder gets the nodes. So a grammar error is still reported first, and the message has the count of the whole filter. The reader knows no types, so a word on the right side counts as a name, unless it is `true` or `false`.

The default is 100. A clause uses about 1.4 to 2.5 KB of stack in EF Core, and a step of a path uses about 5 KB. On 1 MB, the lowest failure was a little over 400 clauses. For the steps of one path, it was 184 to 212 in a new process. It was 162 in the worst case: a path through a collection on net11.0, with SQL Server, TPT, and `Include`, after about 100 other queries, while the JIT still optimizes EF Core. So the default uses at most about 62% of the stack in these tests, all on macOS arm64. On 512 KB, 100 ordinary clauses pass, but path steps can overflow the stack from 84. On 256 KB, they can from 38. The README tells an app with small stacks to set a lower limit.

### 4.6 Culture

Numbers, dates, names, and operator aliases use the invariant culture. Three v1 rules look odd and are kept, because they decide results:

- `TimeSpan` parses with the current culture.
- Case-insensitive text uses `ToLower()` or `ToUpper()` with the current culture.
- The prefix and suffix operators (`_=`, `!_=`, `_-=`, `!_-=`, and their `*` forms) call `StartsWith(string)` and `EndsWith(string)`, which follow the current culture. In Czech, `ch` is one letter, so `chata` does not start with `c`. The operators `==` and `@=` compare ordinally.

A `DateTime` with no offset gets the kind that `DateTimeKindForValuesWithoutOffset` sets, and UTC by default (break 66). A single value, a quoted value, and a value in a list use the same rule.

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
| `Tags @= "a"` | `x.Tags.Any(z => (z != null) AndAlso z.Contains("a"))`, and `Not(...)` around `Any` for `!@=` |
| Guid with a text operator | `x.Id.ToString().Contains("a")` |
| Guids in a collection | `x.Kids.Select(y => y.Id).Any(z => z == ...)`. Only a text operator adds `ToString()` |
| `Tags !^^ Author.Tags` | `(x.Tags == null) OrElse ((x.Author.Tags == null) OrElse Not(x.Tags.Any(z => x.Author.Tags.Contains(z))))` |
| `Age ^^ [1, 2]` | `Constant(InListValues<int>).Contains(x.Age)` |
| `adult ^^ [true, false]`, with the derived property `x.Age > 17` | `((x.Age > 17) == True) OrElse ((x.Age > 17) == False)` |
| `HasConversion<string>` | `x.Email == new Email("a")` |
| `^^` and SoundsLike, custom operations, property lists | As v1, checked by the recorded corpus (section 8) |
| An ignored clause | No clause, or `True` for the filter if no clause remains. `True == True` with `ReplaceWithTrue` |

The table shows the values as constants (`ParameterizeFilterValues = false`). Unit tests in v1 pin these texts. U5 ran all of them without edits to the expected text. Break 44 then changed the 11 texts that have a text test in a collection.

One node differs without an effect. `x.Id.ToString()` calls `object.ToString` in the tree, because a compiled lambda does so for a `Guid`. v1 looked up `Guid.ToString`. The text, the rows, and the SQL are the same.

### 5.2 Values and the query cache

With `ParameterizeFilterValues`, a value is `Field(Constant(FilterValue<V>), "Value")`. EF turns it into a SQL parameter, so filters that differ only in values share one cache entry.

`InListValues<V>` compares by content, so two equal lists hit the same cache entry in constant mode. `DateTime` compares by ticks and kind, and `DateTimeOffset` by ticks and offset. Both types move to v2 unchanged. `null` stays a constant in both modes, because EF writes `IS NULL` for it.

### 5.3 Operators in trees

`Expression.GreaterThan(left, right)` finds a `decimal` operator by reflection. After trimming, it throws `The binary operator GreaterThan is not defined for the types 'System.Decimal'`. The publish gave no warning. The library therefore builds each operator from a compiled template and passes `template.Method` to `Expression.MakeBinary`.

Templates alone were not enough: 11 of 87 still failed, all for `decimal`. One `[DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(decimal))]` on the template class fixed all 11. The lambda of a derived property or a custom operation calls `Expression.GreaterThan` itself, before QueryKit gets it, and fails in the same way. The same attribute on `DerivedProperty` and `CustomOperation` keeps the operators for those lambdas, and an app that calls neither does not pay for it. An AOT test covers each operator and type pair, because the compiler gives no warning for this fault.

An operator that the app declares also comes from its shape. The shape of a class has the operators of the class and then the ones of its base classes, because C# uses those too. `BinaryTrees.UserOperator` picks the one that fits the two types best, for the tree and for rows in memory. `Expression.MakeBinary` does not look at a base class, so v1 compared two `Address` values by reference when only the base class `Place` declares `==` (break 61).

### 5.4 Derived properties and custom operations

The user's lambda is already a tree, so v2 puts it into the filter with its parameter replaced. Two things change:

- `DerivedProperty` takes `Expression<Func<T, object>>`, so a number or date body arrives as `Convert(body, object)`. v1 compared the boxed value, and `doubled == 4` threw `ParsingException`. v2 removes the outer `Convert`, looks up the shape of the real type, and compares that type.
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
    internal Step? Yes, No;                     // null means the result is known
    public abstract bool Test(object? row);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private protected bool Go(bool result, object? row)
    {
        if (result) { var yes = Yes; return yes is null || yes.Test(row); }
        var no = No;
        return no is not null && no.Test(row);
    }
}

internal interface ITest<V> { bool Is(V value); }            // ComparisonTest, ListTest, TextTest, ...

internal sealed class ValueStep<V, TGet, TTest>(TTest test) : Step
    where V : struct where TGet : struct, IValueGet<V> where TTest : struct, ITest<V>
{
    public override bool Test(object? row) => Go(test.Is(TGet.Get(row!)), row);
}
```

The other steps are `NullableStep`, `TextStep`, `PathStep` (an object on the way), `InnerStep` (a member of a struct), `ItemsStep` (any and all), `NotStep`, `PairStep` (property against property, arithmetic, and count), and the steps for a user's lambda (section 6.4).

For `a && b || c`, the links are `a.Yes = b`, `a.No = c`, `b.No = c`. The JIT turns the last call into a jump, which the disassembly confirmed. AOT compiles the same code, but nothing guarantees the jump there or in debug builds. `StepBuilder` therefore cuts a chain after 32 steps and puts a loop over the parts, so a long filter cannot overflow the stack.

A deep filter puts loops inside loops. The thread that reads the rows can have a smaller stack than the thread that built the filter, so each loop calls `RuntimeHelpers.EnsureSufficientExecutionStack`. It throws `InsufficientExecutionStackException`, and the process continues.

A path and an arithmetic expression are also chains: each `PathStep` calls the next step, and each operand reads the operands inside it. `StackGuard` protects them in two ways:

- While QueryKit builds the filter or the sort, it uses as much stack as the chain needs for a row. When the thread does not have that much, it throws `ParsingException`.
- After each 32 levels, `GuardedStep` or `GuardedOperand` calls `EnsureSufficientExecutionStack`, for a thread with a smaller stack. A shorter chain has no guard, so it costs nothing for each row.

LINQ calls from each key of a sort to the next one. QueryKit cannot put a guard there, so it only checks the number of keys while it builds the sort.

The extension method hands the first step to LINQ:

```csharp
return source.Where(RowFilter.Create<TEntity>(filter, config, compile: RowFilter.IsLarge(source)));
```

`Step.Test` takes an `object`, so it is a valid `Func<TEntity, bool>` for a class, and `ApplyQueryKitFilter` requires a class. LINQ keeps its fast paths for `ToList`, `Count`, and arrays. The filter stays lazy, keeps its order, and throws at the same moment as v1.

### 6.2 Null rules

A filter over rows in memory gives the rows that PostgreSQL gives for the same data through EF Core. `NullOnThePathTests` in the integration tests runs each kind of clause on both.

- A null on the path makes the value null, also when the type of the member cannot be null. This is true for a null object, a null item, and an empty nullable before `.Value`. The clause then follows the rules for a null value.
- `HasValue` of a null is false.
- A null collection has no items, so "any" is false and "all" is true. The count of a null collection of entities is 0. The count of a null list of numbers, texts, or other plain values is null, as the length of a null array column is.
- Nothing is in a null list: `Name ^^ Tags` is false, and `Name !^^ Tags` is true.
- A null compares as a null nullable does in C#: false for `<` and `>`, true for `!=` with a value, and equal to another null.
- Text operators treat a null text as "does not contain", so a negative one is true for it. The rule is the same for a member and for an item of a collection. A tree tests an item with `z != null`, so a database gives the same rows.

v1 threw for a null on the path and for a null collection (break 51), and for a null text in a collection (break 44). A null in the list of rows itself still throws `NullReferenceException`, because it is not a value of a row.

**The tree still throws.** A database needs the short tree, so `ParseFilter` and an `IQueryable` have no check for a null on the path. A list with `AsQueryable()` runs that tree, so a null on the path throws there.

**Where memory and PostgreSQL differ.** EF Core reads the text of a `Guid` as `COALESCE(key::text, '')`. A null `Guid` on a path is then an empty text, so `Author.Key @= ""` matches a row with no author, and `Author.Key @= Editor.Key` matches when `Editor` is null. In memory, a null text does not contain any text. `Books == null` is false for each row in SQL, because a table has no null collection of entities. In memory, it finds a null list. Npgsql compares two arrays with `&&` or `<@`, and these never match a null item. So a null item in both `Tags` and `Author.Tags` is a match in memory and not in PostgreSQL. A tree that finds it would read each item of both arrays, and an index on the array would not help.

**Two arrays in a tree.** `&&` and `<@` give null for a null array, and a list in a parameter is an array too. So the tree of `!^^`, `%^^`, and `%!^^` on a member checks for null first: `x.Tags == null OrElse Not(x.Tags.Any(...))`. EF Core removes the check for a column that cannot be null. A list in constants needs no check, because its SQL reads each item.

**Unsigned numbers.** C# has no operator for an `int` and a `uint`, and v1 converted the negative number, so -1 became 4294967295. In memory, `NumberTypes` now picks a type that holds both sides, and unsigned arithmetic uses the type of the column in PostgreSQL: `int`, `long`, or `decimal` for a `ulong`. So a `ulong` divided by a number can have a fraction, as `numeric` has. The rules for a `ulong` (`NumberKind`, `UnsignedArithmetic`) make sure that no filter throws where v1 gave rows. The decimal that a `ulong` and another whole number give counts as a `ulong`, so beside a `float` or a `double` it takes that type, and beside a `BigInteger` it becomes one. Arithmetic with a `ulong` does not overflow: a result outside about 7.9e28 becomes the largest or the smallest `decimal`. A comparison of such a result with a larger `double` or `BigInteger` can be wrong. v1 kept only the last 64 bits. The product of two `uint` values above 9.2e18 does not fit in a `long`, and is wrong as in v1. The tree keeps the types of v1, because another type adds a cast to the SQL of a plain column. A list with `AsQueryable()` runs that tree, so it keeps the fault of v1. Only a negative number in the text of the filter changes the tree: it is a `long` or a `decimal` when the arithmetic has an unsigned member, and a `double` when it has a `ulong` and also a `double`. A difference of two whole numbers in the text, such as `1 - 5`, becomes one number before that. A longer calculation in the text, such as `1 + 1 - 5`, does not, so its SQL still has the fault of v1. In v1, the SQL of `(UInt + -1) > 0` had 4294967295. A signed and an unsigned column of one size compare with a cast to the signed type, as in v1, so PostgreSQL throws for a value above that type, and memory gives the row.

v2 also keeps the exceptions that v1 throws while rows are read: `OverflowException` and `DivideByZeroException` from arithmetic, `InvalidOperationException` from a sort on a type that has no order, and anything that a user's own lambda throws.

`float` and `double` use the C# operators, so NaN behaves as it did. `DateTime`, `Guid`, and similar types do not implement the generic operator interfaces, so the `Ordered` kind uses `IComparable<V>` and `IEquatable<V>`.

`Title @=* "x"` keeps `ToLower()`. The operators `==*`, `!=*`, `@=*`, and `!@=*` compare ordinally after the case change. The case change of a member writes to a buffer on the stack, or to a pooled one for a text of more than 128 characters. So it allocates nothing, in any culture. The prefix and suffix operators compare with the culture after the case change, as in v1. They differ from an ordinal test on plain ASCII text in at least 20 languages.

### 6.3 Large lists

`RowFilter` picks one of two tests for the rows. When the source is a `List<T>`, a `T[]`, or a `HashSet<T>` with 20,000 rows or more, and the app has a JIT, the test is compiled code. In every other case it is the linked steps. Both give the same rows, the same order, and the same exceptions at the same moment.

The table shows the time divided by v1's time for parse, filter, and `ToList`, and the bytes of one call. "Now" is the public method. The numbers come from the development, and section 6.6 has the final ones. They are medians of 7 to 9 batches of thread CPU time on the same loaded machine, and the sides take turns.

| Filter | Rows | Steps | Now | v1 bytes | Steps bytes | Now bytes |
|---|---|---|---|---|---|---|
| One number | 100 | 0.01 | 0.01 | 71,816 | 848 | 848 |
| One number | 10,000 | 1.04 | 0.96 | 126,872 | 55,136 | 55,136 |
| One number | 100,000 | 0.95 | 0.94 | 620,960 | 549,928 | 554,568 |
| One number | 1,000,000 | 1.09 | 0.98 | 5,586,784 | 5,515,080 | 5,519,688 |
| Typical (4 kinds of clause) | 100 | 0.01 | 0.01 | 218,256 | 592 | 592 |
| Typical (4 kinds of clause) | 10,000 | 0.42 | 0.39 | 602,552 | 5,040 | 5,040 |
| Typical (4 kinds of clause) | 100,000 | 0.90 | 0.95 | 4,105,952 | 47,440 | 54,168 |
| Typical (4 kinds of clause) | 1,000,000 | 0.93 | 0.96 | 39,088,624 | 465,344 | 472,184 |
| 5 numbers | 100 | 0.01 | 0.01 | 261,000 | 1,312 | 1,312 |
| 5 numbers | 10,000 | 0.37 | 0.39 | 330,968 | 71,280 | 71,280 |
| 5 numbers | 100,000 | 1.67 | 0.95 | 965,520 | 705,832 | 713,488 |
| 5 numbers | 1,000,000 | 1.74 | 0.99 | 7,325,344 | 7,062,632 | 7,070,288 |
| 20 numbers | 100 | 0.01 | 0.01 | 933,192 | 2,296 | 2,296 |
| 20 numbers | 10,000 | 0.46 | 0.41 | 1,012,384 | 81,496 | 81,496 |
| 20 numbers | 100,000 | 1.65 | 0.88 | 1,732,384 | 801,496 | 814,072 |
| 20 numbers | 1,000,000 | 2.24 | 0.98 | 8,930,960 | 8,001,496 | 8,014,072 |
| 6 clauses with "or" | 100 | 0.01 | 0.01 | 457,168 | 760 | 760 |
| 6 clauses with "or" | 10,000 | 0.16 | 0.17 | 462,680 | 6,280 | 6,280 |
| 6 clauses with "or" | 100,000 | 1.04 | 0.89 | 513,659 | 53,512 | 61,672 |
| 6 clauses with "or" | 1,000,000 | 1.45 | 0.99 | 992,624 | 535,840 | 544,000 |
| One text | 100 | 0.02 | 0.02 | 66,496 | 400 | 400 |
| One text | 10,000 | 0.69 | 0.61 | 70,424 | 4,336 | 4,336 |
| One text | 100,000 | 1.65 | 0.96 | 107,008 | 40,920 | 45,792 |
| One text | 1,000,000 | 1.80 | 1.00 | 467,096 | 400,944 | 405,816 |
| 20 texts | 100 | 0.01 | 0.01 | 818,192 | 2,456 | 2,456 |
| 20 texts | 10,000 | 0.39 | 0.36 | 897,384 | 81,656 | 81,656 |
| 20 texts | 100,000 | 1.17 | 0.96 | 1,617,384 | 801,656 | 816,448 |
| 20 texts | 1,000,000 | 1.38 | 1.00 | 8,818,664 | 8,001,656 | 8,016,448 |
| 5 texts without case | 100 | 0.01 | 0.01 | 298,723 | 832 | 832 |
| 5 texts without case | 10,000 | 0.39 | 0.39 | 1,653,851 | 1,024 | 1,024 |
| 5 texts without case | 100,000 | 0.71 | 0.71 | 13,904,808 | 2,656 | 2,688 |
| 5 texts without case | 1,000,000 | 0.78 | 0.78 | 136,263,536 | 18,544 | 18,576 |
| Arithmetic | 100 | 0.02 | 0.02 | 108,096 | 1,680 | 1,680 |
| Arithmetic | 10,000 | 0.71 | 0.69 | 110,176 | 3,760 | 3,760 |
| Arithmetic | 100,000 | 2.48 | 0.95 | 129,688 | 23,280 | 30,792 |
| Arithmetic | 1,000,000 | 3.26 | 0.93 | 322,600 | 216,152 | 223,664 |
| `^^` with 100 values | 100 | 0.01 | 0.01 | 2,202,964 | 5,824 | 5,824 |
| `^^` with 100 values | 10,000 | 0.10 | 0.10 | 2,215,560 | 17,744 | 17,744 |
| `^^` with 100 values | 100,000 | 0.39 | 0.37 | 2,324,416 | 126,592 | 126,624 |
| `^^` with 100 values | 1,000,000 | 0.62 | 0.62 | 3,408,428 | 1,206,504 | 1,206,536 |
| Items of a collection | 100 | 0.00 | 0.00 | 114,392 | 512 | 512 |
| Items of a collection | 10,000 | 0.03 | 0.03 | 2,105,174 | 8,328 | 8,328 |
| Items of a collection | 100,000 | 0.11 | 0.11 | 20,179,872 | 78,600 | 78,632 |
| Items of a collection | 1,000,000 | 0.12 | 0.12 | 200,892,368 | 791,032 | 791,064 |

**Which clauses compile.** `CompiledBuilder` binds each clause as a step first. The step decides whether the comparison is valid, so a wrong filter throws the same exception on both paths. For example, `Expression.MakeBinary` throws an `AmbiguousMatchException` for a `BigInteger` and a `byte`, and the step throws a `ParsingException`. The clause then also becomes a tree when compiled code is faster: a comparison of a member with a value or with a member, arithmetic, and a count. Every other clause stays a step, and the compiled code calls it. The steps are faster than compiled code for text without case, lists, and items of a collection, and they allocate nothing for each row. A filter that has only such clauses does not compile.

**A null on the path in compiled code.** The tree for a database throws for a null on a path, so compiled code has its own trees in `ClauseTrees`. Such a tree puts each object on the path in a local variable. For a null, the value of the path is null, and C# then gives the null rules of section 6.2. The tree reads each member one time, as the steps do, because a getter can calculate its value or give another object at each read. A clause on a type with operators of the app stays a step: such an operator can take a class and a struct, and C# does not lift that. `CompiledFilterTests` compares the two paths on generated filters.

**When it compiles.** `ApplyQueryKitFilter` compiles at the call, as v1 did. LINQ's own iterator then runs the test, with its fast loops for a list and an array, and an app that reads the result two times pays once. To compile at the first row, QueryKit needs its own iterator or one more call for each row. The cost is that `First()` on a large list also pays for `Compile()`: 0.02 to 0.7 ms, which is less than v1 paid on a list of any size.

**Why 20,000 rows.** At this size the steps took 0.5 to 1.15 times the time of v1 for each kind of filter that we measured. On a smaller list they are further ahead. Above it, filters with number clauses and text clauses are slower than v1. The compiled code repays its cost at about 10,000 rows for 20 number clauses, 20,000 for one or five, and 40,000 for 20 text clauses or an "or" of six. So at 20,000 rows a filter can lose up to about 0.4 ms to the steps, but it does not lose to v1. A larger constant gives some filters a range where they are slower than v1.

**Which sources count.** `TryGetNonEnumeratedCount` calls `ICollection<T>.Count`, and that is code of the app. It can throw, wait for a lock, or load the rows of a lazy collection at the call. So QueryKit asks only three common types whose count is certain to be cheap. For every other source the steps run. A `ReadOnlyCollection<T>`, a `Collection<T>`, and the result of a `Select` were at most about 1.2 times slower than compiled code at 200,000 rows, because the source itself costs more than the filter. A `Queue<T>`, an `ImmutableArray<T>`, and the values of a dictionary were up to about 2.7 times slower. Another type needs one more line in `RowFilter.IsLarge`.

**The stack.** `Compile()` walks the tree with recursion and has no guard, so a deep filter could end the process. A filter of more than 512 characters runs the steps. In addition, `RuntimeHelpers.TryEnsureSufficientExecutionStack` must be true before the compile, and it guarantees about 128 KB on a 64-bit system. The first compile of a process needs the most stack, because .NET also compiles the code of `Compile()` then. With a limit of 1,024 characters, a new process overflowed on `(d+a+a+...) > 0`, where `d` is a `decimal?` and `a` is an `int`. Each `+a` there is a sum and a conversion. With 512 characters, 14 forms with names of one letter ran in 1,540 new processes, with 130 to 240 KB of stack left, on both runtimes, and none overflowed. Measure in a new process for each case when you change the limit. The limit does not depend on `MaxNestingDepth`. A test runs the longest forms on stacks of 256 KB, 512 KB, and 1 MB.

**Native AOT.** The branch asks `RuntimeFeature.IsDynamicCodeCompiled`. The native compiler knows that the answer is false and removes the branch. `QueryKit.AotTests/run.sh` checks that the map of the native app does not have `CompiledBuilder`, and that no filter ran compiled code.

**The proof.** `tools/diff.sh` compares both paths with v1 on the full corpus, and it fails when the number of filters that ran compiled code changes. `QueryKit.AotTests` compares the two paths with each other for each pair of types.

#### The measurements of the prototype

The steps lose on a large list because of one indirect call for each clause and row. These numbers led to the question in section 10. They come from the prototype of the steps, before `RowFilter`.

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

These numbers are older than the final benchmark in section 6.6. They are medians of 9 batches of thread CPU time on an Apple M1 Max, with v1 and v2 interleaved. The machine was heavily loaded, so the ranges are wide. Trust the pattern more than the second decimal.

The gap is a near-constant 5 to 12 ns per row. The limit is the indirect calls: they stop the processor from working on several rows at once. On 1,000,000 rows and 5 clauses, v1 takes 16.6 ms and v2 takes 25.3 ms.

A list of 1,000 values in `^^` goes the other way. v2 tests a hash set and is 2.5 to 8 times faster, even at 1,000,000 rows.

We tried five ways to close the gap before the decision:

| Alternative | Why it loses |
|---|---|
| Call `Compile()` once a filter has seen 16,384 rows | It does not reach v1. At 1,000,000 rows it measured 1.42 for one clause, 1.22 for 5, and 1.23 for the "or" filter |
| QueryKit's own iterator that tests a window of rows at a time | LINQ's fast paths work only over its own iterators. `ToList` was up to 3.4 times slower than v1 |
| A generated `switch` that runs a small program per row | Slower than the steps, up to 2.4 times v1 |
| One step class per member, with the operator as a field | Slower per row, for 0.6 KB less per member |
| Closures joined with `&&` and `||` | One extra call for each join |

### 6.4 User-supplied expressions

A derived property or custom operation arrives as an `Expression`. Only `Compile()` can run it. v2 calls `Compile()` on that lambda alone, the first time an in-memory filter uses it, and keeps the delegate in a weak table with the lambda as its key. A database query never compiles it.

| | JIT | Native AOT |
|---|---|---|
| What `Compile()` does | Emits machine code, 54 us per lambda | Builds an interpreter, 2.6 us per lambda |
| 100,000 rows | 2.75 ms, against 0.67 ms for a plain member | 18.7 ms, against 8.2 ms for a plain member |

QueryKit compiles a user's lambda once per configuration object, also for a small list.

**Best alternative: C# interceptors that replace the `DerivedProperty` call and give the generator the lambda's source.** It would remove this `Compile()`. It loses because a lambda can capture local variables, which an interceptor cannot reach. It can be added later with no API change.

`AsQueryable()` over a list is a third case. The .NET library compiles or interprets that tree itself, and v2 cannot change this.

### 6.5 Sorting

```csharp
internal abstract class SortKey
{
    public abstract IOrderedEnumerable<T> First<T>(IEnumerable<T> rows, bool descending);
    public abstract IOrderedEnumerable<T> Then<T>(IOrderedEnumerable<T> rows, bool descending);
}
```

`T` has no constraint, because `ApplyQueryKitSort` also accepts structs. A `Func<object, V>` is a valid `Func<T, V>` for a class, so class rows use the getter itself: `(Func<object, V>)TGet.Get is Func<T, V> same ? same : row => TGet.Get(row!)`. Struct rows take the second branch and are boxed at each key read.

Each subclass knows its key type, so numbers and dates are not boxed. A null on the path gives a null key, as in v1. The `sort/` probe compared 5 sorts at 3 sizes. The order was the same in all 15 cases:

| Sort | Rows | v1 | v2 | v1 memory | v2 memory |
|---|---|---|---|---|---|
| `Age, Name desc` | 10 | 62.2 us | 0.3 us | 11,640 B | 936 B |
| `Age, Name desc` | 1,000 | 213.6 us | 98.2 us | 71,040 B | 36,576 B |
| `Age, Name desc` | 100,000 | 57.4 ms | 39.3 ms | 6.0 MB | 3.6 MB |

The v2 times use keys that were already built, so they leave out the parse of a short text. The bytes in the table do not depend on the load of the machine.

### 6.6 The final benchmark

`tools/bench.sh full` runs BenchmarkDotNet on .NET 10 and an Apple M1 Max, and compares 1.18.0 with v2. The table shows the median elapsed time and the bytes of one call.

| Filter | First row, v1 | First row, v2 | Gain | Text to expression, v1 | Text to expression, v2 | Gain |
|---|---|---|---|---|---|---|
| One text | 147 us, 76,050 B | 0.23 us, 240 B | 645x | 18.4 us, 70,594 B | 0.46 us, 736 B | 40x |
| Items of a collection | 117 us, 94,632 B | 0.22 us, 304 B | 528x | 22.9 us, 85,957 B | 0.64 us, 1,008 B | 36x |
| Typical (4 kinds of clause) | 261 us, 268,038 B | 0.83 us, 576 B | 315x | 72.7 us, 262,061 B | 1.33 us, 1,368 B | 54x |
| `^^` with 10 values | 117 us, 268,587 B | 0.51 us, 648 B | 231x | 65.2 us, 263,027 B | 0.70 us, 960 B | 94x |
| 20 numbers | 362 us, 920,524 B | 2.81 us, 1,416 B | 129x | 254 us, 912,121 B | 3.93 us, 4,608 B | 65x |
| One number | 36.6 us, 70,704 B | 0.39 us, 200 B | 93x | 16.4 us, 66,308 B | 0.33 us, 504 B | 49x |

**The targets.** The target for the typical filter was 50 times less time and 100 times fewer bytes from text to expression. It is reached, with 54 times and 192 times. The target of 500 times to the first row in memory is not reached for the typical filter, which has 315 times. Two other filters reach it.

The next table counts the rows of a list. A gain of 1.0x is the same speed.

| Filter | 1,000 rows | 20,000 rows | 100,000 rows |
|---|---|---|---|
| One text | 8.9x | 1.4x | 1.0x |
| Items of a collection | 43x | 27x | 9.4x |
| Typical (4 kinds of clause) | 28x | 1.3x | 1.0x |
| `^^` with 10 values | 24x | 2.3x | 1.1x |
| 20 numbers | 24x | 2.6x | 1.3x |
| One number | 16x | 1.3x | 1.2x |

**What limits the gain.** On a small list, v1 pays for the parser and for `Compile()`, and v2 has neither cost. On a large list, both versions run compiled code for each row, so the work on the rows is the limit.

| Sort `Age, Name desc` | v1 | v2 | Gain |
|---|---|---|---|
| 10 rows | 43.1 us | 0.43 us | 100x |
| 1,000 rows | 214 us | 130 us | 1.6x |
| 20,000 rows | 9.30 ms | 7.11 ms | 1.3x |

**How sure the numbers are.** `tools/bench.sh cpu` measured the processor time in two runs of 9 processes for each side. It gives 303x for the first row and 51x to 52x from text to expression for the typical filter. The computer was not fully quiet, because its processors were idle for 63% of the time (median). The standard deviation is 11% or less of the mean for each result, except 12% for one result of v1.

The columns from text to expression are from a later run, because the new default of break 64 changes the tree. The computer had other work in that run. `tools/bench.sh cpu` then gave 48x for the typical filter, in 3 processes for each side, and 365x for the first row.

**Where the two methods differ.** The collection filter on 100,000 rows takes 2.2 ms in BenchmarkDotNet and 0.7 ms in the processor-time run. A test program gives about 2 ms when it runs only this filter, and 0.7 ms when it runs smaller lists first. So the result depends on what the process ran before. The sort of 1,000 rows has a gain of 1.6x in BenchmarkDotNet and 2.8x in the processor-time run. A repeat gave the same two values. Without the profile optimization of the JIT, the processor time of v2 increases from 67 us to 98 us, which explains a part of the difference. The tables have the BenchmarkDotNet values, which are the lower gains in both cases.

**The cost for the build.** We built an app with 300 filtered types of 9 properties five times with each version, without a running compiler. The processor time was 13.8 s with 1.18.0 and 19.6 s with v2 (medians). The generator itself takes 0.6 s of this, and the analyzer takes 0.3 s. The compiler needs the rest for the generated code. The app grows by about 4 KB for each type.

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
                   OperatorValue.cs  OperatorErrors.cs
  Syntax/          NameTable.cs  FilterLexer.cs  FilterReader.cs  ParenthesisScan.cs
                   SyntaxNode.cs  SyntaxBuffer.cs  SortReader.cs  ParseError.cs
  Binding/         FilterBinder.cs  PathBinder.cs  ValueBinder.cs  ValueReaders.cs  ArithmeticBinder.cs
                   SortBinder.cs  BoundPath.cs  BoundClause.cs  OperandType.cs  NumberTypes.cs  IFilterBuilder.cs
  Trees/           TreeBuilder.cs  ComparisonTrees.cs  BinaryTrees.cs  TextTrees.cs  ListTrees.cs
                   ValueTrees.cs  PathTrees.cs  SortTrees.cs  OperatorTemplates.cs  CallTemplates.cs
                   ConversionTemplates.cs  FilterValue.cs  InListValues.cs
  Memory/          RowFilter.cs  CompiledBuilder.cs  ClauseTrees.cs  StepBuilder.cs  StepRange.cs  ComparisonSteps.cs  ValueSteps.cs  TextSteps.cs  TextTests.cs
                   Paths.cs  PathSteps.cs  CollectionSteps.cs  PairSteps.cs  Operands.cs  Arithmetic.cs
                   OperatorCalls.cs  UserSteps.cs  TypeSteps.cs  SortKeys.cs  StackGuard.cs
  Generated/       QueryKitMetadata.cs  TypeShape.cs  MemberShape.cs  Members.cs  Getters.cs  ValueKinds.cs
                   Step.cs  BuiltInShapes.cs  QueryKitCarrierAttribute.cs  QueryKitShapeAttribute.cs
QueryKit.Generator/   netstandard2.0
  QueryKitGenerator.cs  NameIndex.cs  Discovery.cs  Carriers.cs  TypeDescriber.cs
  SoundsLikeTypes.cs  TypeModel.cs  ShapeEmitter.cs  Diagnostics.cs  QueryKitAnalyzer.cs
QueryKit.Generator.Tests/
QueryKit.AotTests/        a console app that CI publishes and runs
QueryKit.PackageTests/    builds the package and the consumer apps
QueryKit.Benchmarks/
```

`Syntax` depends on nothing in QueryKit except configuration and exceptions. `Binding` depends on `Syntax` and `Generated`. `Trees` and `Memory` depend on `Binding`. `CompiledBuilder` and `ClauseTrees` are the only types of `Memory` that use `Trees`, and `Trees` never uses `Memory`. The `GetExpression` methods in `Operators` call `Trees`.

`MemberPath.cs` reads the path from a mapping lambda such as `x => x.Address.City`. It reads `MemberExpression.Member.Name`, which is a `System.Reflection` type. `ParsingException.cs` reads `Type.Name` for its message. `QueryKit/.editorconfig` turns the reflection ban off for only these two files and for the files that the SDK writes in `obj`.

`Microsoft.CodeAnalysis.BannedApiAnalyzers` enforces that ban at 4.14.0 or later. Version 3.3.4 accepts the namespace entry and reports nothing.

The package has no dependencies. `Microsoft.CodeAnalysis.PublicApiAnalyzers` compares the public API with `QueryKit/PublicAPI.Shipped.txt`, and each warning of the library is an error.

## 8. Order of work

v1 stays in the tree until U7, so each unit merges with a green build. The new code is internal until then.

Three scripts in `tools/` compare the working tree with the published 1.18.0 package. `tools/README.md` describes them.

- `tools/diff.sh` runs 69,213 filters and sorts through both sides. It compares the tree text, the typed tree, the rows, and each exception's type, message, and data. It fails on each difference that `Differential/allowed-differences.json` does not list, and on each entry whose `Count` is wrong. **Each entry's `Reason` names a number from section 9.** A difference that no break explains is a bug in v2.
- `tools/bench.sh cpu` measures thread CPU time and bytes on both sides, and works on a loaded machine. `tools/bench.sh full` measures wall time and needs a quiet one. Bytes per operation are a gate from U3 on, next to time.
- `tools/aot.sh` runs a smoke app on the JIT and then as a Native AOT binary.

`diff.sh` records no SQL. The PostgreSQL tests and the query cache tests cover it.

| Unit | Contents | It is done when |
|---|---|---|
| U3 | `Syntax/` | The reader accepts and rejects each filter text of the `tools/` corpus as v1 does, except for the breaks in section 9. Each rejection has a test for its position. Reading a typical filter allocates 0 bytes. 10 minutes of random input gives no exception other than `QueryKitException` |
| U4 | `Generated/`, `QueryKit.Generator/`, the package layout. The generator joins `tools/Directory.Build.targets` | The generator tests pass for each row of sections 3.2, 3.3, 3.5, and 3.7, with warnings as errors. A Razor app gives QK007, QK008, and QK009, and no report for a shape from a reference. An F# app filters by the route in section 3.8. An unrelated edit leaves every output cached. The package reaches the three consumer apps on both SDKs. An AOT publish has no warnings, and every operator template runs |
| U5 | `Binding/`, `Trees/`, the new operator classes. `ParseFilter`, `ParseSort`, and the `IQueryable` methods switch to v2 | `tools/diff.sh` exits 0. All unit tests pass with no edit to an expected tree text, except for section 9. The PostgreSQL tests and the query cache tests pass |
| U6 | `Memory/`. The `IEnumerable` methods switch to v2 | `tools/diff.sh` and `tools/aot.sh` exit 0. The AOT app has `size ^^ [Large]` and `bigkids #> 0`, whose types only a derived property names. `tools/bench.sh cpu` shows fewer bytes than v1 in every case, and no more CPU time up to 20,000 rows |
| U7 | Delete v1's parser and expression code and both dependencies. Targets, README, release notes | The public API equals section 2, checked by `Microsoft.CodeAnalysis.PublicApiAnalyzers`. No file passes 400 lines. The reflection ban is an error. The README tells apps what `MaxTerms` protects. `verify-querykit` passes against the packed 2.0 package |
| U9 | The final benchmark | `tools/bench.sh full` ran on a quiet machine, with the sides interleaved, at least 5 times. The result has a median, a range, and the limit that explains it. No text for users claims a speed before this |

U3 and U4 touch no common file and can run at the same time. U5 needs both. U6 needs U5 for the binder.

About 29 private nested types in the tests must become `internal` in U5, because of break 14.

**Best alternative: build one operator end to end, then add the rest.** It shows a working filter sooner. It loses because the parser, the generator, and the binder each have a check that needs the whole of that part, and `tools/diff.sh` compares the whole at U5.

## 9. Breaking changes

### Planned before this design

1. Only net10.0 and net11.0 are supported.
2. A bare word on the right side throws `ParsingException`, unless it is one of the values listed at the top (#111). On the right of a property list, a property name is a bare word too. v1 read it as text.
3. The operator classes do not inherit SmartEnum. `When` and `Then` are gone, and a failed `FromName` or `FromValue` throws `QueryKitParsingException`, also for an empty name. `ComparisonOperator.List` is in the order of `Value` and not of `Name`. The package no longer brings in Ardalis.SmartEnum and Sprache.
4. `FilterParser.LogicalOperatorParser` is gone. Its type comes from Sprache.
5. Non-public members do not resolve, and neither does a public property with a private getter. Public fields still do (#108).
6. `== null` on a collection property that is declared non-nullable throws `QueryKitParsingException` (#211).
7. `^$*` and `!^$*` with `null` throw `QueryKitParsingException` with the reason `RefusesNull` (#212).
8. A quoted list item keeps the spaces at its ends (#216).
9. A value that does not convert on a `HasConversion<string>` property throws `ParsingException`, and it throws before any row is read (#219). `null` for a struct that cannot be null does the same. v1 passed the text `null` to the constructor.
10. v1 repeated the exceptions of v1.14.2 in two cases: a query name that hides an unknown name, and a number with `.` in a culture that writes `,`. In the first case, a filter that fails can throw another `QueryKitException` type than in v1. In the second case, 28 failing and valid filters in `de-DE` showed no difference that another break does not explain.

### Found necessary by this design

API:

11. `ComparisonOperator`, `LogicalOperator`, and `ArithmeticOperator` are sealed, and their protected constructors are gone. The `CaseSensitive...` fields are `readonly`.
12. The five public `QueryKit.Expressions` types are gone.
13. `QueryKitPropertyMappings.ReplaceAliasesWithPropertyPaths` is gone.
68. `ArithmeticOperator.FromSymbol` is `[Obsolete]`. QueryKit does not use it. A project that treats warnings as errors must remove the call.

Types that QueryKit can serve:

14. A `private`, `protected`, or `file` type cannot be filtered or sorted, and a `SoundsLike` method on such a type is not found. A QueryKit call that names one is a build error.
15. A type that no QueryKit call and no carrier names in source needs `[assembly: QueryKitType(typeof(X))]`. Examples are a type that run-time code picks and a type that only a derived-property lambda built at run time returns. Without the line, the call throws `QueryKitMetadataException`. A closed generic type in `DbContextType` needs the line too, or `SoundsLike` throws `SoundsLikeNotImplementedException`.
16. A type that is filtered only in the output of another generator, such as a `.razor` file, needs the same line. The build error gives it. An anonymous type cannot be filtered there, and a type that another generator declares must come from a referenced project.
17. A member that another generator makes does not resolve in the project that declares it. An example is `[ObservableProperty]` on a field. A build warning gives the fix.
18. F# and Visual Basic projects need their types registered from a C# project, and one call into it at startup.
19. A path that goes more than one member into a framework type needs the attribute too, unless the next type is an enum or has a built-in shape.
20. A path does not resolve through a generic type that nests more than five levels deeper than the filtered type. v1 had no limit. A generic method that calls itself with a deeper type each time, such as `Walk<List<T>>` in `Walk<T>`, is followed for eight levels.
21. A consumer project needs C# 11 or later. That is the default for both targets.

Errors:

22. A grammar error has a null `InnerException`, and its position is where the text goes wrong.
23. A grammar error is reported before an unknown property or a bad value in the same text.
24. An operator, a type, and a value that do not fit together throw `ParsingException`. v1 leaked `ArgumentException` for `null` with a type that cannot be null, for a text operator on a nullable number, for a list with a text operator, and for `~~` on a number. A `BigInteger` property against a `byte`, `char`, `ushort`, or `uint` property also throws `ParsingException` for rows in memory. For an `IQueryable`, .NET still throws `AmbiguousMatchException`, as in v1.
25. When a filter or a sort needs more stack than the thread has for QueryKit's own code, it throws `ParsingException`. For rows in memory, it throws `InsufficientExecutionStackException` when a thread with a smaller stack reads the rows. In v1 both ended the process. A deep filter that QueryKit can build can still end the process inside EF Core or `Compile()`, as in v1. `MaxNestingDepth` (break 36) prevents that for nested groups. `MaxTerms` (break 69) prevents it for a long chain and a long path.

v1 faults that v2 fixes, so results change:

26. A derived property with a number or date body can be compared. v1 threw.
27. A derived property whose lambda contains an inner lambda compares the right parameters.
28. A path through two collections to a collection of values, such as `Kids.Kids.Tags`, works. v1 built a tree that failed when it ran.
29. The configured `SoundsLikeOperator` and `DoesNotSoundLikeOperator` texts work. v1 ignored them.

SQL text:

30. A derived `bool` property loses its `CAST(... AS boolean)`. The rows are the same.

Types that the build of this project cannot see, each with a build report (section 3.7 gives the level and the cases with no report):

52. A type that a filter gets only through a generic interface or base type of another project, when only a method body of another project names it, needs `QueryKitType` (QK013).
53. A member whose type is in, or is built on a type of, an assembly that the project does not reference does not resolve, and neither do the members of such a base type. `HasConversion<string>` does not build a type when another constructor names such a type (QK011, QK002). An operator does not work when C# must read such a type to choose it, and the build has no report for this. On a list, the same applies to an operator that both operand types declare, because C# cannot choose one.
54. A member whose type has the same full name in two referenced assemblies, or in the project and in a reference, does not resolve, when the project can access both types (QK011).
55. A derived property whose lambda is in another assembly needs `QueryKitType` for the type that the lambda returns, unless a filter reaches the type in another way (QK012).
56. A library that uses QueryKit and was built without the generator needs a new build, or `QueryKitType` for the types that it filters (QK014).
57. A public generic method of a library cannot filter an anonymous type for its callers (QK008).

Types that generated code cannot serve:

32. `HasConversion<string>` does not build a type with `required` members, unless its constructor has `[SetsRequiredMembers]`.
33. A path does not go into a type of `System.Reflection`, such as `Handler.Name` on a `System.Type` property, or into a member whose type is an interface with an unimplemented static abstract member. A member that a filtered type declares with such a type gives QK011.
34. A filter in a module initializer of the same project throws `QueryKitMetadataException`, unless the initializer first calls `QueryKit.Generated.<AssemblyName>Shapes.Load()`.

35. An error about an indexer or a prevented nested property shows the name as the caller wrote it, such as `author.name`. v1 showed `Item` or `Author.Name`.

Rules that copied an odd behavior of v1, and now follow one plain rule:

37. Only the word `null` is null. v1 read each word that starts with a small `n` as the start of `null`, so `Title == nickname` failed where `nickname` is a property. A bare word that is not valid still throws, and the error is now that of any other bare word.
38. Whitespace after `[` and before `]` does not count. `Age ^^ [ 9, 25 ]` failed in v1.
39. Whitespace before a property list does not count. ` (Title, Name) == "a"` failed in v1.
40. Two or more pairs of parentheses around arithmetic are valid, as in `((Age + Rating)) > 5`. v1 failed.
41. A quoted text beside arithmetic is a value. `(Age + 1) > "Rating"` throws `ParsingException`. v1 compared with the property `Rating`. A quoted name that is not a property throws the same exception, also where unknown names are ignored. A quoted number is still a number.
42. A `Guid` in a collection compares as a `Guid`, at any depth and in a list. v1 compared its text. A `Guid` in upper case or with braces now matches. A text that is not a `Guid`, `null` for a `Guid` that cannot be null, and a comparison with a text property throw `ParsingException`. A comparison with a `Guid` property, as in `Kids.Id == Ref`, works. v1 threw. The text operators read the text of the `Guid`, now also for a collection of `Guid` values, where v1 threw. The SQL of the other operators has no `::text`.
43. The value and the `null` for a `Guid?` have the type of the property. `ParentId > null` is false and `ParentId ==* null` finds the empty ones. v1 threw. The tree of `ParentId == "..."` loses a `Convert`, and the SQL is the same.
44. A null text in a collection follows the rule of a null text of a member. It does not contain a text, and a negative operator is true for it. v1 threw `NullReferenceException` for rows in memory. The tree gains `z != null`, and the SQL can gain `IS NOT NULL`. The rows change in a database only for `==*`, `!=*`, and the `^$*` forms against a property that is null: `Books.Nick ==* Nick` no longer matches a null item with a null property. EF Core matched the two nulls in v1. Memory and `Nick ==* Author.Nick` give the same rows as this tree.
45. An operator alias ignores case by the invariant culture, and v1 used the current one. When two operators have the same alias, the one with the lower `Value` wins. In v1, `!^^` won over the counting operators, `^$`, and `!^$`.
46. In a sort, the word after `-Age` must be `asc` or `desc`. v1 ignored any word. The order stays descending with both. In `- Age`, the word `Age` is a direction, so it throws. v1 read it as an empty name and threw another exception type.
47. Each `SelectMany` in a path has the type `IEnumerable<V>`. v1 used the type of the collection, and EF Core threw `ArgumentException` for a path through three collections.
48. A bare word beside a `Guid` is the name of a property, as beside any other type. `Id == ParentId` compares two properties. v1 read the name as a value and threw. With a text operator, v1 did not throw: `Id @= ParentId` looked for the text `ParentId` in the `Guid`. Now it looks for the text of the property `ParentId`. A property with a type that does not fit still throws `ParsingException`, with another message.
49. An unquoted `null` in a list is a null, as it is outside a list. `Rating ^^ [5, null]` finds the empty ones, and `!^^` leaves them out. In v1 it was the text `null`: wrong rows for a text, and an exception for the other types. A type that cannot be null still throws `ParsingException`. The text `"null"` in quotes is a text.
50. An item of a collection compares with a property that differs only in null, such as an `int` with an `int?`. `Kids.Age == Rating` works in both directions. v1 threw `ParsingException`. Two different number types still throw.
51. For rows in memory, a null on the path is a null value, and a null collection has no items. The filter gives the rows of a database (section 6.2). v1 threw `NullReferenceException`, `ArgumentNullException`, or `InvalidOperationException`. A relation that the app did not load is null too, so the filter no longer throws for it. The tree and the SQL are the same.
58. A signed number compares with an unsigned one by its value, and unsigned arithmetic can give a negative number. In memory, a `ulong` divided by a number can have a fraction, and a product does not lose its high bits: `(Hits * Hits) > 5` is true for each large `Hits`. In v1, -1 beside a `uint` was 4294967295, so rows in memory were wrong for some orders and types: `UInt > Int` skipped the row, and `Int < UInt` found it. The same is true in SQL for a negative number in the text of the filter beside an unsigned member. One case keeps the v1 number: a filter for an `IQueryable` that has a negative number, a `ulong` member, and a `BigInteger` member. No operator compares a `decimal` with a `BigInteger`.
59. In a database, a null array has no items when it is compared with another array: `Tags !^^ Author.Tags` and `Tags %^^ Author.Tags` match a row with a null `Tags`. The same is true for a list in a parameter, such as `Tags !^^ ["a"]`. In v1, the SQL gave null for the row, so the filter did not find it. Section 6.2 has the tree.
60. A computed `bool` works with the in operators in a database. EF Core writes no parentheses around a test before `IN` or `= ANY`, so the SQL threw or gave wrong rows. v1 refused such a filter for a derived `bool`, and gave wrong rows for a derived collection, such as `x.Kids.Select(y => y.Active == (y.Age > 1))`. The tree now compares the `bool` with each value of the list.
61. Two operands of a derived class use the operator that the base class declares, as in C#. When only `Place` declares `==`, two `Address` values are equal by that operator. v1 compared the references of two properties of one derived class, and threw `ParsingException` for the other operators. A value in the filter for a property with `HasConversion<string>()` follows the same rule, so `Email == "a@x.com"` finds rows in memory. An operator that does not accept null throws its own exception, as in C#. A check for null and a sort do not call an inherited operator, as in v1.
62. The `Length` of a `string[]` or of an `ImmutableArray<string>` is not a number on the right side or in arithmetic, as for each other member of a collection. `Stock == Tags.Length` throws `UnknownFilterPropertyException`, and `(Tags.Length + 1) > 2` throws `ParsingException`. v1 gave rows in memory and threw in a database. `Tags #> 1` compares the count.
63. Two filters on rows in memory that v1 accepted throw. A comparison of two delegates, such as two `Action` properties, throws `QueryKitMetadataException`, because the generator writes no shape for a delegate. An in operator on a collection of collections, such as `^^ [1]` on a `List<List<int>>`, throws `ParsingException`, as each other operator did in v1. A custom operation can do both.

Configuration:

31. An operator that is configured as an empty text is ignored. v1 accepted it, and `a % 1` was then a comparison.
36. A filter with more than 100 levels of parentheses throws `QueryKitNestingDepthExceededException`. v1 had no limit by default. The limit applies with no configuration, with `QueryKitConfiguration`, and with a configuration that does not implement `IQueryKitParseLimits`. `MaxNestingDepth` sets another limit, and `int.MaxValue` turns it off.
64. `ParameterizeFilterValues` is `true` by default, also with no configuration. A filter value is a SQL parameter, and v1 wrote a constant. The rows are the same, with one exception: a `float` property in a `real` column of PostgreSQL, or in SQLite. `F == 0.1` now finds a row with `0.1f`, as in memory. v1 did not find it, because the database compared the column with a `double`.
65. `IgnoredClauseBehavior` is `Remove` by default. `Secret == 1 || Title == "salt"` with a prevented `Secret` finds the rows with the title. v1 replaced the clause with `true` and returned every row.
66. A `DateTime` or `DateTimeOffset` with no offset is UTC. v1 read a single value in the time zone of the server, and gave a `DateTime` in a list the kind `Unspecified`. For a `DateTimeOffset` property, the rows depended on the server. For a `DateTime`, v1 changed a single value with an offset to the clock time of the server, and v2 changes it to the clock time in UTC, as v1 did in a list. So the rows can change in memory and on `timestamp without time zone`, if the server is not in UTC. For a `DateTime` with no offset, the rows in memory do not change, because .NET compares the clock time and ignores the kind. `tools/diff.sh` runs in UTC, so it does not show these changes. Npgsql refuses both kinds for `timestamptz`. It refuses UTC for `timestamp without time zone`, so an app with such a column must set the kind. `DateTimeKindForValuesWithoutOffset` sets another kind.
67. A filter with more than 5,000 characters throws `QueryKitInputLengthExceededException`. v1 had no limit by default. The limit applies in the same cases as break 36, and `int.MaxValue` turns it off.
69. A filter with more than 100 terms throws `QueryKitTermCountExceededException`. A term is one name in a property path, or one name or number in arithmetic. v1 had no limit, and such a filter could end the process inside EF Core. The limit applies in the same cases as break 36, and also with a configuration that implements `IQueryKitParseLimits` but not `MaxTerms`. `MaxTerms` sets another limit, and `int.MaxValue` turns it off.
70. `PreventFilter` and `PreventSort` also close the members below the property. The nearest property with a mapping on the path decides, so `Property(x => x.Author).PreventFilter()` closes `Author.Name`, and a mapping for `Author.Name` opens it again. `IgnoredClauseBehavior` applies as for the property itself. v1 read only the mapping of the full path, so `Author.Name == "x"` gave rows, and a user could read a prevented value through its members.

Two costs are not breaks, but users will see them. Under AOT, a member adds about 2.7 KB to the app (200 types with 10 members each added 5.3 MB). And hot reload does not pick up a new property until the app restarts.

## 10. Decided question

**Which method runs a filter over a large in-memory list?** The user chose A.

- A, chosen. `Compile()` runs large lists on the JIT, and the steps run everything else. QueryKit's own code gets no reflection, but .NET emits code for `Compile()`. A Native AOT app uses only the steps.
- B. The steps run everything. QueryKit then has one in-memory path, the same on the JIT and under Native AOT. It was up to about 3 times slower than v1 at 100,000 rows.

Linked steps and a block method without `Compile()` were both measured. Neither reached v1 at 1,000,000 rows in every case. Section 6.3 describes what A became.

## 11. Evidence

The probes were throwaway programs. They are not part of the repository.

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
| `late`, `revise/razor` | Does an analyzer find the calls and members that the generator cannot see? | Yes, on both SDKs. With the lines from the messages, the page renders. A shape from a reference gives no report |
| `revise/fs` | What makes an F# app load the C# project? | One call to any method, also an empty one. No call: `QueryKitMetadataException` |
| `revise/aot` | Do types that only a derived property names work under AOT? | `size ^^ [Large]`, `bigkids #> 0`, and `grades == A`, in rows and in trees. `SoundsLike` with `db.GetType()` works too |
| `revise/t` | Shapes from two versions of an entity, extension blocks, private types, obsolete and experimental members, generic depth, `SoundsLike` lookup, anonymous types | All as sections 3.2 to 3.7 say. 200 types with concurrent registrations and readers: 0 wrong |
| `revise/sort` | Do the signatures in section 6.5 serve struct rows? | Yes, on JIT and AOT |
| `revise/v1` | Parentheses, collection members in sorts, null rules, `Operator()`, and ASCII text in each culture | The rules in sections 3.1, 4.2, 4.6, and 6.2 |
| `tools/results/v1.jsonl` | Which exceptions does v1 leak? | 2,852 `ArgumentException` cases at parse, and 4 `FormatException` cases when rows are read |
