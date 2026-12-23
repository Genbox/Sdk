namespace Genbox.Sdk.Roles.Tests;

public sealed class NamingTests
{
    private static readonly string[] Names = ["AssemblyName", "RootNamespace", "PackageId"];

    [Fact]
    public void BenchmarkProject_WithSiblingLibrary_KeepsFileNameAndSeesInternals()
    {
        using SdkRepository repository = new SdkRepository();
        string library = repository.AddProject("MyLibrary", "Library");
        string benchmarks = repository.AddProject("MyLibrary.Benchmarks", "Benchmark");

        Evaluation evaluation = repository.Evaluate(benchmarks, Names, ["ProjectReference", "PackageReference"]);

        Assert.Equal([library], evaluation.Identities("ProjectReference"));
        Assert.True(string.IsNullOrEmpty(Assert.Single(evaluation.Items["PackageReference"], item => item["Identity"] == "BenchmarkDotNet").GetValueOrDefault("PrivateAssets")));

        // BenchmarkDotNet looks for a project file with the name of the assembly.
        Assert.Equal("MyLibrary.Benchmarks", evaluation["AssemblyName"]);
        Assert.Equal("Genbox.MyLibrary.Benchmarks", evaluation["RootNamespace"]);
        Assert.Contains("MyLibrary.Benchmarks", repository.Evaluate(library, Names, ["InternalsVisibleTo"]).Identities("InternalsVisibleTo"));
    }

    [Theory]
    [InlineData("MyLibrary", "Genbox.MyLibrary")]
    [InlineData("genbox.MyLibrary", "genbox.MyLibrary")]
    public void Library_WithOrWithoutPrefix_HasPublicPrefixOnce(string project, string expected)
    {
        using SdkRepository repository = new SdkRepository();
        string path = repository.AddProject(project, "Library");

        Evaluation evaluation = repository.Evaluate(path, Names);
        Assert.All(Names, name => Assert.Equal(expected, evaluation[name]));
    }

    [Fact]
    public void RootNamespace_NameWithDashesAndSpaces_IsAValidIdentifier()
    {
        using SdkRepository repository = new SdkRepository();
        Evaluation evaluation = repository.Evaluate(repository.AddProject("My-Tool App", "Console"), Names);

        Assert.Equal("Genbox.My-Tool App", evaluation["AssemblyName"]);
        Assert.Equal("Genbox.My_Tool_App", evaluation["RootNamespace"]);
    }

    [Fact]
    public void TestProject_WithoutASibling_HasNoProjectReference()
    {
        using SdkRepository repository = new SdkRepository();
        Evaluation evaluation = repository.Evaluate(repository.AddProject("Standalone.Tests", "Test"), [], ["ProjectReference"]);

        Assert.Empty(evaluation.Identities("ProjectReference"));
    }
}