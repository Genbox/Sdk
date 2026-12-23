namespace Genbox.Sdk.Roles.Tests;

public sealed class RepositoryConfigurationTests
{
    private const string CoverageExclusion = "System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverageAttribute";

    [Fact]
    public void CustomAfterDirectoryBuildProps_FromCommandLine_PreservesSdkDefaults()
    {
        using SdkRepository repository = new SdkRepository();
        string custom = repository.AddFile("Custom.props", "<Project><PropertyGroup><AssemblyNamePrefix>Example.</AssemblyNamePrefix></PropertyGroup></Project>");
        string project = repository.AddProject("My-Tool", "Console");
        Evaluation result = repository.Evaluate(project, ["AssemblyNamePrefix", "AssemblyName", "RootNamespace", "TreatWarningsAsErrors", "CheckForOverflowUnderflow"], null,
            "-p:CustomAfterDirectoryBuildProps=" + custom, "-p:ContinuousIntegrationBuild=true", "-p:Configuration=Debug");

        Assert.Equal("Example.", result["AssemblyNamePrefix"]);
        Assert.Equal("Example.My-Tool", result["AssemblyName"]);
        Assert.Equal("Example.My_Tool", result["RootNamespace"]);
        Assert.Equal("true", result["TreatWarningsAsErrors"]);
        Assert.Equal("true", result["CheckForOverflowUnderflow"]);
    }

