using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Reporting;

internal sealed class TestReport
{
    private const int MaxFailures = 50;
    private readonly List<TestFailure> _failures = [];
    private readonly List<string> _rows = [];
    private int _failureCount;
    private bool _valid = true;

    internal IEnumerable<string> Annotations => _failures.Select(failure => failure.Annotation());

    public static void Write(BuildSession run, bool testsPassed)
    {
        try
        {
            new TestReport().WriteResults(run);
        }
        catch (Exception error) when (!testsPassed)
        {
            // Preserve the original test failure.
            Console.Error.WriteLine($"Test reporting failed: {error.Message}");
        }
    }

    private void WriteResults(BuildSession run)
    {
        List<string> coverage = [];

        foreach (ResolvedAction<Test> action in run.Plan.Tests)
        {
            string project = Path.GetRelativePath(run.Root, action.Path).Replace('\\', '/');
            string directory = run.ResultsDirectory(action);
            ReadProject(project, ResultFiles(directory, "*.trx").Order(StringComparer.Ordinal).ToArray());
            if (run.Options.Coverage)
                coverage.AddRange(ResultFiles(directory, "*.cobertura.xml"));
        }

        run.Summary.AddReport(Render());

        if (CiEnvironment.IsGitHubActions)
        {
            foreach (string annotation in Annotations)
                Console.Error.WriteLine(annotation);
        }

        if (run.Options.Coverage)
            CoverageReport.Write(run, coverage.Order(StringComparer.Ordinal).ToArray());

        if (!_valid)
            throw new InvalidOperationException("One or more TRX reports are missing or unreadable. See the test summary.");
    }

    private static IEnumerable<string> ResultFiles(string directory, string pattern) => Directory.Exists(directory) ? Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories) : [];

    private void ReadProject(string project, string[] files)
    {
        // A test run that writes no report cannot show that its tests ran.
        if (files.Length == 0)
        {
            _valid = false;
            AddMissingRow(project, "No test report");
        }

        foreach (string file in files)
        {
            string label = files.Length == 1 ? project : $"{project} ({Path.GetFileNameWithoutExtension(file)})";

            try
            {
                Add(XElement.Load(file), label);
            }
            catch (Exception error) when (error is XmlException or IOException or UnauthorizedAccessException)
            {
                _valid = false;
                Console.Error.WriteLine($"Cannot read {file}: {error.Message}");
                AddMissingRow(label, $"Unreadable report: {Path.GetFileName(file)}");
            }
        }
    }

    private void AddMissingRow(string label, string reason) => _rows.Add($"| {Markdown.Cell(label)} | {Markdown.Cell(reason)} | — | — | — | — | — |");

    internal void Add(XElement root, string label)
    {
        XNamespace ns = root.Name.Namespace;
        XElement? summary = root.Element(ns + "ResultSummary");
        XElement? counters = summary?.Element(ns + "Counters");
        string Count(string name) => counters?.Attribute(name)?.Value ?? "—";

        // Count every failure across all TRX files, but keep details only for the ones we display.
        foreach (XElement test in root.Descendants(ns + "UnitTestResult").Where(test => test.Attribute("outcome")?.Value == "Failed"))
        {
            _failureCount++;
            if (_failureCount > MaxFailures)
                continue;

            string message = test.Element(ns + "Output")?.Element(ns + "ErrorInfo")?.Element(ns + "Message")?.Value ?? "No error message.";
            _failures.Add(new TestFailure(test.Attribute("testName")?.Value ?? "Unnamed test", message.Trim()));
        }

        string outcome = summary?.Attribute("outcome")?.Value ?? "Unknown";
        string duration = Duration(root.Element(ns + "Times"));
        _rows.Add($"| {Markdown.Cell(label)} | {Markdown.Cell(outcome)} | {duration} | {Count("total")} | {Count("passed")} | {Count("failed")} | {Count("notExecuted")} |");
    }

    internal string Render()
    {
        List<string> lines =
        [
            "## Tests", "",
            "| Test run | Result | Duration | Total | Passed | Failed | Skipped |",
            "| --- | --- | ---: | ---: | ---: | ---: | ---: |",
            .. _rows
        ];

        if (_failureCount > 0)
        {
            string heading = _failureCount > MaxFailures ? $"### Failed tests (first {MaxFailures} of {_failureCount})" : "### Failed tests";
            lines.AddRange(["", heading]);
            foreach (TestFailure failure in _failures)
                lines.AddRange(["", $"**{Markdown.Cell(failure.Name)}**", "", Markdown.Cell(failure.Message)]);
        }

        return string.Join('\n', lines);
    }

    private static string Duration(XElement? times)
    {
        if (!Time(times?.Attribute("start")?.Value, out DateTimeOffset start) || !Time(times?.Attribute("finish")?.Value, out DateTimeOffset finish))
            return "—";

        return (finish - start).TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + " s";
    }

    private static bool Time(string? value, out DateTimeOffset time) => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time);
}