namespace QueryKit.AotTests;

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Configuration;
using Exceptions;
using Generated;
using Memory;

/// <summary>
/// Runs filters and sorts on rows in memory, and compares each row with the tree that a database gets. The two must give the same rows,
/// the same exceptions, and the same order. Two things differ. The compiled tree throws for a null on the path, and a database does not.
/// The compiled tree makes a negative number large beside an unsigned one, and the integration tests compare such filters with a database.
/// A large list runs compiled code on the JIT and steps in the native app, so each filter also compares a large list with a small one.
/// </summary>
internal static partial class MemoryChecks
{
    private static readonly string[] Comparisons = ["==", "!=", ">", "<=", "==*", "@=*", "!_=", "^^"];
    private static readonly string[] Arithmetic = ["+", "-", "*", "/", "%"];

    // .NET refuses to compile arithmetic on a V? of these types in a native app
    private static readonly string[] NoNullableTree = ["MaybeInt128", "MaybeUInt128", "MaybeHalf", "MaybeBig", "MaybeOwn"];

    private static readonly Everything<Money>[] Values = [new(), Samples.Others(), Samples.Nulls()];

    private static readonly Everything<Money>?[] Rights = [new(), Samples.Nulls(), Samples.Extremes(), null];

    // Each kind of left side with each kind of right side. The path to a null side has a null on it.
    private static readonly Sides[] Pairs =
    [
        .. from a in Values.Append(Samples.Extremes()).Append(null)
           from b in Rights
           select new Sides { A = a, B = b }
    ];

    private static readonly QueryKitConfiguration Config = new(settings =>
    {
        settings.Property<Row>(x => x.Email).HasConversion<string>();
        settings.DerivedProperty<Row>(x => x.Kids.Select(kid => kid.Name)).HasQueryName("names");
        settings.DerivedProperty<Row>(x => x.Kids.Select(kid => kid.Age)).HasQueryName("ages");
        settings.DerivedProperty<Row>(x => x.Kids.Select(kid => kid.Age % 2 == 0 ? Size.Large : Size.Small)).HasQueryName("kidsizes");
        settings.DerivedProperty<Row>(x => x.Tags).HasQueryName("labels");
        settings.DerivedProperty<Row>(x => x.First.Age > 4).HasQueryName("old");
        settings.DerivedProperty<Row>(x => x.First.Name!).HasQueryName("first");
        settings.DerivedProperty<Row>(x => x.First.Age * 2.5m).HasQueryName("big");
        settings.DerivedProperty<Row>(x => x.Pair.High).HasQueryName("money");
        settings.DerivedProperty<Row>(x => x.Email).HasQueryName("mail");
        settings.CustomOperation<Row>((x, op, value) => x.Kids.Sum(kid => kid.Age) > (int)value).HasQueryName("ageOver");
    });

    private const string RowSeparator = "; ";

    private static int _cases;
    private static int _withRows;
    private static int _failures;
    private static int _compiled;