    [Fact]
    public void CoverageExclusion_AlreadyDeclared_IsNotDuplicated()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.props", $"""<Project><ItemGroup><AssemblyAttribute Include="{CoverageExclusion}" /></ItemGroup></Project>""");
        string project = repository.AddProject("Sample", "Test");
        Evaluation result = repository.Evaluate(project, [], ["AssemblyAttribute"]);

        Assert.Single(result.Identities("AssemblyAttribute"), name => name == CoverageExclusion);
    }

    [Fact]
    public void TargetFramework_SetExplicitly_PreventsDefaultFramework()
    {
        using SdkRepository repository = new SdkRepository();
        string single = repository.AddProject("Single", "Console", "<PropertyGroup><TargetFramework>net9.0</TargetFramework></PropertyGroup>");
        Assert.Equal("net9.0", repository.Evaluate(single, ["TargetFramework"])["TargetFramework"]);

        string multi = repository.AddProject("Multi", "Console", "<PropertyGroup><TargetFrameworks>net9.0;net10.0</TargetFrameworks></PropertyGroup>");
        Evaluation frameworks = repository.Evaluate(multi, ["TargetFramework", "TargetFrameworks"]);
        Assert.Empty(frameworks["TargetFramework"]);
        Assert.Equal("net9.0;net10.0", frameworks["TargetFrameworks"]);
    }

    [Theory]
    [InlineData("Src/Directory.Build.props")]
    [InlineData(null)]
    public void AssemblyName_ExplicitShortName_IsPreserved(string? propsFile)
    {
        using SdkRepository repository = new SdkRepository();
        const string names = "<PropertyGroup><AssemblyName>Sample</AssemblyName><RootNamespace>Sample</RootNamespace></PropertyGroup>";
        if (propsFile != null)
            repository.AddFile(propsFile, $"<Project>{names}</Project>");

        string project = repository.AddProject("Sample", "Console", propsFile == null ? SdkRepository.DefaultBody + names : SdkRepository.DefaultBody);
        Evaluation result = repository.Evaluate(project, ["AssemblyName", "RootNamespace"]);

        Assert.Equal("Sample", result["AssemblyName"]);
        Assert.Equal("Sample", result["RootNamespace"]);
    }

    [Fact]
    public void GeneratedReferences_DisabledBySwitch_AreOmitted()
    {
        using SdkRepository repository = new SdkRepository();
        string library = repository.AddProject("Sample", "Library");
        string tests = repository.AddProject("Sample.Tests", "Test");
        Evaluation subject = repository.Evaluate(library, [], ["InternalsVisibleTo"], "-p:IncludeInternalsVisibleTo=false");
        Evaluation consumer = repository.Evaluate(tests, [], ["ProjectReference"], "-p:IncludeBaseProject=false");

        Assert.Empty(subject.Identities("InternalsVisibleTo"));
        Assert.Empty(consumer.Identities("ProjectReference"));
    }

    [Fact]
    public void LocalFiles_PropsProjectAndTargets_ApplyInOrder()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.props", "<Project><PropertyGroup><Order>Shared</Order><AssemblyNamePrefix>Example.</AssemblyNamePrefix></PropertyGroup></Project>");
        repository.AddFile("Src/Directory.Build.targets", """
                                                          <Project>
                                                            <PropertyGroup><Order>$(Order)-Targets</Order></PropertyGroup>
                                                            <ItemGroup><PackageReference Remove="SharpSource" /></ItemGroup>
                                                          </Project>
                                                          """);

        string bans = repository.AddFile("Src/BannedSymbols.txt", "T:System.Console");
        string readme = repository.AddFile("README.md", "# Library");
        string project = repository.AddProject("Sample", "Library", SdkRepository.DefaultBody + "<PropertyGroup><Order>$(Order)-Project</Order></PropertyGroup>");
        Evaluation result = repository.Evaluate(project, ["Order", "AssemblyName", "PackageReadmeSource"], ["PackageReference", "AdditionalFiles"], "-p:RepositoryRoot=" + repository.Root);

        Assert.Equal("Shared-Project-Targets", result["Order"]);
        Assert.Equal("Example.Sample", result["AssemblyName"]);
        Assert.Equal(readme, Path.GetFullPath(result["PackageReadmeSource"]));
        Assert.DoesNotContain("SharpSource", result.Identities("PackageReference"));
        Assert.Contains(bans, result.Items["AdditionalFiles"].Select(file => file["FullPath"]));
        Assert.Equal(2, result.Items["AdditionalFiles"].Count(file => file["Filename"] == "BannedSymbols"));
    }

    [Theory]
    [InlineData("Console", "Custom.My-App")]
    [InlineData("Benchmark", "My-App")]
    public void LocalProps_WithNamingAndDefaults_RunBeforeDotNetDefaults(string role, string expectedAssembly)
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.props", """
                                                        <Project>
                                                          <PropertyGroup Condition="'$(AssemblyName)$(RootNamespace)' == ''">
                                                            <AssemblyNamePrefix>Custom.</AssemblyNamePrefix>
                                                            <TreatWarningsAsErrors>false</TreatWarningsAsErrors>
                                                            <CheckForOverflowUnderflow>false</CheckForOverflowUnderflow>
                                                          </PropertyGroup>
                                                        </Project>
                                                        """);

        string project = repository.AddProject("My-App", role);
        Evaluation result = repository.Evaluate(project, ["AssemblyName", "RootNamespace", "TreatWarningsAsErrors", "CheckForOverflowUnderflow"], null,
            "-p:Configuration=Debug", "-p:ContinuousIntegrationBuild=true");

        Assert.Equal(expectedAssembly, result["AssemblyName"]);
        Assert.Equal("Custom.My_App", result["RootNamespace"]);
        Assert.Equal("false", result["TreatWarningsAsErrors"]);
        Assert.Equal("false", result["CheckForOverflowUnderflow"]);
    }

    [Fact]
    public void PackageReference_FromProjectOrSdk_KeepsItsOwnPrivateAssets()
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", SdkRepository.DefaultBody + """
                                                                                                <ItemGroup>
                                                                                                  <PackageReference Include="MinVer" Version="1.2.3" />
                                                                                                  <PackageReference Include="SonarAnalyzer.CSharp" Version="4.5.6" PrivateAssets="compile" />
                                                                                                  <SdkPackageReference Include="Local.Dependency" Version="1.0.0" />
                                                                                                </ItemGroup>
                                                                                                """);

        Evaluation result = repository.Evaluate(project, ["SdkRole"], ["PackageReference"]);
        IReadOnlyList<IReadOnlyDictionary<string, string>> references = result.Items["PackageReference"];
        IReadOnlyDictionary<string, string> minVer = Assert.Single(references, item => item["Identity"] == "MinVer");
        Assert.Equal("1.2.3", minVer["Version"]);
        Assert.True(string.IsNullOrEmpty(minVer.GetValueOrDefault("PrivateAssets")));
        Assert.True(string.IsNullOrEmpty(Assert.Single(references, item => item["Identity"] == "Local.Dependency").GetValueOrDefault("PrivateAssets")));
        Assert.Equal("compile", Assert.Single(references, item => item["Identity"] == "SonarAnalyzer.CSharp")["PrivateAssets"]);
        Assert.Equal("all", Assert.Single(references, item => item["Identity"] == "Meziantou.Analyzer")["PrivateAssets"]);
    }

    [Fact]
    public void SdkRole_ChangedByProject_FailsBuild()
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Console", SdkRepository.DefaultBody + "<PropertyGroup><SdkRole>Library</SdkRole></PropertyGroup>");
        Evaluation result = repository.Evaluate(project, [], null, "-t:_GenboxValidateRole");

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("SdkRole is set by the project SDK", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Benchmark", "net10.0", "Exe", false, true, true)]
    [InlineData("Console", "net10.0", "Exe", false, false, false)]
    [InlineData("Example", "net10.0", "Exe", false, false, true)]
    [InlineData("Library", "", "Library", true, true, false)]
    [InlineData("SourceGenerator", "netstandard2.0", "Library", true, false, false)]
    [InlineData("Test", "net10.0", "Exe", false, true, true)]
    [InlineData("Web", "net10.0", "Exe", false, false, false)]
    public void Role_WithEmptyProject_HasExpectedDefaults(string role, string framework, string output, bool packable, bool hasRoleConfig, bool excludedFromCoverage)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Standalone", role, "");
        Evaluation result = repository.Evaluate(project,
            ["SdkRole", "TargetFramework", "OutputType", "IsPackable", "IncludeMinVer", "GenerateDocumentationFile"],
            ["ProjectReference", "AssemblyAttribute", "PackageReference", "GlobalAnalyzerConfigFiles"], "-p:Version=2.0.0");

        Assert.Equal(role, result["SdkRole"]);
        Assert.Equal(framework, result["TargetFramework"]);
        Assert.Equal(output, result["OutputType"]);
        Assert.Empty(result.Identities("ProjectReference"));
        Assert.Equal(excludedFromCoverage ? 1 : 0, result.Identities("AssemblyAttribute").Count(name => name == CoverageExclusion));

        string[] packages = result.Identities("PackageReference").ToArray();
        string expectedPackaging = packable ? "true" : "false";
        Assert.Equal(expectedPackaging, result["IsPackable"]);
        Assert.Equal(expectedPackaging, result["IncludeMinVer"]);

        Assert.Equal(packable, packages.Contains("MinVer", StringComparer.Ordinal));
        Assert.Equal(role == "Library", packages.Contains("Microsoft.CodeAnalysis.PublicApiAnalyzers", StringComparer.Ordinal));
        Assert.Equal(role == "Library", result["GenerateDocumentationFile"] == "true");

        string[] configs = result.Items["GlobalAnalyzerConfigFiles"].Select(item => item["Filename"] + item["Extension"])
                                 .Where(name => name.StartsWith("Genbox.Sdk", StringComparison.Ordinal)).ToArray();

        string[] expected = hasRoleConfig ? [$"Genbox.Sdk.{role}.globalconfig", "Genbox.Sdk.globalconfig"] : ["Genbox.Sdk.globalconfig"];
        Assert.Equal(expected, configs);
    }

    [Fact]
    public void CentralPackageFile_InRepositoryRoot_OptsInAndSuppliesVersions()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Directory.Packages.props", """<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include="MinVer" Version="1.2.3" /></ItemGroup></Project>""");
        Evaluation result = repository.Evaluate(repository.AddProject("Sample", "Library"), ["CentralPackageVersionsFileImported", "ManagePackageVersionsCentrally"], ["PackageVersion", "PackageReference"]);

        Assert.Equal("true", result["CentralPackageVersionsFileImported"]);
        Assert.Equal("true", result["ManagePackageVersionsCentrally"]);
        Assert.Equal("1.2.3", Assert.Single(result.Items["PackageVersion"], item => item["Identity"] == "MinVer")["Version"]);
        Assert.Contains(result.Items["PackageVersion"], item => item["Identity"] == "Meziantou.Analyzer");
        IReadOnlyDictionary<string, string> reference = Assert.Single(result.Items["PackageReference"], item => item["Identity"] == "MinVer");
        Assert.True(string.IsNullOrEmpty(reference.GetValueOrDefault("Version")));
        Assert.Equal("all", reference["PrivateAssets"]);
    }
}