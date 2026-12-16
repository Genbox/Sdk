using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Packaging;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ReleaseSourcesTests
{
    [Fact]
    public void GitCountsOnlyChangedSourcesIncludingRenamesAndUntrackedFiles()
    {
        using TestRepository repository = new TestRepository();
        repository.Git("config", "status.renames", "true");
        foreach (string name in new[] { "My File.cs", "Old.fs", "Code.vb", "Notes.txt", "Delete.cs", "Other.md" })
            repository.Files.Write("Src/" + name, name);

        repository.Commit();

        BuildStep[] settings = TestSessions.PackageSettings(null);
        using BuildSession session = repository.Files.Session(settings, "pack", "--continuous-integration");
        repository.Git("mv", "Src/Other.md", "Src/Readme.md");
        Assert.Null(ReleaseSources.Check(session));

        repository.Git("mv", "Src/Old.fs", "Src/New.fs");
        repository.Git("mv", "Src/Code.vb", "Src/Code.txt");
        repository.Git("mv", "Src/Notes.txt", "Src/Notes.vb");

        // A rename changes both the old and new paths when both match the source filter.
        Assert.Contains("4 source paths", ReleaseSources.Check(session), StringComparison.Ordinal);

        repository.Files.Write("Src/My File.cs", "changed");
        File.Delete(Path.Combine(repository.Root, "Src", "Delete.cs"));
        repository.Files.Write("Src/New File.CS");
        Assert.Contains("7 source paths", ReleaseSources.Check(session), StringComparison.Ordinal);
    }
}