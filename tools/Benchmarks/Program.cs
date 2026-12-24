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

// BenchmarkDotNet builds this project once for each job, and Side picks the QueryKit of that build
var job = args.Contains("--short") ? Job.ShortRun : Job.Default;
var config = DefaultConfig.Instance
    .AddDiagnoser(MemoryDiagnoser.Default)
    .HideColumns("Arguments", "IterationCount", "LaunchCount", "WarmupCount", "Error")
    .AddJob(job.WithMsBuildArguments("/p:Side=v1").WithId("v1").AsBaseline())
    .AddJob(job.WithMsBuildArguments("/p:Side=working").WithId("working"));
BenchmarkSwitcher.FromAssembly(typeof(FilterBenchmarks).Assembly).Run([.. args.Where(x => x != "--short")], config);
