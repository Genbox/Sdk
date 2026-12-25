using Genbox.Sdk.Builder.Configuration;

namespace Genbox.Sdk.Builder;

/// <summary>Builds and runs a test project.</summary>
public sealed class Test(string path) : BuildStep(path)
{
    /// <summary>An opt-in group. Grouped tests run only with --group.</summary>
    public string? Group { get; init; }

    internal override string Kind => "test";

    internal override void Validate(string location)
    {
        Text(Path, $"{location}.{nameof(Path)}");
        Identifier(Group, $"{location}.{nameof(Group)}");
    }

    internal override string[] Expand(string directory, string location) => new ProjectSelector(Path).Expand(directory, location);

    internal override ResolvedAction Resolve(string directory, string path, string location) => new ResolvedAction<Test>(this, path, location);
}