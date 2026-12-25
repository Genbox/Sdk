using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ConfigurationTests
{
    private static readonly string ConfigurationRoot = Path.Combine(Path.GetTempPath(), "genbox-tests");

    public static TheoryData<BuildStep[], string> InvalidActions => new TheoryData<BuildStep[], string>
    {
        { [new Benchmark("A") { Name = "Fast" }, new Benchmark("B") { Name = "FAST" }], "a second benchmark action" },
        { [new Solution("App.csproj")], "Actions[0].Path: expected a single .slnx" },
        { [new Solution("*.slnx")], "Actions[0].Path: expected a single .slnx" },
        { [new Test("a/T.csproj"), new Test("b/t.csproj")], "Actions[1]: a second test action is called 't'" },
        { [new Test("a") { Group = "../live" }], "Actions[0].Group:" },
        { [new Benchmark("a") { Name = "my site" }], "Actions[0].Name:" },
        { [new Benchmark("a") { Filter = ["*", " "] }], "Actions[0].Filter[1]" },
        { [new Benchmark("a") { Filter = [] }], "Actions[0].Filter: must not be empty" },
        { [new Benchmark("a") { Filter = ["--artifacts"] }], "Actions[0].Filter: benchmark patterns" },
        { [new Solution("Old.sln")], "dotnet sln migrate" },
        { [new Test("...csproj")], "Actions[0]: the input must have a usable filename" },
        { [new PowerShellModule("M/M.psm1") { Projects = ["Lib.csproj"] }], "Actions[0].Path: expected a module manifest (.psd1)" },
        { [new PowerShellModule("M/M.psd1")], "Actions[0].Projects: must not be empty" },
        { [new PowerShellModule("M/M.psd1") { Projects = ["Lib.csproj"], Framework = " " }], "Actions[0].Framework:" },
        { [new PowerShellModule("M/M.psd1") { Projects = ["Lib.csproj"], SmokeTest = "" }], "Actions[0].SmokeTest:" },
        { [new PowerShellModule("a/M.psd1") { Projects = ["Lib.csproj"] }, new PowerShellModule("b/M.psd1") { Projects = ["Lib.csproj"] }], "Actions[1]: a second powershell-module action is called 'M'. Two module manifests cannot have the same file name" }
    };

    public static TheoryData<Package[]> InvalidPackages => new TheoryData<Package[]>
    {
        new[] { Package.Library("bad id") },
        new[] { Package.Library("Lib"), Package.Tool("LIB") }
    };

    public static TheoryData<BuildStep[], string> InvalidFields => new TheoryData<BuildStep[], string>
    {
        { [new Test("Src/*.Tests/*.Tests.csproj")], "Actions[0].Path" },
        { [new Test("*.csproj")], "Actions[0].Path" },
        { [new Test("Lib?.Tests")], "Actions[0].Path" },
        { [new PowerShellModule("Modules/*/*.psd1") { Projects = ["Lib"] }], "Actions[0].Path" },
        { [new PowerShellModule("M.psd1") { Projects = ["Lib*"] }], "Actions[0].Projects[0]" },
        { [new PowerShellModule("M.psd1") { Projects = ["Lib"], SmokeTest = "*.ps1" }], "Actions[0].SmokeTest" },
        { [new Benchmark("*.Benchmarks") { Name = "unit" }], "Actions[0].Name" },
        { [new Test("")], "Actions[0].Path" },
        { [new PowerShellModule("M.psd1") { Projects = ["b", " "] }], "Actions[0].Projects[1]" }
    };

    [Fact]
    public void List_BenchmarkWildcard_KeepsFileIdsInPathOrder()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/B.Tests/B.Tests.csproj");
        directory.Write("Src/A.Tests/A.Tests.csproj");
        directory.Write("Src/App/App.csproj");
        directory.Write("Src/C.Tests/Other.csproj");

        BuildConfiguration config = Create(directory, new Benchmark("*.Tests"));

        Assert.Equal(["A.Tests", "B.Tests"], config.Actions.Select(action => action.Id));
        Assert.Equal(Path.Combine(directory.Root, "Src", "A.Tests", "A.Tests.csproj"), config.Actions[0].Path);
    }

    [Fact]
    public void List_ValidSettings_CreatesActionsAndPackages()
    {
        BuildConfiguration config = Create(
            new Solution("App.slnx", Package.PrivateLibrary("Lib")),
            new Test(@"Src\App.Tests\App.Tests.csproj"),
            new Benchmark("App.Benchmarks") { Name = "fast", Filter = ["*Fast*"] });

        Assert.Equal(["build", "test", "benchmark"], config.Actions.Select(action => action.Kind));
        Assert.Equal(Path.Combine(config.Directory, "App.slnx"), config.Actions[0].Path);
        Dictionary<string, PackageDeclaration> packages = config.IndexPackages();
        Assert.Equal("Lib", Assert.Single(packages).Key);
        Assert.Same(config.Actions[0], packages["LIB"].Solution);
        Assert.Equal(Path.Combine(config.Directory, "Src", "App.Tests", "App.Tests.csproj"), config.Actions[1].Path);
        Assert.Equal(Path.Combine(config.Directory, "Src", "App.Benchmarks", "App.Benchmarks.csproj"), config.Actions[2].Path);
        Assert.Equal("App.Tests", config.Actions[1].Id);
        Assert.Equal("fast", config.Actions[2].Id);
        Assert.Equal(["*Fast*"], Assert.IsType<ResolvedAction<Benchmark>>(config.Actions[2]).Step.Filter);
    }

    [Fact]
    public void List_ErrorAfterWildcardExpansion_ReportsDeclaredIndex()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/A.Tests/A.Tests.csproj");
        directory.Write("Src/B.Tests/B.Tests.csproj");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Create(directory, new Test("*.Tests"), new Test("other") { Group = "bad group" }));
        Assert.Contains("Actions[1].Group", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void List_ModuleProjects_ResolvesNamesAndPreservesExplicitPaths()
    {
        BuildConfiguration config = Create(new PowerShellModule("Tools.psd1")
        {
            Projects = ["My.Tool", "Tool.csproj", "Other.FSPROJ", "Nested/Tool.vbproj"],
            SmokeTest = "Check.ps1"
        });

        ResolvedAction<PowerShellModule> module = Assert.IsType<ResolvedAction<PowerShellModule>>(Assert.Single(config.Actions));
        Assert.Equal(Path.Combine(ConfigurationRoot, "Tools.psd1"), module.Path);
        Assert.Equal(Path.Combine(ConfigurationRoot, "Check.ps1"), module.Step.SmokeTestPath(ConfigurationRoot));
        Assert.Equal([
            Path.Combine(ConfigurationRoot, "Src", "My.Tool", "My.Tool.csproj"),
            Path.Combine(ConfigurationRoot, "Tool.csproj"),
            Path.Combine(ConfigurationRoot, "Other.FSPROJ"),
            Path.Combine(ConfigurationRoot, "Nested", "Tool.vbproj")
        ], module.Step.ProjectPaths(ConfigurationRoot));
    }

    [Theory]
    [MemberData(nameof(InvalidActions))]
    public void List_InvalidActions_Throws(BuildStep[] settings, string expected)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Create(settings));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(InvalidPackages))]
    public void IndexPackages_InvalidPackages_Throws(Package[] packages)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Create(TestSessions.PackageSettings(packages)).IndexPackages());
        Assert.StartsWith("Build.cs: Actions[0].Packages[", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public void List_InvalidField_ReportsItsLocation(BuildStep[] settings, string location)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Create(settings));
        Assert.StartsWith($"Build.cs: {location}:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void List_TestWildcard_UsesPlatformCasingAndMatchesOnlyConventionalProjects()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/Lib.Tests/Lib.Tests.csproj");
        directory.Write("Src/Other.TESTS/Other.TESTS.csproj");
        directory.Write("Src/Nested/More.Tests/More.Tests.csproj");
        directory.Write("Src/Alt.Tests/Misnamed.csproj");

        Assert.Equal(OperatingSystem.IsWindows() ? 2 : 1, Create(directory, new Test("*.Tests")).Actions.Count);
    }

    private static BuildConfiguration Create(params BuildStep[] settings) => BuildConfiguration.List(ConfigurationRoot, settings);

    private static BuildConfiguration Create(TestDirectory directory, params BuildStep[] actions) => BuildConfiguration.List(directory.Root, actions);
}