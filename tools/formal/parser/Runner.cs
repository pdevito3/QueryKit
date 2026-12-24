namespace QueryKit.ParserCheck;

using System.Collections.Concurrent;

internal static class Runner
{
    // The same on each machine. The number does not change a result.
    private static readonly ParallelOptions Threads = new() { MaxDegreeOfParallelism = 4 };

    /// <summary>The texts of all scopes that ran.</summary>
    public static long Texts { get; private set; }

    /// <summary>
    /// Checks each text of the scope, step by step. It stops after the first step with a problem and reports the shortest text of that step,
    /// so the same code gives the same report each time.
    /// </summary>
    public static bool Run(Scope scope)
    {
        var total = new Sum();
        for (var step = 0; step < scope.Steps && total.Problem is null; step++)
        {
            Parallel.ForEach(
                Partitioner.Create(0, scope.TextsIn(step), 20_000),
                Threads,
                () => new Sum(),
                (range, _, sum) =>
                {
                    for (var i = range.Item1; i < range.Item2; i++)
                    {
                        var text = scope.Text(step, i);
                        sum.Add(text, Checker.Check(text, scope));
                    }

                    return sum;
                },
                sum =>
                {
                    lock (total)
                    {
                        total.Add(sum);
                    }
                });
        }

        Texts += total.Texts;
        var work = total.Work > 0 ? $", at most {total.Work:F1} reads for each character (limit {scope.ReadsPerCharacter})" : "";
        Console.WriteLine($"  {scope.Name}: {total.Texts:N0} texts, {total.Read:N0} read{work}");
        if (total.Problem is not null)
        {
            Console.WriteLine($"FAIL {total.Problem}\n     scope: {scope.Name}\n     text:  {total.Text}");
            return false;
        }

#if COUNTED
        // The real build runs after this one and shows the text that reads or not by mistake
        var isExpected = total.Texts == scope.Expected.Texts;
#else
        var isExpected = (total.Texts, total.Read) == scope.Expected;
#endif
        if (!isExpected)
        {
            Console.WriteLine($"FAIL scope: {scope.Name} expects {scope.Expected.Texts:N0} texts and {scope.Expected.Read:N0} read");
            return false;
        }

        return true;
    }

    private sealed class Sum
    {
        public long Texts { get; private set; }

        public long Read { get; private set; }

        public double Work { get; private set; }

        public string? Problem { get; private set; }

        public string? Text { get; private set; }

        public void Add(string text, Result result)
        {
            Texts++;
            Read += result.IsRead ? 1 : 0;
            Work = Math.Max(Work, result.Work);
            Keep(text, result.Problem);
        }

        public void Add(Sum other)
        {
            Texts += other.Texts;
            Read += other.Read;
            Work = Math.Max(Work, other.Work);
            Keep(other.Text, other.Problem);
        }

        private void Keep(string? text, string? problem)
        {
            if (problem is not null && (Text is null || (text!.Length, text).CompareTo((Text.Length, Text)) < 0))
            {
                (Text, Problem) = (text, problem);
            }
        }
    }
}
