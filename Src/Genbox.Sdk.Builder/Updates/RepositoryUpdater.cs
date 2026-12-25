using System.Reflection;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Updates;

// The update command: brings a repository to the SDK release this Builder shipped with.
internal sealed class RepositoryUpdater(string repository)
{
    private const string Prefix = "Managed/";

    // The informational version is "<package version>+<commit>".
    private static readonly string BuilderVersion = (typeof(RepositoryUpdater).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];
    internal static readonly IReadOnlyList<FileChange> SharedFiles = typeof(RepositoryUpdater).Assembly.GetManifestResourceNames()
                                                                                              .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
                                                                                              .Order(StringComparer.Ordinal)
                                                                                              .Select(name => new FileChange(name[Prefix.Length..], BuildFiles.Resource(name)))
                                                                                              .ToArray();
    private readonly GitRepository _git = new GitRepository(new ProcessRunner(), repository);

    public void Run(bool apply)
    {
        if (!_git.Exists)
            throw new InvalidOperationException($"{repository} is not the root of a Git checkout. Run update there.");

        IReadOnlyList<FileChange> changes = Plan();
        Console.WriteLine($"Genbox.Sdk {BuilderVersion}: {repository}");

        if (changes.Count == 0)
        {
            Console.WriteLine("Everything is current.");
            return;
        }

        if (apply)
            CheckLocalChanges(changes);

        foreach (FileChange change in changes)
        {
            if (apply)
                File.WriteAllBytes(Path.Combine(repository, change.RelativePath), change.Updated);

            Console.WriteLine($"{(apply ? "Updated" : "Would update")} {change.RelativePath}");
        }

        if (!apply)
            Console.WriteLine("Run again with --apply to write the changes.");
    }

    internal IReadOnlyList<FileChange> Plan()
    {
        // Rider and ReSharper read the shared settings of a solution from the file named after it.
        IEnumerable<FileChange> settings = Directory.EnumerateFiles(repository)
                                                    .Where(BuildFiles.IsSolution)
                                                    .Order(StringComparer.Ordinal)
                                                    .Select(path => new FileChange(Path.GetFileNameWithoutExtension(path) + ".sln.DotSettings", BuildFiles.Resource("DotSettings")));

        return SharedFiles.Concat(settings).Where(IsOutdated).ToArray();
    }

    private bool IsOutdated(FileChange file)
    {
        string path = Path.Combine(repository, file.RelativePath);
        return !File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(file.Updated);
    }

    // Check every planned change before writing. Unrelated edits are safe.
    private void CheckLocalChanges(IReadOnlyList<FileChange> changes)
    {
        foreach (FileChange change in changes)
        {
            string path = Path.Combine(repository, change.RelativePath);
            if (Directory.Exists(path) || new FileInfo(path).LinkTarget != null)
                throw new InvalidOperationException($"Cannot replace a directory or link at {change.RelativePath}.");
        }

        string[] changed = _git.Changes(repository, changes.Select(change => change.RelativePath), true);
        if (changed.Length > 0)
            throw new InvalidOperationException($"Update would overwrite local changes. Commit, stash or move these files first. No files were updated.\n{string.Join('\n', changed)}");
    }
}