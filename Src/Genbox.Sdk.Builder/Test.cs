namespace Genbox.Sdk.Builder;

/// <summary>Builds and runs a test project.</summary>
public sealed class Test(string path) : BuildStep(path)
{
    /// <summary>An opt-in group. Grouped tests run only with --group.</summary>
    public string? Group { get; init; }

    internal override string Kind => "test";

    internal override void Validate(string location)
    {
        Text(Path, location + ".Path");
        Identifier(Group, location + ".Group");
    }
}