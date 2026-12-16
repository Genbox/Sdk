using Genbox.Sdk.Builder.Execution;
using static Genbox.Sdk.Builder.Infrastructure.BuildFiles;

namespace Genbox.Sdk.Builder.Packaging;

internal static class ModuleFiles
{
    internal static IReadOnlyList<string> List(BuildSession run, string source)
    {
        if (!IsGitRoot(run.Root))
            return [.. Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(source, file)).Order(StringComparer.Ordinal)];

        if (run.ReleaseValidation)
            RequireCommitted(run, source);

        // Git still lists tracked files deleted from the working tree.
        string[] options = run.ReleaseValidation ? [] : ["--others", "--exclude-standard"];
        string files = run.Process.Capture("git", ["ls-files", "-z", "--cached", .. options, "--", "."], source);
        return
        [
            .. files.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                    .Where(file => File.Exists(Path.Combine(source, file)))
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
        ];
    }

    private static void RequireCommitted(BuildSession run, string source)
    {
        string[] changed = run.Process.GitChanges(source, ["."]);
        if (changed.Length > 0)
            throw new InvalidOperationException($"{source}: a release packs only committed module files. Commit or revert changes to {string.Join(", ", changed)}.");
    }

    // Builder owns lib/. A lib/ in the source folder would mix stale binaries with the published ones.
    internal static void Copy(string location, string source, IReadOnlyList<string> files, string target)
    {
        if (files.Any(file => file.Replace('\\', '/').StartsWith("lib/", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"{location}: remove the lib folder from {source}. Builder publishes the projects of the module into lib/.");

        foreach (string file in files)
        {
            string destination = Path.Combine(target, file);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Combine(source, file), destination);
        }
    }

    // Keeps relative paths, so runtimes/ and satellite folders survive. Files that PowerShell never loads stay out.
    internal static int MergeLibraries(IReadOnlyList<PublishedProject> outputs, string lib)
    {
        // A module also installs on Windows, so two paths that differ only in case are the same file.
        Dictionary<string, (string Project, string Destination)> files = new Dictionary<string, (string Project, string Destination)>(StringComparer.OrdinalIgnoreCase);

        foreach ((string project, string directory, _, _) in outputs)
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(directory, file);
                if (IsExcluded(file))
                    continue;

                if (files.TryGetValue(relative, out (string Project, string Destination) first))
                {
                    if (!SameContent(first.Destination, file))
                        throw new InvalidOperationException($"lib/{relative.Replace('\\', '/')} differs between {first.Project} and {project}. Reference the same version from both projects.");

                    continue;
                }

                string destination = Path.Combine(lib, relative);
                files.Add(relative, (project, destination));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination);
            }
        }

        return files.Count;
    }

    private static bool SameContent(string staged, string candidate) => File.ReadAllBytes(staged).AsSpan().SequenceEqual(File.ReadAllBytes(candidate));

    private static bool IsExcluded(string path)
    {
        string name = Path.GetFileName(path);
        return name.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)
               || (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && IsDocumentation(path))
               || name.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase);
    }

    // Only the XML documentation of an assembly is left out. Cmdlet help (-Help.xml) and XML content files stay.
    private static bool IsDocumentation(string path) => File.Exists(Path.ChangeExtension(path, ".dll")) || File.Exists(Path.ChangeExtension(path, ".exe"));
}