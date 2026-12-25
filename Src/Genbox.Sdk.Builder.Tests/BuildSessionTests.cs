using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class BuildSessionTests
{
    [Fact]
    public void Prepare_BuildScriptInNestedCheckout_KeepsOutputAndLocksInScriptDirectory()
    {
        using TestDirectory directory = new TestDirectory();
        directory.Write(".git/HEAD");
        string root = Path.GetDirectoryName(directory.Write("nested/Build.cs"))!;
        BuildStep[] settings = [new Solution("App.slnx")];
        using BuildSession session = new BuildSession(root, settings, CommandLine.Parse(["build"]), false);
        session.Prepare();

        Assert.Equal(root, session.Root);
        Assert.Equal(Path.Combine(root, "artifacts", "build", "release"), session.Output);
        Assert.True(File.Exists(Path.Combine(root, "artifacts", ".build.workspace.lock")));
    }

    [Fact]
    public void Constructor_WithCommandLineOptions_OverridesDefaultsAndSetsProperties()
    {
        using TestDirectory directory = new TestDirectory();
        BuildStep[] settings = [new Solution("App.slnx")];

        using BuildSession defaults = directory.Session(settings, "build");
        Assert.Equal("Release", defaults.Configuration);
        Assert.DoesNotContain("Flavor", defaults.DotNet.MSBuildProperties.Keys);
        Assert.Equal(Path.Combine(directory.Root, "artifacts", "build", "release"), defaults.Output);

        using BuildSession overridden = directory.Session(settings, "build", "--configuration", "Debug", "--property", "FLAVOR=new", "--output", "other");
        Assert.Equal("Debug", overridden.Configuration);
        Assert.Equal("new", overridden.DotNet.MSBuildProperties["Flavor"]);
        Assert.Equal(Path.Combine(directory.Root, "other"), overridden.Output);
    }

    [Fact]
    public void Dispose_AfterOutputLockFailure_ReleasesWorkspaceLock()
    {
        using TestDirectory directory = new TestDirectory();

        using (BuildSession blocked = directory.Session("build"))
        {
            Directory.CreateDirectory(blocked.Output);
            using FileStream file = File.Open(Path.Combine(blocked.Output, ".build.lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            Assert.Throws<InvalidOperationException>(blocked.Prepare);
        }

        using BuildSession next = directory.Session("build");
        next.Prepare();
    }

    [Fact]
    public void Dispose_AfterPrepare_ReleasesWorkspaceAndOutputLocks()
    {
        using TestDirectory directory = new TestDirectory();

        using (BuildSession owner = directory.Session("build"))
        {
            owner.Prepare();
            using BuildSession other = directory.Session("build", "--output", "other");
            Assert.Throws<InvalidOperationException>(other.Prepare);
        }

        using BuildSession next = directory.Session("build");
        next.Prepare();
    }

    [Fact]
    public void Constructor_ExplicitCiPropertyInOtherCasing_OverridesFlag()
    {
        using TestDirectory directory = new TestDirectory();
        using BuildSession session = directory.Session("test", "--continuous-integration", "--property", "continuousintegrationbuild=false", "--property", "restorelockedmode=false");

        Assert.Equal("false", session.DotNet.MSBuildProperties["ContinuousIntegrationBuild"]);
        Assert.Equal("false", session.DotNet.MSBuildProperties["RestoreLockedMode"]);
    }
}