namespace QueryKit.Harvest;

using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Configuration;
using Exceptions;
using Real = QueryKit.QueryKitExtensions;

/// <summary>Runs one filter or sort through the QueryKit public API and writes what a caller can observe, one JSON line for each case.</summary>
internal static class Recorder
{
    private const int TooLongToWalk = 100_000;
    private static readonly string OutPath = Environment.GetEnvironmentVariable("QK_OUT") ?? "cases.jsonl";
    private static readonly StreamWriter Out = new(OutPath) { AutoFlush = true };
#if WORKING
    private static readonly StreamWriter LargeOut = new($"{OutPath}.large") { AutoFlush = true };
#endif
    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly Dictionary<string, int> Ids = [];

    public static int Written { get; private set; }

    public static void Filter<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        config = V1Configuration.Or(config);
        var seen = new JsonObject();
        Expression<Func<T, bool>>? filter = null;
        string? large = null;
        var compiled = false;
        try
        {
            filter = QueryKit.FilterParser.ParseFilter<T>(input, config);
            if (input.Length > TooLongToWalk)
            {
                seen["text"] = $"a chain of {ClausesOf(filter.Body)} clauses";
                filter = null;
                rows = null;
            }
            else
            {
                seen["text"] = filter.ToString();
                seen["tree"] = TreeText.Of(filter);
            }
        }
        catch (Exception e)
        {
            Error(seen, e);
        }

        if (rows is not null)
        {
            // The two paths are separate in v2: an IQueryable uses the tree, and an IEnumerable can use a delegate.
            if (filter is not null)
                seen["rows of the tree"] = EachRow(rows, filter.Compile(preferInterpretation: true));
            seen["rows of ApplyQueryKitFilter"] = Matches(rows, () => Real.ApplyQueryKitFilter(rows.AsEnumerable(), input, config));
#if WORKING
            // ApplyQueryKitFilter returns before it asks for a test when the filter is blank
            large = string.IsNullOrWhiteSpace(input) ? null : Matches(rows, () =>
            {
                var test = Memory.RowFilter.Create<T>(input, config, compile: true);
                compiled = test.Target is not Generated.Step;
                return rows.Where(test);
            });
#endif
        }

