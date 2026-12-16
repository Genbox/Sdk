using System.IO.Enumeration;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Configuration;

internal sealed class ProjectSelector(string input)
{
    private bool IsPath => input is "." or ".." || input.AsSpan().IndexOfAny('/', '\\') >= 0 || Path.GetExtension(input).EndsWith("proj", StringComparison.OrdinalIgnoreCase);
    private bool IsPattern => input.Contains('*', StringComparison.Ordinal);

    private string ProjectName => IsPath ? Path.GetFileNameWithoutExtension(input.Replace('\\', '/')) : input;

    public string Resolve(string directory) => IsPath ? BuildFiles.FullPath(input, directory) : ConventionalPath(directory, input);

    public string[] Expand(string directory, string location)
    {
        Validate(location);
        if (!IsPattern)
            return [Resolve(directory)];

        return Directories(Path.Combine(directory, "Src"))
               .Select(path => Path.Combine(path, Path.GetFileName(path) + ".csproj"))
               .Where(File.Exists).ToArray();
    }

    private IEnumerable<string> Directories(string root) => Directory.Exists(root)
        ? Directory.EnumerateDirectories(root).Where(path => MatchesName(Path.GetFileName(path))).Order(StringComparer.Ordinal)
        : [];

    private void Validate(string location)
    {
        if (input.Contains('?', StringComparison.Ordinal) || (IsPattern && IsPath))
            throw BuildStep.Error(location + ".Path", "use a project name pattern such as '*.Tests' or an explicit project path");
    }

    // Only explicit paths can refer to projects outside the conventional Src layout.
    public bool Matches(string directory, ProjectSelector selected, string id)
    {
        if (IsPath && selected.IsPath)
            return BuildFiles.PathComparer.Equals(Resolve(directory), selected.Resolve(directory));

        if (IsPattern ? !MatchesName(id) : !BuildFiles.PathComparer.Equals(ProjectName, id))
            return false;

        if (!IsPath && !selected.IsPath)
            return true;

        string path = IsPath ? Resolve(directory) : selected.Resolve(directory);
        return BuildFiles.PathComparer.Equals(path, ConventionalPath(directory, id));
    }

    private bool MatchesName(string name) => FileSystemName.MatchesSimpleExpression(input, name, OperatingSystem.IsWindows());

    private static string ConventionalPath(string directory, string name) => Path.Combine(directory, "Src", name, name + ".csproj");
}