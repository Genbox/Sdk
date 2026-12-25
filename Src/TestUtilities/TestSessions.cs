using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

internal static class TestSessions
{
    private static readonly BuildStep[] Defaults =
    [
        new Solution("App.slnx", Package.Library("App")),
        new Test("Tests/Tests.csproj"),
        new Test("ProviderTests.csproj") { Group = "live" },
        new Test("OtherLiveTests.csproj") { Group = "live" },
        new Test("ContainerTests.csproj") { Group = "docker" }
    ];

    public static BuildStep[] PackageSettings(IReadOnlyList<Package>? packages) => [new Solution("Lib.slnx", packages ?? [Package.Tool("Lib")])];

    public static BuildSession Session(this TestDirectory directory, params string[] args) => directory.Session(Defaults, args);

    public static BuildSession Session(this TestDirectory directory, BuildStep[] settings, params string[] args) => new BuildSession(directory.Root, settings, CommandLine.Parse(args));

    // A session that records its commands in the runner.
    public static BuildSession Session(this TestDirectory directory, IProcessRunner runner, params string[] args) => directory.Session(runner, Defaults, args);

    public static BuildSession Session(this TestDirectory directory, IProcessRunner runner, BuildStep[] settings, params string[] args) => new BuildSession(directory.Root, settings, CommandLine.Parse(args), process: runner);
}