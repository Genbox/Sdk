using System.Xml.Linq;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Builder.Reporting;
using Genbox.Sdk.Tests;
using NuGet.Versioning;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ReportTests
{
    [Fact]
    public void Render_BenchmarkResults_IncludesTimingsAndAllocations()
    {
        string report = BenchmarkReport.Render("App", """
                                                      {
                                                        "Benchmarks": [
                                                          { "FullName": "Fast|Case", "Statistics": { "Mean": 15, "StandardError": 1.5 }, "Memory": { "BytesAllocatedPerOperation": 40 } }
                                                        ]
                                                      }
                                                      """);

        Assert.Contains("| Fast&#124;Case | 15.00 | 1.50 | 40 |", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "Benchmarks": [] }""")]
    [InlineData("""{ "Benchmarks": [{ "Statistics": null }] }""")]
    public void Render_BenchmarkWithoutMeasurements_Throws(string json) => Assert.Throws<InvalidOperationException>(() => BenchmarkReport.Render("App", json));

    [Fact]
    public void Write_BrokenCoverage_LeavesNoReport()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session("test", "--coverage");
        session.Prepare();
        string results = session.ResultsDirectory(Assert.Single(session.Plan.Tests));
        directory.Write(Path.Combine(results, "test.trx"), "<TestRun/>");
        directory.Write(Path.Combine(results, "broken.cobertura.xml"), "<coverage>");

        Assert.Throws<InvalidOperationException>(() => TestReport.Write(session, true));
        TestReport.Write(session, false);
        Assert.False(Directory.Exists(Path.Combine(session.Output, "coverage")));
    }

    [Fact]
    public void Write_CoverageOnlyFromOtherTests_Throws()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session("test", "--coverage", "--group", "live", "--name", "ProviderTests");
        string previous = directory.Write(Path.Combine(session.Output, "coverage", "index.html"));
        session.Prepare();
        directory.Write(Path.Combine(session.TestResults, "OtherLiveTests", "other.cobertura.xml"));

        Assert.False(File.Exists(previous));
        directory.Write(Path.Combine(session.TestResults, "ProviderTests", "test.trx"), "<TestRun/>");
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => TestReport.Write(session, true));
        Assert.Contains("No Cobertura", error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.GetDirectoryName(previous)));
    }

    [Fact]
    public void Describe_KindsOfDifferentLength_AlignsColumns()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("Lib.slnx", Package.Tool("Lib")), new PowerShellModule("Module/My.Module/My.Module.psd1") { Projects = ["Lib/Lib.csproj"] }];
        BuildConfiguration config = BuildConfiguration.List(directory.Root, settings);

        string[] rows = ActionReport.Describe(config).ToArray();
        Assert.Equal(3, rows.Length);
        string[][] columns = rows.Select(row => row.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
        Assert.Equal(["build", "Lib", "Lib.slnx"], columns[0]);
        Assert.Equal(["pack", "Lib", "Lib.slnx"], columns[1]);
        Assert.Equal(["powershell-module", "My.Module", Path.Combine("Module", "My.Module", "My.Module.psd1")], columns[2]);

        int nameStart = rows[0].IndexOf("Lib", StringComparison.Ordinal);
        int pathStart = rows[0].IndexOf("Lib.slnx", StringComparison.Ordinal);

        for (int i = 1; i < rows.Length; i++)
        {
            Assert.Equal(nameStart, rows[i].IndexOf(columns[i][1], StringComparison.Ordinal));
            Assert.Equal(pathStart, rows[i].IndexOf(columns[i][2], StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Cell_WithMarkupAndQuotes_EscapesMarkupAndPreservesQuotes() => Assert.Equal("&lt;A &amp; B&gt;&#124;<br>\"quoted\"", Markdown.Cell("<A & B>|\r\n\"quoted\""));

    [Fact]
    public void Write_MissingTestReport_ThrowsAndShowsConfiguredProject()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session("test");

        Assert.Throws<InvalidOperationException>(() => TestReport.Write(session, true));
        Assert.Contains("Tests/Tests.csproj | No test report |", session.Summary.Render(session.Action, session.Plan.Stages, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void Render_PrereleaseModule_MarksItUnpublishable()
    {
        string report = PowerShellModuleResult.Render(
        [
            new PowerShellModuleResult("My.Module", "1.2.3", null, 3, 100, ["manifest", "import"]),
            new PowerShellModuleResult("My|Module", "1.2.4-alpha1", "alpha1", 1, 50, ["manifest"])
        ]);

        Assert.StartsWith("## PowerShell modules", report, StringComparison.Ordinal);
        Assert.Contains("| My.Module | 1.2.3 | — | 3 | 100 | manifest, import | Yes |", report, StringComparison.Ordinal);
        Assert.Contains("| My&#124;Module | 1.2.4-alpha1 | alpha1 | 1 | 50 | manifest | No (prerelease) |", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Render_PackagesOfEachKind_ListsOnlyChecksThatRan()
    {
        PackageReport report = new PackageReport();
        PackageMetadata metadata = new PackageMetadata("Lib", new NuGetVersion(1, 0, 0), "net10.0");
        report.Add(metadata, 100, 50, Package.Library("Lib").Validation.Description);
        report.Add(metadata, 100, 50, Package.PrivateLibrary("Lib").Validation.Description);
        report.Add(metadata, 100, null, Package.Tool("Lib").Validation.Description);
        report.Add(metadata, 100, null, Package.SourceGenerator("Lib").Validation.Description);
        report.Add(metadata, 100, 50, null);

        string[] checks = report.Render().Split('\n').Skip(4).Select(row => row.Split('|')[^2].Trim()).ToArray();
        Assert.Equal([
            "metadata, optimization, XML documentation, Source Link",
            "metadata, optimization, XML documentation",
            "metadata, optimization",
            "metadata, optimization",
            "—"
        ], checks);
    }

    [Fact]
    public void Measure_FailedStage_ReportsOutcomesAndPreservesError()
    {
        BuildSummary summary = new BuildSummary();
        InvalidOperationException error = new InvalidOperationException("Failed to build");

        summary.Measure(BuildStage.Prepare, () => {});
        summary.ObserveDiagnostic("Program.cs(1,1): error CS0001: broken");
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => summary.Measure(BuildStage.Build, () => throw error)));
        string report = summary.Render("test", [BuildStage.Prepare, BuildStage.Build, BuildStage.Test], 1, error.Message);

        Assert.Contains("error CS0001", report, StringComparison.Ordinal);
        Assert.Contains("| Prepare | Succeeded |", report, StringComparison.Ordinal);
        Assert.Contains("| Build | Failed |", report, StringComparison.Ordinal);
        Assert.Contains("| Test | Not run |", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Annotation_MultilineFailure_StaysInOneWorkflowCommand()
    {
        string annotation = new TestFailure("A\nB", "100%\r\n::warning::failure").Annotation();

        Assert.Equal("::error title=Failed test::A%0AB — 100%25%0D%0A::warning::failure", annotation);
    }

    [Fact]
    public void Message_LongerThanLimit_IsTruncatedOnceForBothOutputs()
    {
        string message = new string('x', 1000);
        TestFailure failure = new TestFailure("Breaks", message + "extra");

        Assert.Equal(message + "…", failure.Message);
        Assert.EndsWith(message + "…", failure.Annotation(), StringComparison.Ordinal);
        Assert.Equal(message, new TestFailure("Breaks", message).Message);
    }

    [Fact]
    public void Render_ManyFailuresAcrossRuns_CapsFailures()
    {
        TestReport tests = new TestReport();
        XElement[] results = Enumerable.Range(0, 55).Select(index => new XElement("UnitTestResult",
            new XAttribute("outcome", "Failed"), new XAttribute("testName", $"Test{index}"))).ToArray();

        tests.Add(new XElement("TestRun", results.Take(30)), "First");
        tests.Add(new XElement("TestRun", results.Skip(30)), "Second");
        string report = tests.Render();

        Assert.Contains("first 50 of 55", report, StringComparison.Ordinal);
        Assert.Contains("**Test49**", report, StringComparison.Ordinal);
        Assert.DoesNotContain("**Test50**", report, StringComparison.Ordinal);
        string[] annotations = tests.Annotations.ToArray();
        Assert.Equal(50, annotations.Length);
        Assert.Contains("Test49", annotations[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void Render_RunWithFailure_SummarisesRunAndListsFailure()
    {
        XElement root = XElement.Parse("""
                                       <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
                                         <Times start="2026-01-01T10:00:00.000+00:00" finish="2026-01-01T10:00:02.500+00:00" />
                                         <Results>
                                           <UnitTestResult testName="Passes" outcome="Passed" />
                                           <UnitTestResult testName="Breaks" outcome="Failed"><Output><ErrorInfo><Message>Expected 'a' | got &lt;b&gt;</Message></ErrorInfo></Output></UnitTestResult>
                                         </Results>
                                         <ResultSummary outcome="Failed"><Counters total="2" passed="1" failed="1" notExecuted="0" /></ResultSummary>
                                       </TestRun>
                                       """);

        TestReport tests = new TestReport();
        tests.Add(root, "Src/App.Tests/App.Tests.csproj");
        string report = tests.Render();

        Assert.Contains("| Src/App.Tests/App.Tests.csproj | Failed | 2.5 s | 2 | 1 | 1 | 0 |", report, StringComparison.Ordinal);
        Assert.DoesNotContain("Passes", report, StringComparison.Ordinal);
        Assert.Contains("**Breaks**\n\nExpected 'a' &#124; got &lt;b&gt;", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_UnexpectedError_KeepsTypeAndStack()
    {
        Assert.Equal("Failed to build", BuilderHost.Describe(new InvalidOperationException("Failed to build"), true));

        KeyNotFoundException defect = Assert.Throws<KeyNotFoundException>(() => new Dictionary<string, string>()["missing"]);
        Assert.StartsWith("KeyNotFoundException: ", BuilderHost.Describe(defect, false), StringComparison.Ordinal);
        Assert.Contains(nameof(Describe_UnexpectedError_KeepsTypeAndStack), BuilderHost.Describe(defect, true), StringComparison.Ordinal);
    }

    [Fact]
    public void Write_UnreadableTestReport_StillReportsOtherFiles()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session("test");
        DirectoryInfo results = Directory.CreateDirectory(Path.Combine(session.TestResults, "Tests"));
        File.WriteAllText(Path.Combine(results.FullName, "a.trx"), "<TestRun>");
        File.WriteAllText(Path.Combine(results.FullName, "b.trx"), """<TestRun><ResultSummary outcome="Completed" /></TestRun>""");

        Assert.Throws<InvalidOperationException>(() => TestReport.Write(session, true));
        string report = session.Summary.Render(session.Action, session.Plan.Stages, 1);
        Assert.Contains("Unreadable report: a.trx", report, StringComparison.Ordinal);
        Assert.Contains("Tests.csproj (b) | Completed", report, StringComparison.Ordinal);
    }
}