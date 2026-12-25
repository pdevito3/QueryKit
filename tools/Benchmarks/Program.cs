using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using Benchmarks;

switch (args)
{
    case ["cpu", var side]:
        CpuTime.Measure(side);
        return;
    case ["report", var path]:
        CpuTime.Report(path);
        return;
}

// BenchmarkDotNet builds this project once for each job, and Side picks the QueryKit of that build.
// The reflection ban exempts the SDK's own files only in QueryKit/obj, and BenchmarkDotNet builds in another folder.
var job = args.Contains("--short") ? Job.ShortRun : Job.Default;
var config = DefaultConfig.Instance
    .AddDiagnoser(MemoryDiagnoser.Default)
    .HideColumns("Arguments", "IterationCount", "LaunchCount", "WarmupCount", "Error")
    .AddJob(job.WithMsBuildArguments("/p:Side=v1").WithId("v1").AsBaseline())
    .AddJob(job.WithMsBuildArguments("/p:Side=working", "/p:TreatWarningsAsErrors=false").WithId("working"));
var summaries = BenchmarkSwitcher.FromAssembly(typeof(FilterBenchmarks).Assembly).Run([.. args.Where(x => x != "--short")], config).ToList();
if (summaries.Count == 0 || summaries.Any(x => x.HasCriticalValidationErrors || x.Reports.IsEmpty || x.Reports.Any(report => !report.Success)))
{
    Console.Error.WriteLine("A benchmark has no result");
    Environment.ExitCode = 1;
}