        Write<T>(id, "filter", input, seen, large, compiled);
    }

    public static void Sort<T>(string id, string input, IQueryKitConfiguration? config, IReadOnlyList<T>? rows) where T : class
    {
        config = V1Configuration.Or(config);
        var seen = new JsonObject();
        try
        {
            var sorts = QueryKit.SortParser.ParseSort<T>(input, config);
            seen["text"] = string.Join("; ", sorts.Select(x => $"{x.Expression} {(x.IsAscending ? "asc" : "desc")}"));
            seen["tree"] = string.Join("; ", sorts.Select(x => TreeText.Of(x.Expression)));
        }
        catch (Exception e)
        {
            Error(seen, e);
        }

        if (rows is not null)
        {
            seen["order of IQueryable"] = Matches(rows, () => Real.ApplyQueryKitSort(rows.AsQueryable(), input, config));
            seen["order of IEnumerable"] = Matches(rows, () => Real.ApplyQueryKitSort(rows.AsEnumerable(), input, config));
        }

        Write<T>(id, "sort", input, seen);
    }

    // To print or compile a chain takes one stack frame for each clause, and 20,000 clauses end the process
    private static int ClausesOf(Expression body)
    {
        var clauses = 1;
        while (body is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } chain)
            (body, clauses) = (chain.Left, clauses + 1);
        return clauses;
    }

    // Rows are named by position, so two sides agree even when a row has no stable key.
    private static string Matches<T>(IReadOnlyList<T> rows, Func<IEnumerable<T>> query) where T : class
    {
        var positions = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < rows.Count; i++)
            positions[rows[i]] = i;
        var matches = new List<string>();
        try
        {
            matches.AddRange(query().Select(x => $"{positions[x]}"));
        }
        catch (Exception e)
        {
            matches.Add($"throws {e.GetType()}");
        }

        return string.Join(",", matches);
    }

    // One row that throws does not hide the result of the rows after it
    private static string EachRow<T>(IReadOnlyList<T> rows, Func<T, bool> matches)
    {
        return string.Join(",", rows.Select((row, i) => Result(row) is { } result ? $"{i}{result}" : null).OfType<string>());

        string? Result(T row)
        {
            try
            {
                return matches(row) ? "" : null;
            }
            catch (Exception e)
            {
                return $" throws {e.GetType()}";
            }
        }
    }

    private static void Error(JsonObject seen, Exception e)
    {
        seen["error type"] = e.GetType().ToString();
        seen["error message"] = e.Message;
        seen["error inner type"] = e.InnerException?.GetType().ToString();
        seen["error data"] = e switch
        {
            ParsingException x => $"property={x.PropertyName} type={x.TargetType} value={x.Value} line={x.Line} column={x.Column}",
            QueryKitParsingException x => $"reason={x.Reason} operator={x.Operator}",
            UnknownFilterPropertyException x => $"property={x.PropertyName}",
            SortParsingException x => $"property={x.PropertyName}",
            PreventedPropertyException x => $"property={x.PropertyName}",
            _ => null
        };
    }

    /// <param name="large">What a list that is large enough for compiled code gives, for the second file of the working side.</param>
    private static void Write<T>(string id, string kind, string input, JsonObject seen, string? large = null, bool compiled = false)
    {
        id = $"{id} <{typeof(T).Name}> {kind}: {(input.Length > 300 ? $"{input[..300]}... ({input.Length})" : input)}";
        lock (Ids)
        {
            var count = Ids[id] = Ids.GetValueOrDefault(id) + 1;
            var line = new JsonObject
            {
                ["id"] = count == 1 ? id : $"{id} #{count}", ["type"] = typeof(T).Name, ["kind"] = kind, ["input"] = input, ["seen"] = seen
            };
            Out.WriteLine(line.ToJsonString(Readable));
#if WORKING
            if (large is not null)
                seen["rows of ApplyQueryKitFilter"] = large;
            line["compiled"] = compiled;
            LargeOut.WriteLine(line.ToJsonString(Readable));
#endif
            Written++;
        }
    }
}

/// <summary>Prints what Expression.ToString() leaves out and a query provider reads: node types, declaring types, constant types, and list items.</summary>
internal sealed class TreeText : ExpressionVisitor
{
    private readonly StringBuilder _text = new();

    public static string Of(Expression? expression)
    {
        var printer = new TreeText();
        printer.Visit(expression);
        return printer._text.ToString();
    }

    public override Expression? Visit(Expression? node)
    {
        if (node is null)
            return null;

        _text.Append('(').Append(node.NodeType).Append(' ').Append(node.Type);
        _text.Append(node switch
        {
            ConstantExpression c => $" {Value(c.Value)}",
            // A field of a captured object is a query parameter
            MemberExpression { Expression: ConstantExpression } m => $" {m.Member.Name} = {Value(Expression.Lambda<Func<object>>(Expression.Convert(m, typeof(object))).Compile(true)())}",
            MemberExpression m => $" {m.Member.DeclaringType}.{m.Member.Name}",
            MethodCallExpression c => $" {c.Method.DeclaringType}.{c.Method}",
            BinaryExpression b => $" {b.Method}{(b.IsLiftedToNull ? " lifted" : "")}",
            UnaryExpression u => $" {u.Method}",
            NewExpression n => $" {n.Constructor}",
            ParameterExpression p => $" {p.Name}",
            _ => ""
        });
        if (node is not MemberExpression { Expression: ConstantExpression })
            base.Visit(node);
        _text.Append(')');
        return node;
    }

    private static string Value(object? value) => value switch
    {
        null => "null",
        string s => $"\"{s}\"",
        IEnumerable list => $"[{string.Join(", ", list.Cast<object?>().Select(Value))}]",
        DateTime d => $"{d:O}",
        DateTimeOffset d => $"{d:O}",
        TimeOnly t => $"{t:O}",
        _ => $"{Convert.ToString(value, CultureInfo.InvariantCulture)}:{value.GetType()}"
    };
}
