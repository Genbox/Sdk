using System.Diagnostics;
using System.Globalization;
using System.Text;
using Genbox.Sdk.Builder.Execution;

namespace Genbox.Sdk.Builder.Reporting;

// One invocation's results. No report is loaded from an earlier run.
internal sealed class BuildSummary
{
    private const int MaxDiagnostics = 20;
    private readonly List<string> _diagnostics = [];
    private readonly Lock _diagnosticsLock = new Lock();
    private readonly List<string> _reports = [];
    private readonly Dictionary<BuildStage, StageResult> _stages = [];
    private readonly long _started = Stopwatch.GetTimestamp();

    public void Measure(BuildStage stage, Action action)
    {
        long start = Stopwatch.GetTimestamp();
        bool succeeded = false;

        try
        {
            action();
            succeeded = true;
        }
        finally
        {
            _stages.Add(stage, new StageResult(Stopwatch.GetElapsedTime(start), succeeded));
        }
    }

    public void AddReport(string markdown) => _reports.Add(markdown.TrimEnd());

    // Process output arrives on reader threads.
    public void ObserveDiagnostic(string line)
    {
        ReadOnlySpan<char> text = line.AsSpan().TrimStart();
        if (!text.StartsWith("error ", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("error:", StringComparison.OrdinalIgnoreCase)
                                                                           && !text.Contains(": error ", StringComparison.OrdinalIgnoreCase))
            return;

        lock (_diagnosticsLock)
        {
            if (_diagnostics.Count < MaxDiagnostics && !_diagnostics.Contains(line, StringComparer.Ordinal))
                _diagnostics.Add(line);
        }
    }

    public string Render(string action, IEnumerable<BuildStage> plannedStages, int exitCode, string? error = null)
    {
        StringBuilder report = new StringBuilder();
        report.Append("## Build: ").AppendLine(Markdown.Cell(action));
        report.AppendLine();
        report.AppendLine(CultureInfo.InvariantCulture, $"**{(exitCode == 0 ? "Succeeded" : "Failed")}** · {Seconds(Stopwatch.GetElapsedTime(_started))} s · Exit code: {exitCode}");
        report.AppendLine();
        report.AppendLine("| Stage | Result | Duration (s) |");
        report.AppendLine("| --- | --- | ---: |");

        foreach (BuildStage stage in plannedStages)
        {
            StageResult? result = _stages.GetValueOrDefault(stage);
            string duration = result == null ? "—" : Seconds(result.Duration);
            report.AppendLine(CultureInfo.InvariantCulture, $"| {stage} | {Status(result)} | {duration} |");
        }

        if (error != null)
            report.AppendLine().Append("**Error:** ").AppendLine(Markdown.Cell(error));

        if (exitCode != 0)
        {
            lock (_diagnosticsLock)
            {
                foreach (string diagnostic in _diagnostics)
                    report.AppendLine().AppendLine(Markdown.Cell(diagnostic));
            }
        }

        foreach (string markdown in _reports)
            report.AppendLine().AppendLine(markdown);

        return report.ToString().TrimEnd();
    }

    private static string Status(StageResult? result) => result switch
    {
        null => "Not run",
        { Succeeded: true } => "Succeeded",
        _ => "Failed"
    };

    private static string Seconds(TimeSpan duration) => duration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);

    private sealed record StageResult(TimeSpan Duration, bool Succeeded);
}