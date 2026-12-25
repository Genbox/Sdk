namespace Genbox.Sdk.Builder.Infrastructure;

internal sealed class GitRepository(IProcessRunner process, string root)
{
    // A checkout has .git as a directory, or as a file in a worktree or submodule.
    public bool Exists => Path.Exists(Path.Combine(root, ".git"));

    // Paths are relative to the directory. The results are relative to the root.
    // Disabling rename detection gives each NUL-delimited entry one status prefix and one path.
    public string[] Changes(string directory, IEnumerable<string> paths, bool includeIgnored = false)
    {
        string[] ignored = includeIgnored ? ["--ignored"] : [];
        string status = process.Capture("git", ["--no-optional-locks", "status", "--porcelain=v1", "-z", "--no-renames", "--untracked-files=all", .. ignored, "--", .. paths], directory);
        return Entries(status).Select(entry => entry[3..]).ToArray();
    }

    // Git still lists tracked files deleted from the working tree. The results are relative to the directory.
    public IEnumerable<string> Files(string directory, bool includeUntracked)
    {
        string[] untracked = includeUntracked ? ["--others", "--exclude-standard"] : [];
        return Entries(process.Capture("git", ["ls-files", "-z", "--cached", .. untracked, "--", "."], directory)).Distinct(StringComparer.Ordinal);
    }

    public bool HasUnpushedCommit() => process.Capture("git", ["rev-list", "-n", "1", "HEAD", "--not", "--remotes"], root).Length > 0;

    private static string[] Entries(string output) => output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
}