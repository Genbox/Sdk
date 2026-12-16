using System.Text.Json;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;

namespace Genbox.Sdk.Builder.Infrastructure;

internal sealed class DotNetService(BuildSession run, Action<IReadOnlyList<string>>? execute = null, Func<IReadOnlyList<string>, string>? capture = null)
{
    private readonly HashSet<BuildRequest> _built = [];
    private readonly Func<IReadOnlyList<string>, string> _capture = capture ?? (arguments => run.Process.Capture("dotnet", arguments, run.Root));
    private readonly Action<IReadOnlyList<string>> _dotnet = execute ?? (arguments => run.Process.Run("dotnet", arguments, run.Root));
    private int _logNumber;
    public IReadOnlyDictionary<string, string> MSBuildProperties { get; } = BuildProperties(run);
    private string[] PropertyArguments => field ??= MSBuildProperties.Select(property => Property(property.Key, property.Value)).ToArray();

    private bool NeedsCleanBuild => _built.Count == 0 && (run.IsCi || run.ReleaseValidation);

    private static Dictionary<string, string> BuildProperties(BuildSession run)
    {
        Dictionary<string, string> properties = new Dictionary<string, string>(run.Options.Properties, StringComparer.OrdinalIgnoreCase);
        if (run.IsCi)
            properties.TryAdd("RestoreLockedMode", "true");

        if (run.Options.ContinuousIntegration)
            properties.TryAdd("ContinuousIntegrationBuild", "true");

        return properties;
    }

    public IEnumerable<string> BuildOptions(string? framework = null) => ["--configuration", run.Configuration, .. framework == null ? [] : (string[])["--framework", framework], .. PropertyArguments];

    public void BuildSolutions()
    {
        foreach (ResolvedAction<Solution> solution in run.Plan.Solutions)
            Build(solution.Path);
    }

    public void Build(string project, string? framework = null)
    {
        BuildRequest request = new BuildRequest(project, framework);
        if (_built.Contains(request))
            return;

        List<string> arguments = ["build", project, .. BuildOptions(framework)];

        if (NeedsCleanBuild)
            arguments.Add("--no-incremental");

        arguments.AddRange(BinaryLog(project, framework ?? "build"));
        _dotnet(arguments);
        _built.Add(request);
    }

    // The arguments are those of Microsoft Testing Platform, which global.json selects.
    public void TestAll()
    {
        string[] coverage = run.Options.Coverage ? ["--coverage", "--coverage-output-format", "cobertura"] : [];

        foreach (ResolvedAction<Test> action in run.Plan.Tests)
        {
            // A standalone CI run needs a clean first build. Subsequent projects can build during test.
            bool separateBuild = NeedsCleanBuild;
            if (separateBuild)
                Build(action.Path);

            string[] options = separateBuild ? ["--no-build", "--no-restore"] : BinaryLog(action.Path, "test");
            string output = run.ResultsDirectory(action);
            _dotnet(["test", "--project", action.Path, .. options, .. BuildOptions(), "--results-directory", output, "--report-trx", .. coverage]);
        }
    }

    // For a solution, MSBuild selects the projects for both build and pack using the same configuration.
    public void Pack(string solution, string output) => _dotnet(["pack", solution, "--no-build", "--no-restore", .. BuildOptions(), "--output", output, .. BinaryLog(solution, "pack"), Property("_GenboxRecordAssets", "true")]);

    public (string TargetFileName, string PackageId) Publish(string project, string? framework, string output)
    {
        BuildRequest request = new BuildRequest(project, framework);
        if (NeedsCleanBuild)
            Build(project, framework);

        string[] options = _built.Contains(request) ? ["--no-build", "--no-restore"] : [];
        Dictionary<string, string> properties = QueryProperties(
            ["publish", project, .. options, .. BuildOptions(framework), "--output", output, .. BinaryLog(project, "publish")],
            ["TargetFileName", "PackageId"]);

        _built.Add(request);
        return (properties["TargetFileName"], properties["PackageId"]);
    }

    private Dictionary<string, string> QueryProperties(List<string> arguments, IReadOnlyList<string> names)
    {
        if (names.Count < 2)
            throw new ArgumentException("MSBuild returns JSON for two or more properties.", nameof(names));

        arguments.Add("-getProperty:" + string.Join(',', names));
        string json = _capture(arguments);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement values = document.RootElement.GetProperty("Properties");
        return names.ToDictionary(name => name, name => values.GetProperty(name).GetString() ?? "", StringComparer.Ordinal);
    }

    internal static string Property(string name, string value)
    {
        // MSBuild splits unescaped semicolons and commas into further properties.
        string escaped = value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
        return $"--property:{name}={escaped}";
    }

    public string[] BinaryLog(string project, string step)
    {
        if (!run.Options.Binlog)
            return [];

        string directory = Path.Combine(run.Output, "logs");
        Directory.CreateDirectory(directory);

        // Projects in different directories and builds for different frameworks can share a filename.
        _logNumber++;
        return ["-bl:" + Path.Combine(directory, $"{_logNumber:D3}-{Path.GetFileName(project)}-{step}.binlog")];
    }

    private readonly record struct BuildRequest(string Path, string? Framework)
    {
        public bool Equals(BuildRequest other) => BuildFiles.PathComparer.Equals(Path, other.Path) && StringComparer.OrdinalIgnoreCase.Equals(Framework, other.Framework);

        public override int GetHashCode() => HashCode.Combine(BuildFiles.PathComparer.GetHashCode(Path),
            Framework == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Framework));
    }
}