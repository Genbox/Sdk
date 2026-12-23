namespace Genbox.Sdk.Roles.Tests;

// The version comes from Version here. MinVer supplies it in a real build and needs a restore.
public sealed class PublicApiTests
{
    private const string Tracked = """
                                   <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                                   <ItemGroup><AdditionalFiles Include="PublicAPI.Shipped.txt;PublicAPI.Unshipped.txt" /></ItemGroup>
                                   """;

    [Theory]
    [InlineData("<IsPackable>false</IsPackable>", true)]
    [InlineData("<IncludeAnalyzers>false</IncludeAnalyzers>", false)]
    public void Library_WithoutPackagingOrAnalyzers_IsNotTracked(string setting, bool otherAnalyzers)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("MyLibrary", "Library", SdkRepository.DefaultBody + $"<PropertyGroup>{setting}</PropertyGroup>");
        Evaluation result = Track(repository, project, "1.0.0");

        Assert.Equal("false", result["_TrackPublicApi"]);
        Assert.DoesNotContain("Microsoft.CodeAnalysis.PublicApiAnalyzers", result.Identities("PackageReference"));
        Assert.Equal(otherAnalyzers, result.Identities("PackageReference").Contains("Meziantou.Analyzer", StringComparer.Ordinal));
    }

    [Fact]
    public void Library_BeforeVersionOne_BuildsWithoutApiFiles()
    {
        using SdkRepository repository = new SdkRepository();
        Evaluation evaluation = Track(repository, repository.AddProject("MyLibrary", "Library"), "0.99.99-beta.1");

        Assert.Equal(0, evaluation.ExitCode);
        Assert.Equal("false", evaluation["_TrackPublicApi"]);
    }

    [Fact]
    public void Library_FromVersionOneWithApiFiles_IsTracked()
    {
        using SdkRepository repository = new SdkRepository();
        Evaluation evaluation = Track(repository, repository.AddProject("MyLibrary", "Library", Tracked), "1.0.0");

        Assert.Equal(0, evaluation.ExitCode);
        Assert.Equal("true", evaluation["_TrackPublicApi"]);
    }

    [Theory]
    [InlineData("1.0.0")]
    [InlineData("1.0.0-rc.1")]
    public void Library_FromVersionOne_RequiresApiFiles(string version)
    {
        using SdkRepository repository = new SdkRepository();
        Evaluation evaluation = Track(repository, repository.AddProject("MyLibrary", "Library"), version);

        Assert.NotEqual(0, evaluation.ExitCode);
        Assert.Contains($"Version {version} requires public API tracking", evaluation.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Library_TrackingDisabledInLocalTargets_KeepsDocumentationAndOtherAnalyzers()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.targets", "<Project><PropertyGroup><EnablePublicApiTracking>false</EnablePublicApiTracking></PropertyGroup></Project>");
        string project = repository.AddProject("Sample", "Library");
        Evaluation result = repository.Evaluate(project, ["_GenboxApiEnabled", "_TrackPublicApi", "WarningsAsErrors"], ["PackageReference"],
            "-t:ConfigurePublicApi", "-p:IncludeMinVer=false", "-p:Version=1.0.0");

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.NotEqual("true", result["_GenboxApiEnabled"]);
        Assert.Equal("false", result["_TrackPublicApi"]);
        Assert.Contains("CS1591", result["WarningsAsErrors"].Split(';'));
        Assert.Contains("Meziantou.Analyzer", result.Identities("PackageReference"));
        Assert.DoesNotContain("Microsoft.CodeAnalysis.PublicApiAnalyzers", result.Identities("PackageReference"));
    }

    private static Evaluation Track(SdkRepository repository, string project, string version) => repository.Evaluate(project, ["_TrackPublicApi"], ["PackageReference"], "-t:ConfigurePublicApi", "-p:IncludeMinVer=false", "-p:Version=" + version);
}