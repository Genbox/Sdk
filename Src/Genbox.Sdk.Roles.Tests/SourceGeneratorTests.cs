namespace Genbox.Sdk.Roles.Tests;

public sealed class SourceGeneratorTests
{
    private const string Compiler = "Microsoft.CodeAnalysis.CSharp";
    private const string Analyzer = "Microsoft.CodeAnalysis.Analyzers";

    [Theory]
    [InlineData("Build", "<TargetFramework>net8.0</TargetFramework><IsPackable>false</IsPackable>")]
    [InlineData("Build", "<TargetFrameworks>netstandard2.0;net8.0</TargetFrameworks>")]
    [InlineData("Pack", "<TargetFramework>netstandard2.1</TargetFramework>")]
    [InlineData("Pack", "<TargetFrameworks>netstandard2.0</TargetFrameworks>")]
    public void BuildAndPack_WithoutTargetFrameworkNetStandard20_Fail(string target, string settings)
    {
        using SdkRepository repository = new SdkRepository();
        string generator = repository.AddProject("Sample", "SourceGenerator", $"<PropertyGroup>{settings}</PropertyGroup>");
        Evaluation result = repository.Evaluate(generator, [], null, "-t:" + target, "-p:NoBuild=" + (target == "Pack"));

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("Source generators require TargetFramework=netstandard2.0", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void IncludeAnalyzers_Disabled_KeepsCompilerReference()
    {
        using SdkRepository repository = new SdkRepository();
        string generator = repository.AddProject("Sample", "SourceGenerator", "<PropertyGroup><IncludeAnalyzers>false</IncludeAnalyzers></PropertyGroup>");
        Evaluation result = repository.Evaluate(generator, ["RunAnalyzersDuringBuild"], ["PackageReference"]);

        Assert.Equal("false", result["RunAnalyzersDuringBuild"]);
        Assert.Contains(Compiler, result.Identities("PackageReference"));
        Assert.DoesNotContain(Analyzer, result.Identities("PackageReference"));
        Assert.DoesNotContain("Meziantou.Analyzer", result.Identities("PackageReference"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pack_WithOrWithoutPdb_IncludesGeneratorAndAdjacentPdb(bool symbols)
    {
        using SdkRepository repository = new SdkRepository();
        string generator = repository.AddProject("Sample", "SourceGenerator", "");
        string assembly = repository.Evaluate(generator, ["TargetPath"])["TargetPath"];
        Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);
        File.WriteAllText(assembly, "");
        if (symbols)
            File.WriteAllText(Path.ChangeExtension(assembly, ".pdb"), "");

        Evaluation result = repository.Evaluate(generator, [], ["None"], "-t:_GenboxPackSourceGenerator");
        string[] files = result.Items["None"].Where(item => item.GetValueOrDefault("PackagePath") == "analyzers/dotnet/cs")
                               .Select(item => item["FullPath"]).ToArray();

        Assert.Equal(symbols ? [assembly, Path.ChangeExtension(assembly, ".pdb")] : new[] { assembly }, files);
    }

    [Fact]
    public void SourceGenerator_EmptyProject_IsPackableRoslynComponent()
    {
        using SdkRepository repository = new SdkRepository();
        string generator = repository.AddProject("Sample", "SourceGenerator", "");
        Evaluation result = repository.Evaluate(generator, [
            "IsRoslynComponent", "EnforceExtendedAnalyzerRules",
            "DevelopmentDependency", "IncludeBuildOutput", "SuppressDependenciesWhenPacking"
        ], ["PackageReference", "InternalsVisibleTo"]);

        Assert.Equal("true", result["IsRoslynComponent"]);
        Assert.Equal("true", result["EnforceExtendedAnalyzerRules"]);
        Assert.Equal("true", result["DevelopmentDependency"]);
        Assert.Equal("false", result["IncludeBuildOutput"]);
        Assert.Equal("true", result["SuppressDependenciesWhenPacking"]);
        IReadOnlyDictionary<string, string> compiler = Assert.Single(result.Items["PackageReference"], item => item["Identity"] == Compiler);
        Assert.Equal("4.14.0", compiler["Version"]);
        Assert.Equal("all", compiler["PrivateAssets"]);
        Assert.Equal("all", Assert.Single(result.Items["PackageReference"], item => item["Identity"] == Analyzer)["PrivateAssets"]);
        Assert.Contains("Genbox.Sample.Tests", result.Identities("InternalsVisibleTo"));
        Assert.Contains("Sample.Benchmarks", result.Identities("InternalsVisibleTo"));
    }

    [Fact]
    public void SourceGenerator_WithRepositorySettings_UsesCompilerVersionAndDisablesPackaging()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.props", """
                                                        <Project>
                                                          <PropertyGroup Condition="'$(SdkRole)' == 'SourceGenerator'">
                                                            <IsPackable>false</IsPackable>
                                                            <EnforceExtendedAnalyzerRules>false</EnforceExtendedAnalyzerRules>
                                                          </PropertyGroup>
                                                          <ItemGroup Condition="'$(SdkRole)' == 'SourceGenerator'">
                                                            <PackageReference Include="Microsoft.CodeAnalysis.CSharp" Version="4.12.0" PrivateAssets="all" />
                                                          </ItemGroup>
                                                        </Project>
                                                        """);

        string generator = repository.AddProject("Sample", "SourceGenerator", "<PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>");
        Evaluation result = repository.Evaluate(generator, ["IsPackable", "EnforceExtendedAnalyzerRules"], ["PackageReference"], "-t:_GenboxValidateSourceGeneratorFramework");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("false", result["IsPackable"]);
        Assert.Equal("false", result["EnforceExtendedAnalyzerRules"]);
        Assert.DoesNotContain("MinVer", result.Identities("PackageReference"));
        Assert.Equal("4.12.0", Assert.Single(result.Items["PackageReference"], item => item["Identity"] == Compiler)["Version"]);
    }

    [Fact]
    public void SuppressDependencies_DevelopmentDependencyDisabled_IsFalseUnlessOverridden()
    {
        using SdkRepository repository = new SdkRepository();
        string generator = repository.AddProject("Sample", "SourceGenerator", "<PropertyGroup><DevelopmentDependency>false</DevelopmentDependency></PropertyGroup>");
        Evaluation result = repository.Evaluate(generator, ["SuppressDependenciesWhenPacking", "IncludeBuildOutput"]);

        Assert.Equal("false", result["SuppressDependenciesWhenPacking"]);
        Assert.Equal("false", result["IncludeBuildOutput"]);

        Evaluation overridden = repository.Evaluate(generator, ["SuppressDependenciesWhenPacking"], null, "-p:SuppressDependenciesWhenPacking=true");
        Assert.Equal("true", overridden["SuppressDependenciesWhenPacking"]);
    }

    [Fact]
    public void TestProject_ExplicitAnalyzerReference_CanAlsoReferenceGeneratorAssembly()
    {
        using SdkRepository repository = new SdkRepository();
        string generator = repository.AddProject("Sample", "SourceGenerator", "");
        string consumer = repository.AddProject("Sample.Tests", "Test", SdkRepository.DefaultBody + """
                                                                                                    <ItemGroup>
                                                                                                      <ProjectReference Include="../Sample/./Sample.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="true" />
                                                                                                    </ItemGroup>
                                                                                                    """);

        Evaluation result = repository.Evaluate(consumer, [], ["ProjectReference"]);

        IReadOnlyDictionary<string, string> reference = Assert.Single(result.Items["ProjectReference"]);
        Assert.Equal(generator, reference["FullPath"]);
        Assert.Equal("true", reference["ReferenceOutputAssembly"]);
    }
}