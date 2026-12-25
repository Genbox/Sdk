using System.Text.Json;
using Genbox.Sdk.Builder.Configuration;

namespace Genbox.Sdk.Builder.Infrastructure;

// The dotnet commands of one run. Later commands reuse the projects that the run has already built.
internal sealed class DotNetService(IProcessRunner process, CommandLine options, string root, string output)
{
    private static readonly string[] ReuseBuild = ["--no-build", "--no-restore"];
    private readonly HashSet<BuildRequest> _built = [];
    private readonly bool _cleanFirstBuild = options.ValidateRelease || CiEnvironment.IsCi(options.ContinuousIntegration);
    private int _logNumber;

    public IReadOnlyDictionary<string, string> MSBuildProperties { get; } = BuildProperties(options);
    private string[] PropertyArguments => field ??= MSBuildProperties.Select(property => Property(property.Key, property.Value)).ToArray();

    private bool NeedsCleanBuild => _cleanFirstBuild && _built.Count == 0;

    public void Build(string project, string? framework = null)
    {
        BuildRequest request = new BuildRequest(project, framework);
        if (_built.Contains(request))
            return;

        string[] clean = NeedsCleanBuild ? ["--no-incremental"] : [];
        Execute(["build", project, .. BuildOptions(framework), .. clean, .. BinaryLog(project, framework ?? "build")]);
        _built.Add(request);
    }

    // The arguments are those of Microsoft Testing Platform, which global.json selects.
    public void Test(string project, string results)
    {
        string[] coverage = options.Coverage ? ["--coverage", "--coverage-output-format", "cobertura"] : [];
        Execute(["test", "--project", project, .. BuildInsideCommand(project, "test"), .. BuildOptions(), "--results-directory", results, "--report-trx", .. coverage]);
    }

    public void Run(string project, bool buildFirst, IEnumerable<string> arguments)
    {
        if (buildFirst)
            Build(project);

        process.Run("dotnet", ["run", "--project", project, .. BuildInsideCommand(project, "run"), .. BuildOptions(), "--", .. arguments], Path.GetDirectoryName(project)!);
    }

    // For a solution, MSBuild selects the projects for both build and pack using the same configuration.
    public void Pack(string solution, string destination) => Execute(["pack", solution, .. ReuseBuild, .. BuildOptions(), "--output", destination, .. BinaryLog(solution, "pack"), Property("_GenboxRecordAssets", "true")]);

    public (string TargetFileName, string PackageId) Publish(string project, string? framework, string destination)
    {
        string[] reuse = PrepareBuild(project, framework) ? ReuseBuild : [];

        // MSBuild returns JSON only for two or more properties.
        string json = process.Capture("dotnet", ["publish", project, .. reuse, .. BuildOptions(framework), "--output", destination, .. BinaryLog(project, "publish"), "-getProperty:TargetFileName,PackageId"], root);
        _built.Add(new BuildRequest(project, framework));

        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement properties = document.RootElement.GetProperty("Properties");
        return (properties.GetProperty("TargetFileName").GetString() ?? "", properties.GetProperty("PackageId").GetString() ?? "");
    }

    internal static string Property(string name, string value)
    {
        // MSBuild splits unescaped semicolons and commas into further properties.
        string escaped = value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal).Replace(",", "%2C", StringComparison.Ordinal);
        return $"--property:{name}={escaped}";
    }

    private void Execute(IEnumerable<string> arguments) => process.Run("dotnet", arguments, root);

    // A command builds its own project and logs that build, unless the run already has a build to reuse.
    private string[] BuildInsideCommand(string project, string step) => PrepareBuild(project, null) ? ReuseBuild : BinaryLog(project, step);

    // Returns whether the run has built the project. Only the build command supports the clean first build of a CI or release run.
    private bool PrepareBuild(string project, string? framework)
    {
        if (NeedsCleanBuild)
            Build(project, framework);

        return _built.Contains(new BuildRequest(project, framework));
    }

    private IEnumerable<string> BuildOptions(string? framework = null) => ["--configuration", options.Configuration, .. framework == null ? [] : (string[])["--framework", framework], .. PropertyArguments];

    private string[] BinaryLog(string project, string step)
    {
        if (!options.Binlog)
            return [];

        string directory = Path.Combine(output, "logs");
        Directory.CreateDirectory(directory);

        // Projects in different directories and builds for different frameworks can share a filename.
        _logNumber++;
        return ["-bl:" + Path.Combine(directory, $"{_logNumber:D3}-{Path.GetFileName(project)}-{step}.binlog")];
    }

    private static Dictionary<string, string> BuildProperties(CommandLine options)
    {
        Dictionary<string, string> properties = new Dictionary<string, string>(options.Properties, StringComparer.OrdinalIgnoreCase);
        if (CiEnvironment.IsCi(options.ContinuousIntegration))
            properties.TryAdd("RestoreLockedMode", "true");

        if (options.ContinuousIntegration)
            properties.TryAdd("ContinuousIntegrationBuild", "true");

        return properties;
    }

    private readonly record struct BuildRequest(string Path, string? Framework)
    {
        public bool Equals(BuildRequest other) => BuildFiles.PathComparer.Equals(Path, other.Path) && StringComparer.OrdinalIgnoreCase.Equals(Framework, other.Framework);

        public override int GetHashCode() => HashCode.Combine(BuildFiles.PathComparer.GetHashCode(Path),
            Framework == null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Framework));
    }
}