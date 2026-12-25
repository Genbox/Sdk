using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder;

public abstract class BuildStep
{
    private protected BuildStep(string path)
    {
        Path = path;
    }

    public string Path { get; }

    internal abstract string Kind { get; }
    internal virtual string DuplicateAdvice => $"Use distinct file names for '{Path}'";

    internal abstract void Validate(string location);

    // A project pattern can select any number of files. Every other path selects one.
    internal virtual string[] Expand(string directory, string location) => [BuildFiles.FullPath(Path, directory)];

    internal abstract ResolvedAction Resolve(string directory, string path, string location);

    internal virtual string Id(string path) => System.IO.Path.GetFileNameWithoutExtension(path);

    private protected static string Text(string value, string location) => string.IsNullOrWhiteSpace(value) ? throw Error(location, "expected a nonempty string") : value;

    private protected static void Identifier(string? value, string location)
    {
        if (value != null && !Patterns.NameRegex.IsMatch(value))
            throw Error(location, "use letters, digits, '_', '-', and '.'");
    }

    internal static InvalidOperationException Error(string location, string message) => new InvalidOperationException($"{location}: {message}");
}