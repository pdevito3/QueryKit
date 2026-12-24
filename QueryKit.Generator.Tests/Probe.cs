namespace QueryKit.Generator.Tests;

using System.Globalization;
using System.Linq.Expressions;
using Binding;
using Generated;
using Memory;
using Operators;
using Trees;

/// <summary>
/// Stands in for the binder and the two builders, which come later. A compiled app calls it to read generated metadata. Each
/// clause runs as steps and as an expression tree, and the two must agree.
/// </summary>
public static class Probe
{
    /// <summary>Prints how many rows pass, for example <c>Total &gt; 5 -> 2</c>.</summary>
    public static void Filter<T>(IEnumerable<T> rows, string path, string op, object? value)
        => Print($"{path} {op} {Text(value)}", () => Count(rows, path, op, value, all: false));

    /// <summary>As <see cref="Filter{T}"/>, for a clause that every item of the collection must pass, as in <c>%==</c>.</summary>
    public static void All<T>(IEnumerable<T> rows, string path, string op, object? value)
        => Print($"{path} %{op} {Text(value)}", () => Count(rows, path, op, value, all: true));

    /// <summary>Prints the number of items for each row, as the count operators read it.</summary>
    public static void Count<T>(IEnumerable<T> rows, string path)
        => Print("count " + path, () =>
        {
            var row = Expression.Parameter(typeof(T), "x");
            var (items, shape) = Read(QueryKitMetadata.Of<T>(), row, path.Split('.'));
            return string.Join(" ", rows.Select(Expression.Lambda<Func<T, int>>(shape.Item!.Count(items), row).Compile()));
        });

    /// <summary>Prints how many rows have a value that is in the list, as the in operator reads it.</summary>
    public static void In<T, V>(IEnumerable<T> rows, string path, params V[] values)
        => Print($"{path} ^^ [{string.Join(", ", values)}]", () =>
        {
            var row = Expression.Parameter(typeof(T), "x");
            var (value, shape) = Read(QueryKitMetadata.Of<T>(), row, path.Split('.'));
            var test = shape.Contains(Expression.Constant(values.ToList()), value);
            return rows.Count(Expression.Lambda<Func<T, bool>>(test, row).Compile()).ToString(CultureInfo.InvariantCulture);
        });

    /// <summary>Prints the values of <paramref name="path"/> in the order of a descending sort.</summary>
    public static void Sort<T>(IEnumerable<T> rows, string path)
        => Print("sort " + path, () =>
        {
            var row = Expression.Parameter(typeof(T), "x");
            TypeShape shape = QueryKitMetadata.Of<T>();
            Expression value = row;
            foreach (var name in path.Split('.'))
            {
                // A sort reads the members of a collection itself, and not of its items.
                var member = Find(shape, name);
                (value, shape) = (member.On(value), member.Shape);
            }

            var read = Expression.Lambda<Func<T, object?>>(Expression.Convert(value, typeof(object)), row).Compile();
            var sorted = path.Contains('.') ? rows.OrderByDescending(read) : Find(QueryKitMetadata.Of<T>(), path).SortKey().First(rows, true);
            return string.Join(" ", sorted.Select(item => Text(read(item))));
        });

    /// <summary>Prints the names that a filter can use.</summary>
    public static void Members<T>() => Members(typeof(T));

    public static void Members(Type type) => Print("members of " + type.Name, () => string.Join(" ", Names(QueryKitMetadata.Of(type))));

    public static IEnumerable<string> Names<T>() => Names(QueryKitMetadata.Of<T>());

    private static IEnumerable<string> Names(TypeShape shape) => shape.Members.Where(member => member.Exists).Select(member => member.Name).Distinct();

    /// <summary>Prints the names that a sort and arithmetic refuse.</summary>
    public static void Fields<T>()
        => Print("fields of " + typeof(T).Name, () => string.Join(" ", QueryKitMetadata.Of<T>().Members.Where(member => member.IsField).Select(member => member.Name)));

    /// <summary>Prints whether the type of a member can be null.</summary>
    public static void AllowsNull<T>(string name) => Print($"{name} allows null", () => Find(QueryKitMetadata.Of<T>(), name).AllowsNull.ToString());

    /// <summary>Prints the value that the text of a filter becomes.</summary>
    public static void Read<T>(string text)
        => Print($"read '{text}'", () => QueryKitMetadata.Of<T>().Read is { } read ? read(text, out var value) ? Text(value) : "refused" : "no reader");

    /// <summary>Prints the object that the string constructor makes, for <c>HasConversion&lt;string&gt;</c>.</summary>
    public static void Construct<T>(string text)
        => Print($"new {typeof(T).Name}('{text}')", () =>
        {
            if (QueryKitMetadata.Of<T>().FromText is not { } constructor)
            {
                return "no constructor";
            }

            var inTree = Expression.Lambda<Func<T>>(constructor.On(Expression.Constant(text))).Compile()();
            return Same(Text(constructor.Create(text)), Text(inTree));
        });

