using System.Diagnostics;
using QueryKit.ParserCheck;

// Usage: ParserCheck [scope name]. Exits with 1 when a property does not hold or a number of texts is not the expected one.
#if COUNTED
Console.WriteLine("Counted build: properties a, b (with the pooled arrays), and d");
#else
if (args is ["v1", ..])
{
    return V1Proof.Run(args.ElementAtOrDefault(1)) ? 0 : 1;
}

Console.WriteLine("Real build: properties a, b, and c");
#endif

var scopes = Scopes.All.Where(x => args.Length == 0 || args[0] == x.Name).ToList();
if (scopes.Count == 0)
{
    Console.WriteLine($"FAIL there is no scope '{args[0]}'");
    return 1;
}

var red = scopes.Count(x => !Runner.Run(x));
Console.WriteLine($"{(red == 0 ? "PASS" : "FAIL")}: {scopes.Count} scopes, {Runner.Texts:N0} texts, {red} red, {Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:F0} s of CPU time");
return red == 0 ? 0 : 1;
