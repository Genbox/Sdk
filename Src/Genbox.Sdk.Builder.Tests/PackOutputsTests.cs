using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class PackOutputsTests : IDisposable
{
    private static readonly BuildStep[] Both = [new Solution("Lib.slnx", Package.Tool("Lib")), new PowerShellModule("Shell.psd1") { Projects = ["Lib.csproj"] }];
    private readonly TestDirectory _directory = new TestDirectory();

    public void Dispose() => _directory.Dispose();

    private BuildSession Session(string name) => _directory.Session(Both, "pack", "--output", "out", "--name", name);

    private void SeedOutputs()
    {
        using BuildSession session = _directory.Session(Both, "pack", "--output", "out");
        using PackOutputs initial = new PackOutputs(session);
        _directory.Write(Path.Combine(initial.Packages, "lib.nupkg"), "previous");
        _directory.Write(Path.Combine(initial.Modules, "shell.nupkg"), "previous");
        initial.Commit();
    }

    [Fact]
    public void Commit_OneUnmanagedDestination_ThrowsBeforePreparingEitherReplacement()
    {
        using BuildSession session = _directory.Session(Both, "pack", "--output", "out");
        using PackOutputs outputs = new PackOutputs(session);
        string userFile = _directory.Write("out/powershell/user.txt", "keep");

        // Even a missing first staging folder must not hide an ownership conflict.
        Assert.Contains("does not own", Assert.Throws<InvalidOperationException>(outputs.Commit).Message, StringComparison.Ordinal);
        Assert.Equal("keep", File.ReadAllText(userFile));
    }

    [Fact]
    public void Commit_FailedReplacement_RestoresBothPreviousOutputs()
    {
        SeedOutputs();
        using BuildSession session = _directory.Session(Both, "pack", "--output", "out");

        using (PackOutputs outputs = new PackOutputs(session))
        {
            // The packages are replaced before the missing module directory fails the commit.
            _directory.Write(Path.Combine(outputs.Packages, "new.nupkg"));
            Assert.Throws<DirectoryNotFoundException>(outputs.Commit);
        }

        Assert.Equal("previous", File.ReadAllText(Path.Combine(session.Packages, "lib.nupkg")));
        Assert.Equal("previous", File.ReadAllText(Path.Combine(session.PowerShellModules, "shell.nupkg")));
        Assert.False(File.Exists(Path.Combine(session.Packages, "new.nupkg")));
        Assert.Empty(Directory.GetDirectories(session.Output, ".pack"));
    }

    [Fact]
    public void Commit_WithPackWork_KeepsItOutOfBothFeedsAndRemovesIt()
    {
        using BuildSession session = _directory.Session(Both, "pack", "--output", "out");

        using (PackOutputs outputs = new PackOutputs(session))
        {
            _directory.Write(Path.Combine(outputs.NuGetWork, "Lib", "project.assets.path"));
            _directory.Write(Path.Combine(outputs.PowerShellWork, "Shell", "Lib.dll"));
            _directory.Write(Path.Combine(outputs.Packages, "Lib.nupkg"));
            _directory.Write(Path.Combine(outputs.Modules, "Shell.nupkg"));
            outputs.Commit();
        }

        Assert.Empty(Directory.GetDirectories(session.Packages));
        Assert.Empty(Directory.GetDirectories(session.PowerShellModules));
        Assert.Empty(Directory.GetDirectories(session.Output, ".pack"));
    }

    [Theory]
    [InlineData("Lib", "packages")]
    [InlineData("Shell", "powershell")]
    public void Commit_UnmanagedDirectory_ThrowsAndKeepsItsFiles(string name, string folder)
    {
        using BuildSession session = Session(name);
        string original = _directory.Write($"out/{folder}/user.txt", "keep");
        using PackOutputs outputs = new PackOutputs(session);
        Directory.CreateDirectory(name == "Lib" ? outputs.Packages : outputs.Modules);

        Assert.Contains("does not own", Assert.Throws<InvalidOperationException>(outputs.Commit).Message, StringComparison.Ordinal);
        Assert.Equal("keep", File.ReadAllText(original));
    }

    [Theory]
    [InlineData("Lib", "packages", "powershell")]
    [InlineData("Shell", "powershell", "packages")]
    public void Commit_NamedPack_RetiresUnselectedManagedOutputs(string name, string selected, string stale)
    {
        SeedOutputs();
        using BuildSession session = Session(name);

        using (PackOutputs outputs = new PackOutputs(session))
        {
            _directory.Write(Path.Combine(name == "Lib" ? outputs.Packages : outputs.Modules, "new"));
            outputs.Commit();
        }

        Assert.False(Directory.Exists(Path.Combine(session.Output, stale)));
        Assert.True(File.Exists(Path.Combine(session.Output, selected, "new")));
        Assert.Empty(Directory.GetDirectories(session.Output, ".pack"));
    }
}