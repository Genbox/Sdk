using Genbox.Sdk.Builder.Actions;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class DotNetServiceTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Run_BenchmarkInOrOutsideCi_BuildsSeparatelyOnlyInCi(bool ci, bool binlog)
    {
        using TestDirectory directory = new TestDirectory();
        List<string> args = ["benchmark", "--property", "Flavor=custom"];
        if (ci)
            args.Add("--continuous-integration");

        if (binlog)
            args.Add("--binlog");

        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, [new Benchmark("Bench")], args.ToArray());
        new BenchmarkService(session).Run(Assert.Single(session.Plan.Benchmarks), session.Output);
        IReadOnlyList<string> options = runner.Commands[^1];
        bool separate = session.IsCi;
        Assert.Equal("run", options[0]);
        Assert.Equal(separate ? 2 : 1, runner.Commands.Count);
        Assert.Equal(separate, options.Contains("--no-build", StringComparer.Ordinal));
        Assert.Equal(separate, options.Contains("--no-restore", StringComparer.Ordinal));
        Assert.Contains("--property:Flavor=custom", options);

        if (separate)
        {
            IReadOnlyList<string> build = runner.Commands[0];
            Assert.Equal("build", build[0]);
            Assert.Equal(session.IsCi, build.Contains("--no-incremental", StringComparer.Ordinal));
            Assert.Equal(binlog, build.Any(arg => arg.StartsWith("-bl:", StringComparison.Ordinal)));
        }
        else
        {
            Assert.Equal(binlog, options.Any(arg => arg.StartsWith("-bl:", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void Build_MatchingFileNamesOrDifferentFrameworks_WritesDistinctBinaryLogs()
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, "build", "--binlog");
        string project = Path.Combine(directory.Root, "A", "Lib.csproj");

        session.DotNet.Build(project, "net9.0");
        session.DotNet.Build(project, "net10.0");
        session.DotNet.Build(Path.Combine(directory.Root, "B", "Lib.csproj"), "net10.0");

        string[] logs = runner.Commands.Select(command => Assert.Single(command, arg => arg.StartsWith("-bl:", StringComparison.Ordinal))).ToArray();
        Assert.Equal(3, logs.Length);
        Assert.Distinct(logs, BuildFiles.PathComparer);
    }

    [Theory]
    [InlineData(false, "pack", "--validate-release", "--continuous-integration")]
    [InlineData(true, "pack", "--validate-release", "--continuous-integration", "--binlog")]
    public void Build_WithAndWithoutBinlog_WritesBinaryLogsOnlyOnOptIn(bool enabled, params string[] args)
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, args);
        session.DotNet.Build("App.slnx");

        if (session.Options.Command == BuildCommand.Pack)
        {
            session.DotNet.Pack("App.slnx", session.Packages);
            session.DotNet.Publish("Lib.csproj", null, session.PowerShellModules);
        }

        Assert.All(runner.Commands, command => Assert.Equal(enabled, command.Any(arg => arg.StartsWith("-bl:", StringComparison.Ordinal))));
        Assert.Equal(enabled, Directory.Exists(Path.Combine(session.Output, "logs")));
    }

    [Fact]
    public void Build_AfterFailure_RetriesAndUsesPlatformPathCasing()
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner { FailFirst = true };
        using BuildSession session = directory.Session(runner, "build", "--continuous-integration");

        Assert.Throws<InvalidOperationException>(() => session.DotNet.Build("App.csproj"));
        session.DotNet.Build("App.csproj");
        session.DotNet.Build("App.csproj");
        session.DotNet.Build("app.csproj");

        Assert.Equal(OperatingSystem.IsWindows() ? 2 : 3, runner.Commands.Count);
        Assert.Contains("--no-incremental", runner.Commands[1]);
        Assert.DoesNotContain("--property:UseSharedCompilation=false", runner.Commands[1]);
    }

    [Fact]
    public void Build_RepeatedRequests_ReusesOnlyMatchingBuilds()
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, "pack");
        string project = Path.Combine(directory.Root, "App.csproj");

        session.DotNet.Build(project, "net10.0");
        session.DotNet.Build(project, "net10.0");
        session.DotNet.Build(project);
        session.DotNet.Build(project);

        Assert.Equal(["build", "build"], runner.Commands.Select(command => command[0]));
        Assert.Contains("--framework", runner.Commands[0]);
        Assert.DoesNotContain("--framework", runner.Commands[1]);
    }

    [Theory]
    [InlineData(false, "test")]
    [InlineData(true, "pack", "--continuous-integration", "--coverage")]
    public void TestAll_WithAndWithoutCoverage_PassesCoverageOnlyToTestsOnOptIn(bool enabled, params string[] args)
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, args);
        BuildTasks.BuildSolutions(session);
        BuildTasks.TestAll(session);

        IReadOnlyList<string> test = Assert.Single(runner.Commands, command => command[0] == "test");
        Assert.Contains("--report-trx", test);
        Assert.Equal(enabled, test.Contains("--coverage", StringComparer.Ordinal));
        Assert.Equal(enabled, test.Contains("--coverage-output-format", StringComparer.Ordinal));
        Assert.Equal(enabled, test.Contains("cobertura", StringComparer.Ordinal));
        Assert.DoesNotContain(runner.Commands, command => command[0] == "build" && command.Contains("--coverage", StringComparer.Ordinal));
    }

    [Fact]
    public void Run_InterleavedCiBenchmarks_BuildsEachProjectOnce()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] steps = [new Benchmark("A"), new Benchmark("B"), new Benchmark("A") { Name = "Again" }];
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, steps, "benchmark", "--continuous-integration");
        Assert.Equal(["A", "B", "Again"], session.Plan.Benchmarks.Select(entry => entry.Id));
        foreach (ResolvedAction<Benchmark> entry in session.Plan.Benchmarks)
            new BenchmarkService(session).Run(entry, session.Output);

        Assert.All(runner.Commands.Where(command => command[0] == "run"), command => Assert.Contains("--no-build", command));
        Assert.Equal(["A.csproj", "B.csproj"], runner.Commands.Where(command => command[0] == "build").Select(command => Path.GetFileName(command[1])));
    }

    [Fact]
    public void Run_NamedRunsOfOneBenchmark_ShareOneBuild()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] steps = [new Benchmark("Bench"), new Benchmark("Bench") { Name = "Comparison" }];
        RecordingRunner single = new RecordingRunner();
        using BuildSession selected = directory.Session(single, steps, "benchmark", "--name", "comparison");
        new BenchmarkService(selected).Run(Assert.Single(selected.Plan.Benchmarks), selected.Output);
        Assert.Equal(selected.IsCi ? ["build", "run"] : ["run"], single.Commands.Select(command => command[0]));

        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, steps, "benchmark");
        foreach (ResolvedAction<Benchmark> entry in session.Plan.Benchmarks)
            new BenchmarkService(session).Run(entry, session.Output);

        Assert.Equal(["build", "run", "run"], runner.Commands.Select(command => command[0]));
    }

    [Fact]
    public void Property_WithSeparatorsAndPercentSigns_EscapesThem() => Assert.Equal("--property:P=100%25 complete%3Ba%2Cb", DotNetService.Property("P", "100% complete;a,b"));

    [Theory]
    [InlineData(null)]
    [InlineData("net10.0")]
    public void Publish_AfterSolutionBuilds_BuildsInsidePublishInvocation(string? framework)
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("First.slnx", "<Solution />");
        directory.Write("Second.slnx", """<Solution><Project Path="Lib.csproj" /></Solution>""");
        string project = directory.Write("Lib.csproj");
        BuildStep[] settings =
        [
            new Solution("First.slnx"),
            new Solution("Second.slnx"),
            new PowerShellModule("Lib.psd1") { Projects = ["Lib.csproj"], Framework = framework }
        ];

        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, settings, "pack");
        BuildTasks.BuildSolutions(session);
        session.DotNet.Publish(project, framework, session.Output);

        string[] builds = runner.Commands.Where(command => command[0] == "build").Select(command => Path.GetFileName(command[1])).ToArray();
        Assert.Equal(["First.slnx", "Second.slnx"], builds);
        Assert.DoesNotContain("--no-build", Assert.Single(runner.Commands, command => command[0] == "publish"));
    }

    [Fact]
    public void Publish_AfterProjectBuild_ReusesThatBuild()
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, "pack", "--property", "PackAssemblyName=true", "--continuous-integration", "--binlog");
        string project = Path.Combine(directory.Root, "Lib", "Lib.csproj");
        string output = Path.Combine(session.Output, "publish");

        session.DotNet.Build(project, "net10.0");
        Assert.Equal(("Lib.dll", "My.Lib"), session.DotNet.Publish(project, "net10.0", output));

        Assert.Equal(["build", "publish"], runner.Commands.Select(command => command[0]));
        IReadOnlyList<string> publish = runner.Commands[1];
        Assert.Equal(project, publish[1]);
        Assert.Contains("-getProperty:TargetFileName,PackageId", publish);
        Assert.Contains("--no-build", publish);
        Assert.Contains("--no-restore", publish);
        Assert.Equal("net10.0", publish[publish.ToList().IndexOf("--framework") + 1]);
        Assert.Equal(output, publish[publish.ToList().IndexOf("--output") + 1]);
        Assert.Equal("Release", publish[publish.ToList().IndexOf("--configuration") + 1]);
        Assert.Contains("--property:PackAssemblyName=true", publish);
        Assert.Contains("--property:ContinuousIntegrationBuild=true", publish);
        Assert.EndsWith("-Lib.csproj-publish.binlog", Assert.Single(publish, arg => arg.StartsWith("-bl:", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, "false", "0", false)]
    [InlineData("--continuous-integration", null, null, true)]
    [InlineData(null, null, "True", true)]
    [InlineData(null, null, "1", true)]
    [InlineData(null, "true", null, true)]
    public void IsCi_WithFlagAndEnvironment_DetectsOnlyCi(string? flag, string? githubActions, string? ci, bool locked)
    {
        CommandLine options = CommandLine.Parse(flag == null ? [] : [flag]);
        Assert.Equal(locked, CiEnvironment.IsCi(options.ContinuousIntegration, githubActions, ci));
    }

    [Fact]
    public void Pack_TestsOmittedFromSolution_BuildsTestsAndReusesSolution()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write("App.slnx", """<Solution><Project Path="App/App.csproj" /></Solution>""");
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, "pack", "--configuration", "Debug", "--property", "Flavor=new", "--property", "RestoreLockedMode=false", "--continuous-integration");
        Assert.EndsWith(Path.Combine("artifacts", "build", "debug"), session.Output, StringComparison.Ordinal);

        BuildTasks.BuildSolutions(session);
        BuildTasks.TestAll(session);
        session.DotNet.Pack(Assert.Single(session.Plan.PackageSolutions).Path, session.Packages);

        Assert.Equal(["build", "test", "pack"], runner.Commands.Select(command => command[0]));
        Assert.Contains("--no-incremental", runner.Commands[0]);
        Assert.Contains(Path.Combine(directory.Root, "Tests", "Tests.csproj"), runner.Commands[1]);
        Assert.DoesNotContain("--no-build", runner.Commands[1]);
        Assert.All(runner.Commands, command =>
        {
            Assert.Contains("--property:Flavor=new", command);
            Assert.Contains("--property:ContinuousIntegrationBuild=true", command);
            Assert.Contains("--property:RestoreLockedMode=false", command);
            Assert.Contains("Debug", command);
            if (command[0] != "pack")
                Assert.DoesNotContain("--no-restore", command);
            else
                Assert.Contains("--no-restore", command);
        });
    }

    [Fact]
    public void Publish_SameProjectTwice_CleansOnceAndReusesBuild()
    {
        using TestDirectory directory = new TestDirectory();
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, "pack", "--validate-release");
        session.DotNet.Publish("Lib.csproj", null, "one");
        session.DotNet.Publish("Lib.csproj", null, "two");

        Assert.Equal(["build", "publish", "publish"], runner.Commands.Select(command => command[0]));
        Assert.Contains("--no-incremental", runner.Commands[0]);
        Assert.All(runner.Commands.Skip(1), command => Assert.Contains("--no-build", command));
    }

    [Theory]
    [InlineData(false, "test", "--name", "One", "--binlog")]
    [InlineData(false, "test", "--group", "docker")]
    [InlineData(false, "test", "--continuous-integration", "--binlog")]
    [InlineData(false, "pack", "--validate-release")]
    [InlineData(true, "test")]
    [InlineData(true, "pack")]
    public void TestAll_WithSolutionOrProjectBuild_ReusesOnlyExplicitProjectBuilds(bool withSolution, params string[] args)
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep producer = withSolution
            ? new Solution("App.slnx", Package.Tool("Lib"))
            : new PowerShellModule("Tools.psd1") { Projects = ["Lib"] };

        BuildStep[] steps = [producer, new Test("One"), new Test("Two"), new Test("Docker") { Group = "docker" }];
        RecordingRunner runner = new RecordingRunner();
        using BuildSession session = directory.Session(runner, steps, [.. args, "--property", "Flavor=custom"]);

        BuildTasks.BuildSolutions(session);
        BuildTasks.TestAll(session);

        bool clean = session.IsCi || session.ReleaseValidation;

        if (withSolution || clean)
        {
            IReadOnlyList<string> build = runner.Commands[0];
            Assert.Equal("build", build[0]);
            Assert.Equal(withSolution ? Path.Combine(directory.Root, "App.slnx") : session.Plan.Tests[0].Path, build[1]);
            Assert.Equal(clean, build.Contains("--no-incremental", StringComparer.Ordinal));
        }

        Assert.All(runner.Commands, command => Assert.Contains("--property:Flavor=custom", command));
        Assert.Equal(session.Options.Binlog, runner.Commands[0].Any(arg => arg.StartsWith("-bl:", StringComparison.Ordinal)));
        int offset = withSolution || clean ? 1 : 0;
        Assert.Equal(offset + session.Plan.Tests.Count, runner.Commands.Count);

        foreach ((int index, ResolvedAction<Test> test) in session.Plan.Tests.Index())
        {
            IReadOnlyList<string> command = runner.Commands[offset + index];
            bool built = !withSolution && clean && index == 0;
            Assert.Equal("test", command[0]);
            Assert.Contains(test.Path, command);
            Assert.Contains("--report-trx", command);
            Assert.DoesNotContain("--no-incremental", command);
            Assert.Equal(built, command.Contains("--no-build", StringComparer.Ordinal));
            Assert.Equal(built, command.Contains("--no-restore", StringComparer.Ordinal));
            Assert.Equal(!built && session.Options.Binlog, command.Any(arg => arg.StartsWith("-bl:", StringComparison.Ordinal)));
        }
    }
}