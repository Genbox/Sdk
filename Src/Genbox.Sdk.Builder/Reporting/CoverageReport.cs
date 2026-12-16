using System.Xml;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Palmmedia.ReportGenerator.Core;

namespace Genbox.Sdk.Builder.Reporting;

internal static class CoverageReport
{
    private static string Destination(BuildSession run) => Path.Combine(run.Output, "coverage");

    public static void Clear(BuildSession run) => BuildFiles.DeleteOwned(Destination(run), run.Output);

    public static void Write(BuildSession run, string[] reports)
    {
        if (reports.Length == 0)
            throw new InvalidOperationException($"No Cobertura reports in {run.TestResults}.");

        // ReportGenerator can log a parse error and still return success.
        foreach (string report in reports)
            Validate(report);

        string directory = Destination(run);
        Console.Error.WriteLine($"Generating the coverage report from {reports.Length} Cobertura files in {directory}");
        ReportConfiguration configuration = new ReportConfiguration(reports, directory, [run.Root], null, ["Html", "MarkdownSummary"], [], [], [], [], "Warning", null);

        // ReportGenerator writes its own diagnostics to Console.Out.
        TextWriter stdout = Console.Out;

        try
        {
            Console.SetOut(Console.Error);
            if (!new Generator().GenerateReport(configuration))
                throw new InvalidOperationException("ReportGenerator failed to create the coverage report.");
        }
        finally
        {
            Console.SetOut(stdout);
        }

        string summary = File.ReadAllText(Path.Combine(directory, "Summary.md"));
        if (string.IsNullOrWhiteSpace(summary) || new FileInfo(Path.Combine(directory, "index.html")) is not { Exists: true, Length: > 0 })
            throw new InvalidOperationException("ReportGenerator produced an incomplete coverage report.");

        run.Summary.AddReport(summary);
    }

    private static void Validate(string report)
    {
        try
        {
            using XmlReader reader = XmlReader.Create(report, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
            reader.MoveToContent();
            if (reader.LocalName != "coverage")
                throw new InvalidOperationException($"Expected a Cobertura coverage document in {report}.");

            reader.Skip();
            reader.MoveToContent();
        }
        catch (XmlException error)
        {
            throw new InvalidOperationException($"Invalid Cobertura report {report}: {error.Message}", error);
        }
    }
}