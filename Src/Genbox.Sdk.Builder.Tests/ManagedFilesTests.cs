using System.Reflection;
using System.Text;
using System.Text.Json;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Updates;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ManagedFilesTests
{
    [Fact]
    public void Changes_RenamedAndIgnoredFiles_PreservesPathsAndIncludesIgnoredOnRequest()
    {
        using TestRepository repository = new TestRepository();
        repository.Files.Write(".gitignore", "ignored.txt\n");
        repository.Files.Write("Src/old name.cs");
        repository.Commit();
        repository.Git("mv", "Src/old name.cs", "Src/new name.cs");
        repository.Files.Write("ignored.txt");
        GitRepository git = new GitRepository(new ProcessRunner(), repository.Root);
        Assert.Equal(["Src/new name.cs", "Src/old name.cs"], git.Changes(repository.Root, ["."]).Order(StringComparer.Ordinal));
        Assert.Equal(["ignored.txt"], git.Changes(repository.Root, ["ignored.txt"], true));
    }

    [Fact]
    public void Run_StagedUntrackedOrIgnoredTargets_ThrowsBeforeWritingAnything()
    {
        using TestRepository repository = new TestRepository();
        repository.Files.Write(".gitignore", ".gitattributes\n");
        repository.Git("add", ".gitignore");
        repository.Files.Write(".gitattributes", "*.psd filter=lfs\n");
        repository.Files.Write("global.json", """{"msbuild-sdks":{"Genbox.Sdk.Library":"0.0.1"}}""");

        RepositoryUpdater updater = new RepositoryUpdater(repository.Root);
        updater.Run(apply: false);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => updater.Run(apply: true));

        Assert.Contains(".gitignore", error.Message, StringComparison.Ordinal);
        Assert.Contains(".gitattributes", error.Message, StringComparison.Ordinal);
        Assert.Contains("global.json", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(repository.Root, ".editorconfig")));
        Assert.Equal("*.psd filter=lfs\n", File.ReadAllText(Path.Combine(repository.Root, ".gitattributes")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Run_WithApply_InstallsExactSharedBytes(bool existing)
    {
        using TestRepository repository = new TestRepository();
        if (existing)
            repository.Files.Write("global.json", "{\r\n  // café\r\n  \"custom\": true\r\n}", Encoding.Unicode);

        repository.Files.Write(".editorconfig", "stale\r\n");
        repository.Files.Write(".gitignore", Encoding.UTF8.GetString(BuildFiles.Resource("Managed/.gitignore")), Encoding.UTF8);
        repository.Commit();

        RepositoryUpdater updater = new RepositoryUpdater(repository.Root);
        updater.Run(apply: false);
        Assert.Equal(existing, File.Exists(Path.Combine(repository.Root, "global.json")));
        Assert.Equal(4, updater.Plan().Count);
        updater.Run(apply: true);

        foreach (FileChange file in RepositoryUpdater.SharedFiles)
            Assert.Equal(file.Updated, File.ReadAllBytes(Path.Combine(repository.Root, file.RelativePath)));

        Assert.Empty(updater.Plan());
        updater.Run(apply: true);
    }

    [Fact]
    public void Run_WithSeveralSolutions_WritesRiderSettingsOfEveryRootSolution()
    {
        using TestRepository repository = new TestRepository();
        repository.Files.Write("New.slnx");
        repository.Files.Write("Existing.slnx");
        repository.Files.Write("Existing.sln.DotSettings", "old");
        repository.Files.Write("Src/Nested.slnx");
        repository.Commit();

        RepositoryUpdater updater = new RepositoryUpdater(repository.Root);
        updater.Run(apply: true);

        byte[] shared = BuildFiles.Resource("DotSettings");
        Assert.Equal(shared, File.ReadAllBytes(Path.Combine(repository.Root, "New.sln.DotSettings")));
        Assert.Equal(shared, File.ReadAllBytes(Path.Combine(repository.Root, "Existing.sln.DotSettings")));
        Assert.False(File.Exists(Path.Combine(repository.Root, "Src", "Nested.sln.DotSettings")));
        Assert.Empty(updater.Plan());
    }

    [Fact]
    public void SharedFiles_GlobalJson_PinsEverySdkToRunningBuilder()
    {
        byte[] bytes = Assert.Single(RepositoryUpdater.SharedFiles, file => file.RelativePath == "global.json").Updated;
        Assert.Equal(BuildFiles.Resource("Managed/global.json"), bytes);
        Assert.DoesNotContain((byte)13, bytes);
        Assert.Equal((byte)10, bytes[^1]);
        using JsonDocument document = JsonDocument.Parse(bytes);
        JsonElement pins = document.RootElement.GetProperty("msbuild-sdks");
        string version = typeof(BuilderHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        string[] roles = ["Build", "Library", "Test", "Benchmark", "Example", "Console", "Web", "SourceGenerator"];
        using JsonElement.ObjectEnumerator entries = pins.EnumerateObject();
        Assert.Equal(roles.Length, entries.Count());
        foreach (string role in roles)
            Assert.Equal(version, pins.GetProperty("Genbox.Sdk." + role).GetString());

        Assert.Equal("Microsoft.Testing.Platform", document.RootElement.GetProperty("test").GetProperty("runner").GetString());
    }
}