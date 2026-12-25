using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

// GitIsolation keeps Git from reading the caller's repository or the user's configuration.
internal sealed class TestRepository : IDisposable
{
    private readonly ProcessRunner _git = new ProcessRunner();

    public TestRepository()
    {
        try
        {
            Git("init", "--quiet");
        }
        catch
        {
            Files.Dispose();
            throw;
        }
    }

    public TestDirectory Files { get; } = new TestDirectory();
    public string Root => Files.Root;

    public void Dispose()
    {
        // Git objects can be read-only on Windows.
        BuildFiles.DeleteOwned(Path.Combine(Root, ".git"), Root);
        Files.Dispose();
    }

    public void Git(params string[] args) => _git.Run("git", args, Root);

    public void Commit()
    {
        // Ask Git for the root relative to its working directory so Windows short names cannot differ.
        string top = _git.Capture("git", ["rev-parse", "--path-format=relative", "--show-toplevel"], Root);
        if (top is not ("./" or "."))
            throw new InvalidOperationException($"Expected a repository rooted at {Root}, got {top}.");

        Git("add", "--all");
        Git("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "--quiet", "--no-gpg-sign", "--no-verify", "-m", "Initial files");
    }
}