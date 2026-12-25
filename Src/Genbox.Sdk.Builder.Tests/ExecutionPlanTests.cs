using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ExecutionPlanTests
{
    private static readonly BuildStep[] ModuleSettings =
    [
        new Solution("App.slnx"),
        new Test("Tests/Tests.csproj"),
        new Test("LiveTests.csproj") { Group = "live" },
        new PowerShellModule("Module/My.Module/My.Module.psd1") { Projects = ["Lib/Lib.csproj"], SmokeTest = "Module/Smoke.ps1" }
    ];

    [Fact]
    public void ValidateAll_NamedBenchmark_NeedsOnlySelectedProject()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("App.slnx"), new Benchmark("App.Benchmarks.csproj"), new Benchmark("Other.Benchmarks.csproj")];
        directory.Write("App.Benchmarks.csproj");
        using BuildSession session = directory.Session(settings, "benchmark", "--name", "App.Benchmarks");
        TaskValidation.ValidateAll(session);

        Assert.Equal([BuildStage.Prepare, BuildStage.Benchmark], session.Plan.Stages);
        Assert.Equal("App.Benchmarks", Assert.Single(session.Plan.Benchmarks).Id);
    }

    [Fact]
    public void Create_DuplicatePackageIdsAcrossSolutions_ThrowsOnlyForPack()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings =
        [
            new Solution("First.slnx", Package.Library("Same")),
            new Solution("Second.slnx", Package.Tool("same"))
        ];

        using BuildSession build = directory.Session(settings, "build");
        Assert.Empty(build.Plan.Packages);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
        {
            using BuildSession pack = directory.Session(settings, "pack", "--name", "First");
        });

        Assert.Contains("Actions[1].Packages[0]: duplicate package ID", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_ExplicitGroup_SelectsOnlyItsTestsAndKeepsResultsSeparate()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession defaults = directory.Session("test", "--output", "results");
        using BuildSession live = directory.Session("test", "--group", "LiVE", "--output", "results");

        Assert.Empty(live.Plan.Solutions);
        Assert.Equal(["ProviderTests", "OtherLiveTests"], live.Plan.Tests.Select(action => action.Id));
        Assert.Equal(Path.Combine(defaults.Output, "groups", "live"), live.Output);

        Directory.CreateDirectory(defaults.TestResults);
        live.Prepare();
        Assert.True(Directory.Exists(live.TestResults));
        Assert.True(Directory.Exists(defaults.TestResults));
    }

    [Fact]
    public void Create_NamesInOtherCasing_MatchesAndPreservesDeclaredPaths()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] steps = [new Test("One.Tests") { Group = "Live" }, new Test("Two.Tests") { Group = "LIVE" }];
        Assert.Equal(2, BuildConfiguration.List(directory.Root, steps, "live").Actions.Count);
        using BuildSession session = directory.Session(steps, "test", "--group", "lIVE", "--name", "one.tests");
        Assert.EndsWith("One.Tests.csproj", Assert.Single(session.Plan.Tests).Path, StringComparison.Ordinal);
        Assert.Equal("live", Path.GetFileName(session.Output));
    }

    [Theory]
    [InlineData("*.Tests", "Src/Live.Tests/Live.Tests.csproj")]
    [InlineData("*.Tests", @"Src\Live.Tests\Live.Tests.csproj")]
    [InlineData("Live.Tests", "*.Tests")]
    [InlineData("*.Tests", "Live.*")]
    [InlineData("Live.Tests", @"Src\Live.Tests\Live.Tests.csproj")]
    public void Create_TestInTwoGroups_ThrowsWithAndWithoutGroupFilter(string ungrouped, string grouped)
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/Live.Tests/Live.Tests.csproj");
        BuildStep[] settings = [new Test(ungrouped), new Test(grouped) { Group = "live" }];

        foreach (string[] args in new string[][] { ["test"], ["test", "--group", "live"] })
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            {
                using BuildSession session = directory.Session(settings, args);
            });

            Assert.Contains("more than one test group", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("test")]
    [InlineData("pack")]
    public void Create_InactiveGroupWithoutMatches_IgnoresItsWildcards(string command)
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/Unit.Tests/Unit.Tests.csproj");
        BuildStep[] settings =
        [
            new Solution("App.slnx", Package.Library("App")),
            new Test("*.Live") { Group = "live" },
            new Test("ContainerTests") { Group = "docker" },
            new Test("*.Tests")
        ];

        using BuildSession defaults = directory.Session(settings, command);
        Assert.Equal("Unit.Tests", Assert.Single(defaults.Plan.Tests).Id);
    }

    [Fact]
    public void Create_InactiveGroupWithInvalidPattern_ReportsItsLocation()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Test("Unit.Tests"), new Test("Src/*.Live") { Group = "live" }];
        using BuildSession build = directory.Session([new Solution("App.slnx"), .. settings], "build");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
        {
            using BuildSession session = directory.Session(settings, "test");
        });

        Assert.StartsWith("Build.cs: Actions[1].Path:", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_InactiveGroupWildcard_ClaimsOnlyConventionalProjects()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Other/Live.Tests.csproj");
        BuildStep[] settings = [new Test("Other/Live.Tests.csproj"), new Test("*.Tests") { Group = "live" }];
        using BuildSession session = directory.Session(settings, "test");
        Assert.Equal("Live.Tests", Assert.Single(session.Plan.Tests).Id);
    }

    [Fact]
    public void List_WithAndWithoutGroup_ExpandsOnlyRequestedGroups()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/Cloud.Live/Cloud.Live.csproj");
        BuildStep[] settings = [new Solution("App.slnx"), new Test("*.Missing"), new Test("*.Live") { Group = "live" }, new Benchmark("*.Other")];
        BuildConfiguration selected = BuildConfiguration.List(directory.Root, settings, "LIVE");
        Assert.Equal("Cloud.Live", Assert.Single(selected.Actions).Id);
        InvalidOperationException missing = Assert.Throws<InvalidOperationException>(() => BuildConfiguration.List(directory.Root, settings));
        Assert.Contains("Actions[1]", missing.Message, StringComparison.Ordinal);
        InvalidOperationException unknown = Assert.Throws<InvalidOperationException>(() => BuildConfiguration.List(directory.Root, settings, "missing"));
        Assert.Contains("dotnet Build.cs -- list", unknown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("build")]
    [InlineData("test")]
    public void ValidateAll_BuildOrTestCommand_SkipsPackagePrerequisites(string action)
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("App.slnx", "<Solution />");
        BuildStep[] settings = [new Solution("App.slnx", Package.Tool("invalid id")), new PowerShellModule("Missing.psd1")];

        using BuildSession session = directory.Session(settings, action);
        TaskValidation.ValidateAll(session);
        Assert.Single(session.Plan.Solutions);
        Assert.Empty(session.Plan.PackageSolutions);
        Assert.Empty(session.Plan.Modules);
        Assert.DoesNotContain(BuildStage.Pack, session.Plan.Stages);
    }

    [Fact]
    public void Create_NamedSolution_SelectsItAndKeepsPackPrerequisites()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings =
        [
            new Solution("First.slnx", Package.Library("First")),
            new Solution("Second.slnx", Package.Tool("Another.Id")),
            new Solution("Support.slnx"),
            .. ModuleSettings[1..]
        ];

        using BuildSession build = directory.Session(settings, "build", "--name", "seCond");
        Assert.Equal("Second", Assert.Single(build.Plan.Solutions).Id);
        Assert.Empty(build.Plan.Tests);
        using BuildSession pack = directory.Session(settings, "pack", "--name", "seCond", "--validate-release");
        Assert.Equal(["First", "Second", "Support"], pack.Plan.Solutions.Select(solution => solution.Id));
        Assert.Equal("Tests", Assert.Single(pack.Plan.Tests).Id);
        Assert.Empty(pack.Plan.Modules);
        Assert.Equal("Second", Assert.Single(pack.Plan.PackageSolutions).Id);
        Assert.Equal("Another.Id", Assert.Single(pack.Plan.Packages).Key);
        Assert.False(pack.ChecksPushedSources);
        using BuildSession all = directory.Session(settings, "pack");
        Assert.Equal(["First", "Another.Id"], all.Plan.Packages.Keys);
    }

    [Fact]
    public void ValidateAll_NamedTestInGroup_ChecksOnlyMatchingProjects()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("ProviderTests.csproj");
        using BuildSession session = directory.Session("test", "--group", "live", "--name", "ProviderTests");
        TaskValidation.ValidateAll(session);

        Assert.Equal("ProviderTests", Assert.Single(session.Plan.Tests).Id);
        Assert.False(Directory.Exists(session.Output));
    }

    [Fact]
    public void Create_NamedModule_RunsOnlyDefaultTests()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("App.slnx", Package.Library("App")), .. ModuleSettings[1..]];
        using BuildSession session = directory.Session(settings, "pack", "--name", "my.MODULE");

        Assert.Equal("My.Module", Assert.Single(session.Plan.Modules).Id);
        Assert.Equal("Tests", Assert.Single(session.Plan.Tests).Id);
        Assert.Empty(session.Plan.PackageSolutions);
        Assert.Single(session.Plan.Solutions);
    }

    [Fact]
    public void Create_NamedTestSharingSolutionName_DoesNotBuildSolution()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] actions = [new Solution("Kit.slnx"), new Test("Smoke/Kit.csproj")];
        directory.Write("Smoke/Kit.csproj");
        using BuildSession session = directory.Session(actions, "test", "--name", "Kit");
        TaskValidation.ValidateAll(session);
        Assert.Empty(session.Plan.Solutions);
        Assert.Equal("Kit", Assert.Single(session.Plan.Tests).Id);
    }

    [Fact]
    public void Create_WildcardWithoutMatches_ThrowsOnlyForSelectedTask()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("App.slnx"), new Benchmark("*.Missing")];
        using BuildSession build = directory.Session(settings, "build");
        Assert.Single(build.Plan.Solutions);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
        {
            using BuildSession session = directory.Session(settings, "benchmark");
        });

        Assert.Contains("Actions[1]", error.Message, StringComparison.Ordinal);
        Assert.Contains("matches no file", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidateAll_MissingModuleInputs_ReportsInputsAndSmokeTest()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session(ModuleSettings, "pack");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => TaskValidation.ValidateAll(session));
        Assert.Contains($"Pack: Actions[3]: configured input does not exist: {Path.Combine(directory.Root, "Module", "My.Module", "My.Module.psd1")}", error.Message, StringComparison.Ordinal);
        Assert.Contains($"Pack: Actions[3]: configured input does not exist: {Path.Combine(directory.Root, "Lib", "Lib.csproj")}", error.Message, StringComparison.Ordinal);
        Assert.Contains($"Pack: Actions[3]: configured smoke test does not exist: {Path.Combine(directory.Root, "Module", "Smoke.ps1")}", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("build", "Prepare", "Build")]
    [InlineData("TEST", "Prepare", "Build", "Test")]
    [InlineData("pack", "Prepare", "Build", "Test", "Pack")]
    public void Create_ForEachCommand_IncludesOnlyRequiredStages(string target, params string[] expected)
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("App.slnx", Package.Library("App")), new Test("Tests"), new Benchmark("Benchmarks")];
        using BuildSession session = directory.Session(settings, target);
        Assert.Equal(expected, session.Plan.Stages.Select(stage => stage.ToString()));
    }

    [Theory]
    [InlineData("benchmark")]
    [InlineData("build", "--name", "Tests")]
    [InlineData("test", "--name", "App")]
    [InlineData("test", "--group", "docker", "--name", "ProviderTests")]
    public void Create_SelectionWithoutMatchingActions_Throws(params string[] args)
    {
        using TestDirectory directory = new TestDirectory();
        Assert.Throws<InvalidOperationException>(() =>
        {
            using BuildSession session = directory.Session(args);
        });
    }

    [Fact]
    public void Create_SelectedGroup_IgnoresUnmatchedPatternsInOtherGroups()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("Src/Storage.Live/Storage.Live.csproj");
        BuildStep[] settings = [new Test("*.Tests"), new Test("*.Live") { Group = "live" }, new Test("*.Docker") { Group = "docker" }];
        using BuildSession session = directory.Session(settings, "test", "--group", "live");
        Assert.Equal("Storage.Live", Assert.Single(session.Plan.Tests).Id);
        InvalidOperationException unknown = Assert.Throws<InvalidOperationException>(() =>
        {
            using BuildSession missing = directory.Session(settings, "test", "--group", "other");
        });

        Assert.Contains("Unknown test group 'other'", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_SolutionWithoutPackages_ThrowsOnlyForPack()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("App.slnx")];
        using BuildSession session = directory.Session(settings, "build");
        Assert.Single(session.Plan.Solutions);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
        {
            using BuildSession pack = directory.Session(settings, "pack");
        });

        Assert.Contains("Pass the expected packages to a Solution", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Create_WithSelectedWork_IncludesOnlyItsStages()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession named = directory.Session(ModuleSettings, "test", "--name", "Tests", "--binlog");
        using BuildSession grouped = directory.Session(ModuleSettings, "test", "--group", "live", "--continuous-integration");
        using BuildSession module = directory.Session([ModuleSettings[^1]], "pack");
        using BuildSession package = directory.Session([new Solution("App.slnx", Package.Library("App"))], "pack");
        using BuildSession solution = directory.Session([new Solution("App.slnx")], "test");

        Assert.Equal([BuildStage.Prepare, BuildStage.Test], named.Plan.Stages);
        Assert.Equal([BuildStage.Prepare, BuildStage.Test], grouped.Plan.Stages);
        Assert.Equal([BuildStage.Prepare, BuildStage.Pack], module.Plan.Stages);
        Assert.Equal([BuildStage.Prepare, BuildStage.Build, BuildStage.Pack], package.Plan.Stages);
        Assert.Equal([BuildStage.Prepare, BuildStage.Build], solution.Plan.Stages);
        Assert.False(package.Plan.RunsTests);
    }

    [Fact]
    public void ValidateAll_MissingInputsInSeveralStages_ReportsAllBeforePreparingOutputs()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session("pack");

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => TaskValidation.ValidateAll(session));
        Assert.Contains("Build: Actions[0]", error.Message, StringComparison.Ordinal);
        Assert.Contains("Test: Actions[1]", error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(session.Output));
    }
}