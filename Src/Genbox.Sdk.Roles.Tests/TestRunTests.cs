using System.Text.Json;

namespace Genbox.Sdk.Roles.Tests;

public sealed class TestRunTests
{
    [Fact]
    public void TestProject_OnGitHubActions_FailsOnWarningsAndLeavesCollectionToBuilder()
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample.Tests", "Test");

        // Evaluate the SDK's publish defaults without requiring a restore.
        Evaluation ci = repository.Evaluate(project, ["TreatWarningsAsErrors"], ["_NoneWithTargetPath", "PackageReference"],
            "-p:GITHUB_ACTIONS=true", "-p:DesignTimeBuild=true", "-t:DefaultCopyToPublishDirectoryMetadata");

        Assert.Equal("true", ci["TreatWarningsAsErrors"]);
        string[] packages = ci.Identities("PackageReference").ToArray();
        Assert.Contains("Microsoft.Testing.Extensions.CodeCoverage", packages, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Microsoft.Testing.Extensions.TrxReport", packages, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("Microsoft.Testing.Extensions.CrashDump", packages, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("Microsoft.Testing.Extensions.HangDump", packages, StringComparer.OrdinalIgnoreCase);

        IReadOnlyDictionary<string, string> config = TestConfig(ci, "_NoneWithTargetPath");
        Assert.EndsWith(Path.Combine("Genbox.Sdk.Test", "Sdk", "testconfig.json"), config["FullPath"], StringComparison.Ordinal);
        Assert.Equal("Genbox.Sample.Tests.testconfig.json", config["TargetPath"]);
        Assert.Equal("IfDifferent", config["CopyToOutputDirectory"]);
        Assert.Equal("IfDifferent", config["CopyToPublishDirectory"]);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(config["FullPath"]));
        Assert.False(document.RootElement.TryGetProperty("commandLineOptions", out _));
        JsonElement filters = document.RootElement.GetProperty("codeCoverage").GetProperty("Configuration").GetProperty("CodeCoverage");
        Assert.True(filters.GetProperty("Sources").GetProperty("Exclude").GetArrayLength() > 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TestProject_OnGitHubActionsWithCiOptOut_DoesNotFailOnWarnings(bool useLocalProps)
    {
        using SdkRepository repository = new SdkRepository();
        if (useLocalProps)
            repository.AddFile("Src/Directory.Build.props", "<Project><PropertyGroup><ContinuousIntegrationBuild>false</ContinuousIntegrationBuild></PropertyGroup></Project>");

        string project = repository.AddProject("Sample.Tests", "Test");
        string[] args = useLocalProps ? ["-p:GITHUB_ACTIONS=true"] : ["-p:GITHUB_ACTIONS=true", "-p:ContinuousIntegrationBuild=false"];
        Evaluation local = repository.Evaluate(project, ["TreatWarningsAsErrors"], ["None"], args);

        Assert.Equal("false", local["TreatWarningsAsErrors"]);
        TestConfig(local);
    }

    [Fact]
    public void TestConfig_InProjectOnCi_ReplacesSdkDefault()
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample.Tests", "Test");
        string path = repository.AddFile("Src/Sample.Tests/testconfig.json", "{}");
        Evaluation ci = repository.Evaluate(project, [], ["None"], "-p:ContinuousIntegrationBuild=true");

        Assert.Equal(path, TestConfig(ci)["FullPath"]);
    }

    [Fact]
    public void TestProject_WithMultiTargetLibrary_ReferencesItAndKeepsOwnFramework()
    {
        using SdkRepository repository = new SdkRepository();
        string library = repository.AddProject("Sample", "Library", "<PropertyGroup><TargetFrameworks>netstandard2.0;net10.0</TargetFrameworks></PropertyGroup>");
        string tests = repository.AddProject("Sample.Tests", "Test");
        Evaluation subject = repository.Evaluate(library, ["TargetFrameworks", "RestorePackagesWithLockFile"], ["InternalsVisibleTo"]);
        Evaluation host = repository.Evaluate(tests, ["TargetFramework", "AssemblyName"], ["ProjectReference"]);

        Assert.Equal("netstandard2.0;net10.0", subject["TargetFrameworks"]);
        Assert.Equal("true", subject["RestorePackagesWithLockFile"]);
        Assert.Equal("net10.0", host["TargetFramework"]);
        Assert.Equal([library], host.Identities("ProjectReference"));
        Assert.Contains(host["AssemblyName"], subject.Identities("InternalsVisibleTo"));
    }

    private static IReadOnlyDictionary<string, string> TestConfig(Evaluation result, string itemName = "None") => Assert.Single(result.Items[itemName], item => Path.GetFileName(item["Identity"]) == "testconfig.json");
}