    /// <summary>Returns the number of filters and sorts that differ.</summary>
    public static int Run()
    {
        var members = Generator.Tests.Probe.Names<Everything<Money>>().ToArray();
        foreach (var left in members)
        {
            foreach (var right in members)
            {
                // Expression.MakeBinary finds the operators of BigInteger by name, and a native app has no such names
                var isBigWithLong = left.EndsWith("Big", StringComparison.Ordinal) != right.EndsWith("Big", StringComparison.Ordinal)
                    && (left.EndsWith("Long", StringComparison.Ordinal) || right.EndsWith("Long", StringComparison.Ordinal));
                foreach (var op in Comparisons)
                {
                    Filter(Values, $"{left} {op} {right}", hasTree: !isBigWithLong);
                }

                foreach (var op in Arithmetic)
                {
                    Filter(Values, $"({left} {op} {right}) > {left}", hasTree: !NoNullableTree.Contains(left) && !NoNullableTree.Contains(right));
                    Filter(Values, $"({left} {op} {right}) == null", hasTree: !NoNullableTree.Contains(left) && !NoNullableTree.Contains(right));
                }
            }

            Sort(Values, left);
            Sort(Values, left + " desc, Int");
        }

        // The interpreter of a native app does not read the two sides as compiled code does, so only the JIT compares with the tree
        foreach (var left in members)
        {
            foreach (var right in members)
            {
                var hasNulls = left.StartsWith("Maybe", StringComparison.Ordinal) && right.StartsWith("Maybe", StringComparison.Ordinal);
                foreach (var op in Comparisons)
                {
                    Pair($"A.{left} {op} B.{right}", hasNulls);
                    Pair($"Items.{left} {op} B.{right}", hasNulls);
                }

                foreach (var op in Arithmetic)
                {
                    Pair($"(A.{left} {op} B.{right}) > B.{left}", hasNulls);
                    Pair($"(A.{left} {op} B.{right}) > (B.{left} {op} A.{right})", hasNulls);
                    Pair($"((A.{left} {op} B.{right}) {op} A.{right}) <= (B.{left} {op} A.{left})", hasNulls);
                }
            }
        }

        string[] operators = ["==", "!=", ">", "<=", "==*", "!=*", "@=", "!@=", "@=*", "!@=*", "_=", "!_=*", "_-=", "^$", "!^$", "^$*", "!^$*", "^^", "!^^", "^^*", "!^^*", "#==", "#>", "#!="];
        string[] paths =
        [
            "First", "First.Age", "First.Name", "First.Things", "First.Things.Decimal", "First.Things.Guid", "First.Things.MaybeGuid", "First.Things.MaybeInt", "Kids", "Kids.Age", "Kids.Name",
            "Kids.Things", "Kids.Things.Own", "Kids.Things.MaybeOwn", "Kids.Things.Guid", "Kids.Things.MaybeText", "Kids.Things.MaybeInt.HasValue", "Kids.Things.MaybeInt.Value", "Tags", "Scores", "Email",
            "Pair", "Pair.Low", "Pair.High", "Pair.High.Amount", "names", "ages", "kidsizes", "labels", "old", "first", "big", "money", "mail", "ageOver"
        ];
        string[] values =
        [
            "null", "\"\"", "\"x\"", "\"B\"", "1", "3", "4.5", "true", "[1, 3]", "[\"x\", \"B\"]", "[]", "\"00000005-0000-0000-0000-000000000000\"", "\"e\"", "Large", "First.Name", "First.Age", "Pair.Low", "Pair.High",
            "Tags", "Scores", "Email", "First", "Kids", "First.Things"
        ];
        foreach (var path in paths)
        {
            foreach (var op in operators.SelectMany(op => (string[])[op, "%" + op]))
            {
                foreach (var value in values)
                {
                    Filter(Samples.Families, $"{path} {op} {value}", Config);
                }
            }

            Sort(Samples.Families, path, Config);
            Sort(Samples.Families, "First.Age desc, " + path, Config);
        }

        Console.WriteLine($"{_cases} filters and sorts of rows in memory, {_withRows} of them read rows, {_failures} differences from the tree");
        if (_compiled > 0 != RuntimeFeature.IsDynamicCodeCompiled)
        {
            _failures++;
            Console.WriteLine($"FAIL {_compiled} filters of large lists ran compiled code");
        }

        return _failures;
    }

    // A side that is null gives the result of a side whose members are null
    private static void Pair(string filter, bool hasNulls)
    {
        var results = Filter(Pairs, filter, hasTree: false).Split(RowSeparator);
        if (!hasNulls || results.Length == 1)
        {
            return;
        }

        for (var i = 0; i < Pairs.Length; i++)
        {
            var (a, b) = (Pairs[i].A ?? Values[^1], Pairs[i].B ?? Rights[1]);
            var same = Array.FindIndex(Pairs, pair => pair.A == a && pair.B == b);
            if (results[i] != results[same])
            {
                _failures++;
                Console.WriteLine($"FAIL {filter}: a null side gives {results[i]}, and a side with null members gives {results[same]}");
            }
        }
    }

