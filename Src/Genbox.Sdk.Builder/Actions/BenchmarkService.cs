using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Reporting;
using static Genbox.Sdk.Builder.Infrastructure.BuildFiles;

namespace Genbox.Sdk.Builder.Actions;

internal sealed class BenchmarkService(BuildSession run)
{
    private readonly HashSet<string> _repeated = run.Plan.Benchmarks.CountBy(entry => entry.Path, PathComparer)
                                                    .Where(pair => pair.Value > 1).Select(pair => pair.Key).ToHashSet(PathComparer);

    internal string[] Options(DotNetService dotnet, string project)
    {
        if (!run.IsCi && !_repeated.Contains(project))
            return [.. dotnet.BuildOptions(), .. dotnet.BinaryLog(project, "run")];

        dotnet.Build(project);
        return ["--no-build", "--no-restore", .. dotnet.BuildOptions()];
    }

    public void Benchmark()
    {
        foreach (ResolvedAction<Benchmark> entry in run.Plan.Benchmarks)
        {
            string output = RecreateOwned(Path.Combine(run.Output, "benchmarks"), entry.Id);
            RunBenchmarks(entry, output);

            // BenchmarkDotNet writes no results directory when the filter matches no case.
            string results = Path.Combine(output, "results");
            string[] reports = Directory.Exists(results) ? Directory.GetFiles(results, "*-report-full-compressed.json") : [];
            if (reports.Length != 1)
                throw new InvalidOperationException($"Expected one joined BenchmarkDotNet JSON report in {results}, found {reports.Length}. Check that the filter matches a benchmark.");

            run.Summary.AddReport(BenchmarkReport.Render(entry.Id, File.ReadAllText(reports[0])));
        }
    }

    private void RunBenchmarks(ResolvedAction<Benchmark> entry, string output)
    {
        List<string> arguments = ["run", "--project", entry.Path, .. Options(run.DotNet, entry.Path), "--", "--filter", .. entry.Step.Filter];

        // BenchmarkDotNet already exports CSV, HTML and GitHub Markdown. Builder reads the joined JSON report.
        arguments.AddRange(["--artifacts", output, "--exporters", "json", "--memory", "--join", "--stopOnFirstError"]);
        run.Process.Run("dotnet", arguments, Path.GetDirectoryName(entry.Path)!);
    }
}