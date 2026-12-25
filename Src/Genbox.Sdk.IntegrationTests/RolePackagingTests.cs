using System.IO.Compression;

namespace Genbox.Sdk.Roles.Tests;

public sealed class RolePackagingTests
{
    [Theory]
    [InlineData("", "README.md", "# Repository")]
    [InlineData("<PackageReadmeSource>Guide.md</PackageReadmeSource>", "Guide.md", "# Project")]
    [InlineData("<PackageReadmeSource>Guide.md</PackageReadmeSource><PackageReadmeFile>docs/README.md</PackageReadmeFile>", "docs/README.md", "# Project")]
    public void Pack_WithReadmeSettings_UsesConfiguredSourceAndDestination(string settings, string destination, string expected)
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("README.md", "# Repository");
        repository.AddFile("Src/Sample/Guide.md", "# Project");
        string library = repository.AddProject("Sample", "Library", SdkRepository.DefaultBody + $"<PropertyGroup>{settings}</PropertyGroup>");

        using ZipArchive package = Pack(repository, library);
        using StreamReader reader = new StreamReader(Assert.Single(package.Entries, entry => entry.FullName == destination).Open());
        Assert.Equal(expected, reader.ReadToEnd());
    }

    [Fact]
    public void Pack_WithoutRepositoryReadme_LeavesReadmeOut()
    {
        using SdkRepository repository = new SdkRepository();
        string library = repository.AddProject("Sample", "Library");
        using ZipArchive package = Pack(repository, library);
        Assert.DoesNotContain(package.Entries, entry => entry.Name == "README.md");
    }

    private static Evaluation RunPack(SdkRepository repository, string project) => repository.Evaluate(project, [], null, "-restore", "-t:Pack", "-p:IncludeAnalyzers=false", "-p:IncludeMinVer=false", "-p:NuGetAudit=false", "-p:PackageOutputPath=" + repository.Root);

    private static ZipArchive Pack(SdkRepository repository, string project)
    {
        Evaluation result = RunPack(repository, project);
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.DoesNotContain("MSB4011", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("NU5118", result.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(repository.Root, "project.assets.path")));
        return ZipFile.OpenRead(Assert.Single(Directory.EnumerateFiles(repository.Root, "*.nupkg")));
    }
}