    private static string Filter<T>(T[] rows, string filter, QueryKitConfiguration? config = null, bool hasTree = true) where T : class
    {
        var inMemory = Results(rows, () =>
        {
            var one = new T[1];
            var filtered = one.ApplyQueryKitFilter(filter, config);
            return row =>
            {
                one[0] = row;
                return filtered.Any();
            };
        });
        Add(inMemory);
        var large = Results(rows, () =>
        {
            var test = RowFilter.Create<T>(filter, config, compile: true);
            _compiled += test.Target is Step ? 0 : 1;
            return test;
        });
        if (large != inMemory)
        {
            _failures++;
            Console.WriteLine($"FAIL {filter}: a large list gives {large}, and a small list gives {inMemory}");
        }

        if (!hasTree)
        {
            Console.WriteLine($"{filter} in memory -> {inMemory}");
            if (!RuntimeFeature.IsDynamicCodeSupported)
            {
                return inMemory;
            }
        }

        var inTree = Results(rows, () => FilterParser.ParseFilter<T>(filter, config).Compile());
        var differsOnlyByNull = inTree.Split(RowSeparator) is var ofTree && inMemory.Split(RowSeparator) is var ofSteps && ofTree.Length == ofSteps.Length
            && ofTree.Zip(ofSteps).All(row => row.First == row.Second || IsNullOnPath(row.First, row.Second));
        if (!differsOnlyByNull && !UnsignedNumber().IsMatch(filter))
        {
            Same(filter, inTree, inMemory);
        }

        return inMemory;

        static string Results(T[] rows, Func<Func<T, bool>> build) => Try(() =>
        {
            var read = build();
            return string.Join(RowSeparator, rows.Select(row => Try(() => read(row).ToString())));
        });
    }

    [GeneratedRegex(@"\b(Maybe)?(UShort|UInt|ULong)\b|\b(Maybe)?SByte\b.*\b(Maybe)?Byte\b|\b(Maybe)?Byte\b.*\b(Maybe)?SByte\b")]
    private static partial Regex UnsignedNumber();

    // The other side of a comparison can still throw for its own value
    private static bool IsNullOnPath(string inTree, string inMemory)
        => inTree.Split(' ')[0] is "NullReferenceException" or "ArgumentNullException" or "InvalidOperationException"
            && inMemory.Split(' ')[0] is "True" or "False" or "OverflowException" or "DivideByZeroException";

    private static void Sort<T>(T[] rows, string sort, QueryKitConfiguration? config = null)
    {
        var inMemory = Try(() => Order(rows, rows.ApplyQueryKitSort(sort, config)));
        Add(inMemory);
        Same("sort " + sort, Try(() => Order(rows, SortWithTree(rows, sort, config))), inMemory);
    }

    private static IEnumerable<T> SortWithTree<T>(T[] rows, string sort, QueryKitConfiguration? config)
    {
        IOrderedEnumerable<T>? sorted = null;
        foreach (var info in SortParser.ParseSort<T>(sort, config))
        {
            var key = info.Expression!.Compile();
            sorted = (sorted, info.IsAscending) switch
            {
                (null, true) => rows.OrderBy(key),
                (null, false) => rows.OrderByDescending(key),
                (_, true) => sorted.ThenBy(key),
                _ => sorted.ThenByDescending(key)
            };
        }

        return sorted ?? (IEnumerable<T>)rows;
    }

    private static string Order<T>(T[] rows, IEnumerable<T> sorted) => string.Join(' ', sorted.Select(row => Array.IndexOf(rows, row)));

    private static string Try(Func<string> run)
    {
        try
        {
            return run();
        }
        catch (Exception e)
        {
            return $"{e.GetType().Name} {(e as ArgumentException)?.ParamName} {(e is QueryKitException ? e.Message : "")}";
        }
    }

    private static void Add(string result)
    {
        _cases++;
        _withRows += result.StartsWith("ParsingException", StringComparison.Ordinal) || result.StartsWith("QueryKit", StringComparison.Ordinal) ? 0 : 1;
    }

    private static void Same(string input, string expected, string actual)
    {
        // Expression.MakeBinary finds two operators of BigInteger for a type such as byte. The steps refuse that comparison as any other.
        var isAmbiguous = expected.StartsWith("AmbiguousMatchException", StringComparison.Ordinal) && actual.StartsWith("ParsingException", StringComparison.Ordinal);
        if (expected != actual && !isAmbiguous)
        {
            _failures++;
            Console.WriteLine($"FAIL {input}: the tree gives {expected}, and the steps give {actual}");
        }
    }
}
