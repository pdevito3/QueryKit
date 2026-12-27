using System.Diagnostics;
using QueryKit.StepsCheck;

// Usage: StepsCheck [scope name]. Exits with 1 when a property does not hold or a number of cases is not the expected one.
var scopes = Scopes.All.Where(x => args.Length == 0 || args[0] == x.Name).ToList();
if (scopes.Count == 0)
{
    Console.WriteLine($"FAIL there is no scope '{args[0]}'");
    return 1;
}

var red = scopes.Count(scope => !Run(scope));
Console.WriteLine($"{(red == 0 ? "PASS" : "FAIL")}: {scopes.Count} scopes, {red} red, {Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:F0} s of CPU time");
return red == 0 ? 0 : 1;

static bool Run(Scope scope)
{
    var (trees, ways) = (0L, 0L);
    var faults = new List<(Tree Tree, string Fault)>();
    Parallel.ForEach(scope.Trees, new ParallelOptions { MaxDegreeOfParallelism = 4 }, tree =>
    {
        Interlocked.Increment(ref trees);
        string? fault;
        var waysOfTree = 0L;
        try
        {
            fault = Checker.Check(tree, scope.MaximumDepth, out waysOfTree);
        }
        catch (Exception e)
        {
            fault = $"FAIL a: {e.GetType().Name}: {e.Message}";
        }

        Interlocked.Add(ref ways, waysOfTree);
        if (fault is not null)
        {
            lock (faults)
            {
                faults.Add((tree, fault));
            }
        }
    });

    if (faults.Count > 0)
    {
        var (tree, fault) = faults.OrderBy(x => x.Tree.Clauses).ThenBy(x => x.Tree.ToString(), StringComparer.Ordinal).First();
        Console.WriteLine($"{fault}\n     scope: {scope.Name}, {faults.Count:N0} trees are red\n     tree:  {tree}");
        return false;
    }

    if ((trees, ways) != (scope.ExpectedTrees, scope.ExpectedWays))
    {
        Console.WriteLine($"FAIL: scope {scope.Name} expects {scope.ExpectedTrees:N0} trees and {scope.ExpectedWays:N0} ways, and it has {trees:N0} and {ways:N0}");
        return false;
    }

    Console.WriteLine($"ok   {scope.Name}: {trees:N0} trees, {ways:N0} ways");
    return true;
}
