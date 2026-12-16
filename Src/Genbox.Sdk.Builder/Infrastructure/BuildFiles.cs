namespace Genbox.Sdk.Builder.Infrastructure;

internal static class BuildFiles
{
    internal static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    internal static StringComparer PathComparer { get; } = StringComparer.FromComparison(PathComparison);

    public static byte[] Resource(string name)
    {
        using Stream stream = typeof(BuildFiles).Assembly.GetManifestResourceStream(name)
                              ?? throw new InvalidOperationException($"Missing embedded file '{name}'.");

        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static bool IsSolution(string path) => Path.GetExtension(path).Equals(".slnx", StringComparison.OrdinalIgnoreCase);

    public static string? FindCommand(string name) => FindCommand(name, Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows());

    // Windows appends only .exe to a name without an extension, not the other extensions in PATHEXT. A pwsh.cmd shim would not start.
    internal static string? FindCommand(string name, string? path, bool windows)
    {
        string file = windows && !Path.HasExtension(name) ? name + ".exe" : name;

        foreach (string directory in (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate = Path.Combine(directory.Trim('"'), file);
            if (File.Exists(candidate))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    // A checkout has .git as a directory, or as a file in a worktree or submodule.
    public static bool IsGitRoot(string directory) => Path.Exists(Path.Combine(directory, ".git"));

    // Build.cs paths may use either separator. On Linux a backslash would otherwise be part of a filename.
    public static string FullPath(string path, string directory) => Path.GetFullPath(path.Replace('\\', '/'), directory);

    public static bool IsWithin(string path, string parent)
    {
        string relative = Path.GetRelativePath(parent, path);
        return relative is not ("." or "..") && !Path.IsPathRooted(relative) && !relative.StartsWith(".." + Path.DirectorySeparatorChar, PathComparison);
    }

    public static void DeleteOwned(string path, string parent)
    {
        string fullPath = Path.GetFullPath(path);
        if (!IsWithin(fullPath, parent))
            throw new InvalidOperationException($"Refusing cleanup outside {parent}: {path}");

        if (!Directory.Exists(fullPath))
            return;

        // Clear read-only flags on Windows without following links into other trees.
        if (OperatingSystem.IsWindows() && !File.GetAttributes(fullPath).HasFlag(FileAttributes.ReparsePoint))
        {
            EnumerationOptions options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

            foreach (string file in Directory.EnumerateFiles(fullPath, "*", options))
            {
                if (File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly))
                    File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Directory.Delete(fullPath, true);
    }

    // Replaces parent/child with an empty directory and returns its path.
    public static string RecreateOwned(string parent, string child)
    {
        string path = Path.Combine(parent, child);
        DeleteOwned(path, parent);
        Directory.CreateDirectory(path);
        return path;
    }
}