    /// <summary>Prints the result of an operator that the type of <paramref name="left"/> declares.</summary>
    public static void Operator<TLeft, TRight, TResult>(TLeft left, ExpressionType kind, TRight right)
        => Print($"{Text(left)} {kind} {Text(right)}", () =>
        {
            var op = QueryKitMetadata.Of<TLeft>().Operators.FirstOrDefault(op => op.Kind == kind && op.Left == typeof(TLeft) && op.Right == typeof(TRight));
            if (op is null)
            {
                return "no operator";
            }

            var inTree = Expression.Lambda<Func<TResult>>(op.On(Expression.Constant(left, typeof(TLeft)), Expression.Constant(right, typeof(TRight)))).Compile()();
            return Same(Text(op.Call(left, right)), Text(inTree));
        });

    public static void SoundsLike(Type context, string text)
        => Print($"{context.Name}.SoundsLike('{text}')", () =>
        {
            if (QueryKitMetadata.SoundsLike(context) is not { } method)
            {
                return "no method";
            }

            var inTree = Expression.Lambda<Func<object?>>(Expression.Convert(method.On(Expression.Constant(text)), typeof(object))).Compile()();
            return Same(Text(method.Call(text)), Text(inTree));
        });

    private static void Print(string question, Func<string> answer)
    {
        string text;
        try
        {
            text = answer();
        }
        catch (Exception e)
        {
            text = $"{e.GetType().Name}: {e.Message}";
        }

        Console.WriteLine($"{question} -> {text}");
    }

    private static MemberShape Find(TypeShape shape, string name) => shape.Find(name) ?? throw new InvalidOperationException($"unknown property {name}");

    private static string Count<T>(IEnumerable<T> rows, string path, string op, object? value, bool all)
    {
        var names = path.Split('.');
        var clause = new BoundClause(Operator(op), value);
        var shape = QueryKitMetadata.Of<T>();
        var step = Step(shape, names, clause, all);
        var tree = Tree<T>(shape, names, clause, all).Compile();
        var inMemory = rows.Count(row => step.Test(row));
        return Same(inMemory.ToString(CultureInfo.InvariantCulture), rows.Count(tree).ToString(CultureInfo.InvariantCulture));
    }

    private static Step Step(TypeShape shape, ReadOnlySpan<string> path, in BoundClause clause, bool all)
    {
        var member = Find(shape, path[0]);
        if (path.Length > 1)
        {
            return member.Through(Step(member.Shape.Item ?? member.Shape, path[1..], clause, all), all);
        }

        var isOnItems = clause.Value is not null && member.Shape.Item is not null;
        var step = isOnItems ? member.Shape.Item!.Test(clause) : member.Test(clause);
        return step is null ? throw new InvalidOperationException("no operator") : isOnItems ? member.Through(step, all) : step;
    }

    // Reads a path. A name after a collection reads a member of each item.
    private static (Expression Value, TypeShape Shape) Read(TypeShape shape, Expression value, string[] path)
    {
        TypeShape? item = null;
        foreach (var name in path)
        {
            var member = Find(item ?? shape, name);
            value = item is null ? member.On(value) : member.OnItems(value);
            shape = member.Shape;
            item = shape.Item ?? (item is null ? null : shape);
        }

        return (value, shape);
    }

    private static Expression<Func<T, bool>> Tree<T>(TypeShape shape, string[] path, BoundClause clause, bool all)
    {
        var row = Expression.Parameter(typeof(T), "x");
        var (value, last) = Read(shape, row, path);
        if (value.Type == last.Type && (last.Item is null || clause.Value is null))
        {
            return Expression.Lambda<Func<T, bool>>(Compare(last, value, clause), row);
        }

        var items = last.Item ?? last;
        var item = Expression.Parameter(items.Type, "z");
        var test = Compare(items, item, clause);
        return Expression.Lambda<Func<T, bool>>(all ? items.All(value, test, item) : items.Any(value, test, item), row);
    }

    private static Expression Compare(TypeShape shape, Expression left, BoundClause clause)
    {
        var kind = clause.Operator.Name switch
        {
            "==" => ExpressionType.Equal,
            "!=" => ExpressionType.NotEqual,
            ">" => ExpressionType.GreaterThan,
            "<" => ExpressionType.LessThan,
            ">=" => ExpressionType.GreaterThanOrEqual,
            _ => ExpressionType.LessThanOrEqual
        };
        var right = Expression.Constant(clause.Value, left.Type);
        var type = Nullable.GetUnderlyingType(left.Type) ?? left.Type;
        var op = (type == left.Type ? shape : QueryKitMetadata.Of(type)).Operators.FirstOrDefault(op => op.Kind == kind && op.Left == type && op.Right == type);
        return op?.On(left, right) ?? OperatorTemplates.Binary(kind, left, right);
    }

    // GetByOperatorString of v1 finds the operators by reflection, which a native app does not have.
    private static ComparisonOperator Operator(string op) => op switch
    {
        "==" => ComparisonOperator.EqualsOperator(),
        "!=" => ComparisonOperator.NotEqualsOperator(),
        ">" => ComparisonOperator.GreaterThanOperator(),
        "<" => ComparisonOperator.LessThanOperator(),
        ">=" => ComparisonOperator.GreaterThanOrEqualOperator(),
        "<=" => ComparisonOperator.LessThanOrEqualOperator(),
        _ => throw new ArgumentOutOfRangeException(nameof(op), op, null)
    };

    private static string Same(string direct, string inTree) => direct == inTree ? direct : $"{direct} directly, {inTree} in the tree";

    private static string Text(object? value) => value is null ? "null" : Convert.ToString(value, CultureInfo.InvariantCulture)!;
}
