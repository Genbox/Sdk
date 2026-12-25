using System.Globalization;

namespace Genbox.Sdk.Roles.Tests;

public sealed class SwitchTests
{
    [Theory]
    [InlineData("Release", null, "true", "true")]
    [InlineData("Debug", "Release", "false", "true")]
    [InlineData("Custom", null, "true", "")]
    public void BuildDefaults_ConfigurationSetByProject_UseEarlyValueForOverflowAndFinalForSourcePaths(string configuration, string? commandLine, string overflow, string sourcePaths)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", SdkRepository.DefaultBody + $"<PropertyGroup><Configuration>{configuration}</Configuration></PropertyGroup>");
        string[] args = commandLine == null ? ["-p:ContinuousIntegrationBuild=false"] : ["-p:ContinuousIntegrationBuild=false", "-p:Configuration=" + commandLine];
        Evaluation result = repository.Evaluate(project, ["CheckForOverflowUnderflow", "DeterministicSourcePaths"], null, args);

        Assert.Equal(overflow, result["CheckForOverflowUnderflow"]);
        Assert.Equal(sourcePaths, result["DeterministicSourcePaths"]);
    }

    [Theory]
    [InlineData("Src/Directory.Build.props")]
    [InlineData(null)]
    public void BuildDefaults_WithExplicitOverrides_PreserveThem(string? propsFile)
    {
        using SdkRepository repository = new SdkRepository();
        const string settings = """
                                <PropertyGroup>
                                  <CheckForOverflowUnderflow Condition="'$(Configuration)' == 'Debug'">false</CheckForOverflowUnderflow>
                                  <CheckForOverflowUnderflow Condition="'$(Configuration)' == 'Release'">true</CheckForOverflowUnderflow>
                                  <DeterministicSourcePaths>false</DeterministicSourcePaths>
                                </PropertyGroup>
                                """;

        if (propsFile != null)
            repository.AddFile(propsFile, $"<Project>{settings}</Project>");

        string project = repository.AddProject("Sample", "Library", propsFile == null ? SdkRepository.DefaultBody + settings : SdkRepository.DefaultBody);
        Evaluation debug = repository.Evaluate(project, ["CheckForOverflowUnderflow"], null, "-p:Configuration=Debug");
        Evaluation release = repository.Evaluate(project, ["CheckForOverflowUnderflow", "DeterministicSourcePaths"], null, "-p:Configuration=Release");

        Assert.Equal("false", debug["CheckForOverflowUnderflow"]);
        Assert.Equal("true", release["CheckForOverflowUnderflow"]);
        Assert.Equal("false", release["DeterministicSourcePaths"]);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public void Build_WithAndWithoutCi_DisablesNuGetAuditAndFailsOnWarningsOnlyInCi(string ci)
    {
        using SdkRepository repository = new SdkRepository();
        Evaluation evaluation = repository.Evaluate(repository.AddProject("MyTool", "Console"), ["NuGetAudit", "TreatWarningsAsErrors"], null, "-p:ContinuousIntegrationBuild=" + ci);

        Assert.Equal("false", evaluation["NuGetAudit"]);
        Assert.Equal(ci, evaluation["TreatWarningsAsErrors"]);
    }

    [Fact]
    public void ConfigureAwaitFody_CustomWeavers_LeavesReferencesAndWarningsToProject()
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", SdkRepository.DefaultBody + """
                                                                                                <PropertyGroup>
                                                                                                  <EnableConfigureAwaitFody>true</EnableConfigureAwaitFody>
                                                                                                  <WeaverConfiguration><Weavers><Other /></Weavers></WeaverConfiguration>
                                                                                                </PropertyGroup>
                                                                                                """);

        Evaluation result = repository.Evaluate(project, ["WeaverConfiguration", "NoWarn"], ["PackageReference"]);
        Assert.Contains("<Other", result["WeaverConfiguration"], StringComparison.Ordinal);
        Assert.DoesNotContain("CA2007", result["NoWarn"].Split(';'));
        Assert.DoesNotContain("Fody", result.Identities("PackageReference"));
        Assert.DoesNotContain("ConfigureAwait.Fody", result.Identities("PackageReference"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("<EnableConfigureAwaitFody>true</EnableConfigureAwaitFody>", true)]
    public void ConfigureAwaitFody_EnabledOrNot_ControlsContextCaptureAndCA2007(string setting, bool enabled)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", SdkRepository.DefaultBody + $"<PropertyGroup>{setting}</PropertyGroup>");
        Evaluation result = CompilerSettings(repository, project);

        Assert.Equal(enabled, result["NoWarn"].Split(';').Contains("CA2007"));
        Assert.Equal(enabled, result["WeaverConfiguration"].Contains("ContinueOnCapturedContext=\"false\"", StringComparison.Ordinal));

        foreach (string package in new[] { "Fody", "ConfigureAwait.Fody" })
        {
            if (enabled)
                Assert.Equal("all", Assert.Single(result.Items["PackageReference"], item => item["Identity"] == package)["PrivateAssets"]);
            else
                Assert.DoesNotContain(package, result.Identities("PackageReference"));
        }
    }

    [Theory]
    [InlineData("", "false")]
    [InlineData("<RuntimeIdentifier>win-x64</RuntimeIdentifier>", "true")]
    [InlineData("<UseAppHost>true</UseAppHost>", "true")]
    public void ConsoleTool_WithRuntimeOrExplicitSetting_UsesAppHost(string setting, string expected)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("MyTool", "Console", $"<PropertyGroup><TargetFramework>net10.0</TargetFramework><PackAsTool>true</PackAsTool>{setting}</PropertyGroup>");

        Assert.Equal(expected, repository.Evaluate(project, ["UseAppHost"])["UseAppHost"]);
    }

    [Fact]
    public void DirectoryBuildProps_WithConfiguration_SetsCompilerDefaults()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.props", """
                                                        <Project>
                                                          <PropertyGroup>
                                                            <Configuration>Release</Configuration>
                                                            <ContinuousIntegrationBuild>true</ContinuousIntegrationBuild>
                                                          </PropertyGroup>
                                                        </Project>
                                                        """);

        string project = repository.AddProject("Sample", "Library");
        Evaluation result = repository.Evaluate(project, ["CheckForOverflowUnderflow", "TreatWarningsAsErrors"]);

        Assert.Equal("false", result["CheckForOverflowUnderflow"]);
        Assert.Equal("true", result["TreatWarningsAsErrors"]);
    }

    [Theory]
    [InlineData("<IncludeVerify>true</IncludeVerify>", "OpenSource", null)]
    [InlineData("<IncludeVerify>true</IncludeVerify><Verify_SponsorshipExemptionUntil>2027-02</Verify_SponsorshipExemptionUntil>", "OpenSource", "2027-02")]
    [InlineData("", "", "")]
    public void IncludeVerify_InTestProject_AddsSetupAndDefaultsToOpenSource(string setting, string exemption, string? month)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample.Tests", "Test", $"<PropertyGroup><TargetFramework>net10.0</TargetFramework>{setting}</PropertyGroup>");
        Evaluation evaluation = repository.Evaluate(project, ["Verify_SponsorshipExemption", "Verify_SponsorshipExemptionUntil"], ["PackageReference", "Compile"], "-t:BeforeBuild");

        bool enabled = setting.Length > 0;
        Assert.Equal(enabled, evaluation.Identities("PackageReference").Contains("Verify.XunitV3", StringComparer.Ordinal));
        Assert.Equal(enabled, evaluation.Identities("Compile").Any(file => file.EndsWith("VerifySetup.cs", StringComparison.Ordinal)));

        Assert.Equal(exemption, evaluation["Verify_SponsorshipExemption"]);

        if (month == null)
        {
            // The SDK's default exemption ends. Renew it in Core/Sdk.targets before Verify starts to warn.
            string until = evaluation["Verify_SponsorshipExemptionUntil"];
            Assert.Matches(@"\A[0-9]{4}-[0-9]{2}\z", until);
            string now = DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            Assert.True(string.CompareOrdinal(until, now) >= 0, $"The default Verify sponsorship exemption ended in {until}.");
        }
        else
            Assert.Equal(month, evaluation["Verify_SponsorshipExemptionUntil"]);
    }

    [Theory]
    [InlineData("true", "")]
    [InlineData("Index", "T:System.Index|T:System.Diagnostics.CodeAnalysis.NotNullWhenAttribute|T:System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute")]
    [InlineData("\n  T:System.Range;;\n  embeddedattribute;\n", "T:System.Range|T:System.Diagnostics.CodeAnalysis.NotNullWhenAttribute")]
    [InlineData("Index;Rnage", null, "Rnage")]
    [InlineData("true; Index;;T:System.Range;Foo", null, "true, Foo")]
    public void IncludePolyfill_WithNames_SelectsThemOrFailsForUnknownNames(string value, string? selection, string unknown = "")
    {
        using SdkRepository repository = new SdkRepository();

        foreach (string role in (string[])["Library", "SourceGenerator"])
        {
            string project = repository.AddProject("Sample" + role, role, $"<PropertyGroup><TargetFramework>netstandard2.0</TargetFramework><IncludePolyfill>{value}</IncludePolyfill></PropertyGroup>");
            Evaluation result = repository.Evaluate(project, ["MeziantouPolyfill_IncludedPolyfills"], ["PackageReference"], "-t:_GenboxValidatePolyfills");

            if (selection == null)
            {
                Assert.NotEqual(0, result.ExitCode);
                Assert.Contains($"Unknown polyfill in IncludePolyfill: {unknown}. ", result.Output, StringComparison.Ordinal);
                continue;
            }

            Assert.Equal(0, result.ExitCode);
            Assert.Equal(selection, result["MeziantouPolyfill_IncludedPolyfills"]);
            Assert.Contains("Meziantou.Polyfill", result.Identities("PackageReference"));
        }
    }

    [Theory]
    [InlineData("Library", "<IsPackable>false</IsPackable>", "false")]
    [InlineData("Console", "<IsPackable>true</IsPackable>", "true")]
    [InlineData("Console", "<PackAsTool>true</PackAsTool>", "true")]
    [InlineData("Console", "<PackAsTool>true</PackAsTool><IsPackable>false</IsPackable>", "false")]
    public void MinVer_WithPackagingOverride_FollowsIsPackable(string role, string setting, string expected)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", role, SdkRepository.DefaultBody + $"<PropertyGroup>{setting}</PropertyGroup>");
        Evaluation result = repository.Evaluate(project, ["IncludeMinVer", "IsPackable"], ["PackageReference"]);

        Assert.Equal(expected, result["IsPackable"]);
        Assert.Equal(expected, result["IncludeMinVer"]);
        Assert.Equal(expected == "true", result.Identities("PackageReference").Contains("MinVer", StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("<TargetFramework>net10.0</TargetFramework>", false)]
    [InlineData("<TargetFramework>netstandard2.0</TargetFramework>", true)]
    [InlineData("<TargetFramework>netstandard2.0</TargetFramework><IncludePolyfill>true</IncludePolyfill>", false)]
    [InlineData("<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks>", true)]
    [InlineData("<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks>", true, "-p:TargetFramework=netstandard2.0")]
    [InlineData("<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks>", true, "-p:TargetFramework=net10.0")]
    [InlineData("<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks><IncludePolyfill>true</IncludePolyfill>", false, "-p:TargetFramework=net10.0")]
    [InlineData("<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks><IncludePolyfill>Index</IncludePolyfill>", true, "-p:TargetFramework=net10.0")]
    public void NetStandard_WithoutAllPolyfills_SuppressesTheThrowHelperRules(string setting, bool suppressed, params string[] arguments)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", $"<PropertyGroup>{setting}</PropertyGroup>");
        string[] noWarn = repository.Evaluate(project, ["NoWarn"], null, arguments)["NoWarn"].Split(';');

        foreach (string rule in (string[])["CA1510", "CA1511", "CA1512", "CA1513"])
            Assert.Equal(suppressed, noWarn.Contains(rule));
    }

    [Theory]
    [InlineData("Library")]
    [InlineData("SourceGenerator")]
    public void OptionalPackages_EnabledSeparately_AddOnlyTheirOwnPackage(string role)
    {
        using SdkRepository repository = new SdkRepository();
        Assert.Empty(Packages("Plain", ""));
        Assert.Empty(Packages("Off", "<IncludePolyfill>false</IncludePolyfill>"));
        Assert.Equal(["Meziantou.Polyfill"], Packages("Polyfill", "<IncludePolyfill>true</IncludePolyfill>"));
        Assert.Equal(["JetBrains.Annotations"], Packages("Annotations", "<IncludeJetBrainsAnnotations>true</IncludeJetBrainsAnnotations>"));

        IEnumerable<string> Packages(string name, string settings)
        {
            string project = repository.AddProject(name, role, $"<PropertyGroup><TargetFramework>netstandard2.0</TargetFramework>{settings}</PropertyGroup>");
            return repository.Evaluate(project, [], ["PackageReference"]).Identities("PackageReference")
                             .Where(id => id is "Meziantou.Polyfill" or "JetBrains.Annotations");
        }
    }

    [Fact]
    public void SourceDirectoryBuildProps_WithRoleCondition_AppliesOnlyToThatRole()
    {
        using SdkRepository repository = new SdkRepository();
        repository.AddFile("Src/Directory.Build.props", """
                                                        <Project>
                                                          <PropertyGroup><Authors>Repository</Authors></PropertyGroup>
                                                          <PropertyGroup Condition="'$(SdkRole)' == 'Test'"><Company>TestsOnly</Company></PropertyGroup>
                                                        </Project>
                                                        """);

        Evaluation test = repository.Evaluate(repository.AddProject("MyLibrary.Tests", "Test"), ["Company"]);
        Evaluation library = repository.Evaluate(repository.AddProject("MyLibrary", "Library"), ["Authors", "Company", "RepositoryRoot"]);

        Assert.Equal("TestsOnly", test["Company"]);
        Assert.NotEqual("TestsOnly", library["Company"]);
        Assert.Equal("Repository", library["Authors"]);
        Assert.Equal(repository.Root, library["RepositoryRoot"].TrimEnd('/', '\\'));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", true)]
    public void UnsafeCode_AllowedOrNot_SuppressesS6640OnlyWhenAllowed(string setting, bool suppressed) => Assert.Equal(suppressed, NoWarn($"<TargetFramework>net10.0</TargetFramework>{setting}").Contains("S6640"));

    [Theory]
    [InlineData("""<PackageReference Include="Verify.XunitV3" Version="33.9.0" />""", "OpenSource")]
    [InlineData("""<PackageReference Include="Verify" Version="33.9.0" />""", "OpenSource")]
    [InlineData("""<PackageReference Include="Verifier" Version="1.0.0" />""", "")]
    public void VerifyReference_InLibraryProject_DefaultsToOpenSource(string reference, string exemption)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", $"<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>{reference}</ItemGroup>");
        Evaluation evaluation = repository.Evaluate(project, ["Verify_SponsorshipExemption", "Verify_SponsorshipExemptionUntil"], null, "-t:BeforeBuild");

        Assert.Equal(exemption, evaluation["Verify_SponsorshipExemption"]);
        if (exemption.Length == 0)
            Assert.Empty(evaluation["Verify_SponsorshipExemptionUntil"]);
        else
            Assert.Matches(@"\A[0-9]{4}-[0-9]{2}\z", evaluation["Verify_SponsorshipExemptionUntil"]);
    }

    // Verify rejects an exemption next to any other license mode, so a declared status must suppress the default.
    [Theory]
    [InlineData("<Verify_OpenCollectiveSponsorAccount>someone</Verify_OpenCollectiveSponsorAccount>", null, "", "")]
    [InlineData("<Verify_PolarSponsorAccount>someone</Verify_PolarSponsorAccount>", null, "", "")]
    [InlineData("<Verify_SponsorshipLicensedUntil>2027-01</Verify_SponsorshipLicensedUntil>", null, "", "")]
    [InlineData("<Verify_SponsorshipLicenseIgnored>true</Verify_SponsorshipLicenseIgnored>", null, "", "")]
    [InlineData("<Verify_SponsorshipExemption>SmallRevenue</Verify_SponsorshipExemption><Verify_SponsorshipExemptionUntil>2027-01</Verify_SponsorshipExemptionUntil>", null, "SmallRevenue", "2027-01")]
    [InlineData("<Verify_GitHubSponsorAccount>someone</Verify_GitHubSponsorAccount>", "Directory.Build.targets", "", "")]
    public void VerifyReference_WithDeclaredStatus_KeepsStatus(string declaration, string? file, string exemption, string month)
    {
        using SdkRepository repository = new SdkRepository();

        if (file != null)
            repository.AddFile(file, $"<Project><PropertyGroup>{declaration}</PropertyGroup></Project>");

        string body = file == null ? declaration : "";
        string project = repository.AddProject("Sample", "Library", $"""<PropertyGroup><TargetFramework>net10.0</TargetFramework>{body}</PropertyGroup><ItemGroup><PackageReference Include="Verify.XunitV3" Version="33.9.0" /></ItemGroup>""");
        Evaluation evaluation = repository.Evaluate(project, ["Verify_SponsorshipExemption", "Verify_SponsorshipExemptionUntil"], null, "-t:BeforeBuild");

        Assert.Equal(exemption, evaluation["Verify_SponsorshipExemption"]);
        Assert.Equal(month, evaluation["Verify_SponsorshipExemptionUntil"]);
    }

    private static string[] NoWarn(string body)
    {
        using SdkRepository repository = new SdkRepository();
        string project = repository.AddProject("Sample", "Library", $"<PropertyGroup>{body}</PropertyGroup>");

        return CompilerSettings(repository, project)["NoWarn"].Split(';');
    }

    // Let BeforeTargets hooks run as in a real build, without requiring the compiler or a package restore.
    private static Evaluation CompilerSettings(SdkRepository repository, string project) => repository.Evaluate(project, ["NoWarn", "WeaverConfiguration"], ["PackageReference"], "-t:CoreCompile", "-p:SkipCompilerExecution=true", "-p:IsPackable=false");
}