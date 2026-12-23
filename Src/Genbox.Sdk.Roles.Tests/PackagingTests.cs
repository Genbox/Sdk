namespace Genbox.Sdk.Roles.Tests;

public sealed class PackagingTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PackageOutputPath_WithAndWithoutBuilderStaging_IsIsolatedOnlyForStaging(bool staging)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library");
        string output = Path.Combine(repository.Root, "packages");
        Evaluation result = repository.Evaluate(project, ["PackageOutputPath"], null, "-p:PackageOutputPath=" + output, "-p:_GenboxRecordAssets=" + staging);
        Assert.Equal(0, result.ExitCode);
        string actual = Path.GetFullPath(result["PackageOutputPath"]);
        if (staging)
            Assert.StartsWith(Path.Combine(output, "Sample-"), actual, StringComparison.Ordinal);
        else
            Assert.Equal(output, actual);
    }
}