namespace Benchmarks;

using System.Globalization;
using System.Runtime.InteropServices;

/// <summary>
/// A short run for a loaded machine. It reads the CPU time of this thread, so time that other processes take does not count.
/// One process measures one side and prints one line for each benchmark. The report joins the processes of both sides.
/// </summary>
internal static partial class CpuTime
{
    private const int Batches = 9;
    private static object? _sink;

    public static void Measure(string side)
    {
        var sort = new SortBenchmarks();
        Print(side, "SortToExpressions", "sort", sort.SortToExpressions);
        Print(side, "Sort10", "sort", () => sort.Sort10());
        Print(side, "Sort1000", "sort", () => sort.Sort1000());
        Print(side, "Sort20000", "sort", () => sort.Sort20000());
        foreach (var filter in FilterBenchmarks.Filters)
        {
            var filters = new FilterBenchmarks { Filter = filter };
            Print(side, "StringToExpression", filter.Name, filters.StringToExpression);
            Print(side, "FirstRow", filter.Name, () => filters.FirstRow());
            Print(side, "Rows1000", filter.Name, () => filters.Rows1000());
            Print(side, "Rows20000", filter.Name, () => filters.Rows20000());
            Print(side, "Rows100000", filter.Name, () => filters.Rows100000());
        }
    }

    public static void Report(string path)
    {
        var lines = File.ReadLines(path).Select(x => x.Split('\t'))
            .Select(x => (Side: x[0], Benchmark: x[1], Filter: x[2], Time: double.Parse(x[3], CultureInfo.InvariantCulture), Bytes: long.Parse(x[4], CultureInfo.InvariantCulture)));
        Console.WriteLine("Median CPU time of one call in us [lowest-highest process median], and bytes for one call");
        Console.WriteLine($"{"benchmark",-19} {"filter",-11} {"v1 us",38} {"working us",38} {"v1 B",9} {"working B",9} {"time",7} {"bytes",7}");
        foreach (var row in lines.GroupBy(x => (x.Benchmark, x.Filter)))
        {
            var (v1, working) = (Side(row, "v1"), Side(row, "working"));
            Console.WriteLine($"{row.Key.Benchmark,-19} {row.Key.Filter,-11} {v1.Text,38} {working.Text,38} {v1.Bytes,9} {working.Bytes,9} {working.Time / v1.Time,6:F2}x {(double)working.Bytes / v1.Bytes,6:F2}x");
        }

        static (double Time, long Bytes, string Text) Side(IEnumerable<(string Side, string, string, double Time, long Bytes)> row, string side)
        {
            var processes = row.Where(x => x.Side == side).OrderBy(x => x.Time).ToList();
            var median = processes[processes.Count / 2].Time;
            return (median, processes[processes.Count / 2].Bytes, $"{median:F2} [{processes[0].Time:F2}-{processes[^1].Time:F2}] n={processes.Count}");
        }
    }

    private static void Print(string side, string benchmark, string filter, Func<object> run)
    {
        // The JIT optimizes on another thread after a pause without new code, so the warm-up runs and pauses in turns
        var (start, calls) = (0L, 0L);
        for (var warmUp = 0; warmUp < 6; warmUp++)
        {
            Thread.Sleep(200);
            start = Nanoseconds();
            for (calls = 0; Nanoseconds() - start < 150_000_000; calls++)
                _sink = run();
        }

        var perBatch = Math.Max(1, calls / 2);
        var times = new double[Batches];
        for (var batch = 0; batch < Batches; batch++)
        {
            start = Nanoseconds();
            for (var i = 0L; i < perBatch; i++)
                _sink = run();
            times[batch] = (Nanoseconds() - start) / 1_000.0 / perBatch;
        }

        Array.Sort(times);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
            _sink = run();
        bytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 100;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{side}\t{benchmark}\t{filter}\t{times[Batches / 2]:F4}\t{bytes}"));
    }

    private static long Nanoseconds()
    {
        // CLOCK_THREAD_CPUTIME_ID
        var clock = OperatingSystem.IsMacOS() ? 16 : OperatingSystem.IsLinux() ? 3 : throw new PlatformNotSupportedException("The CPU time of a thread needs macOS or Linux.");
        if (ClockGetTime(clock, out var time) != 0)
            throw new InvalidOperationException("clock_gettime failed");
        return time.Seconds * 1_000_000_000 + time.Nanoseconds;
    }

    [LibraryImport("libc", EntryPoint = "clock_gettime")]
    private static partial int ClockGetTime(int clock, out TimeSpec time);

    private struct TimeSpec
    {
        public long Seconds;
        public long Nanoseconds;
    }
}
