using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder;

/// <summary>Packs a PowerShell module for the PowerShell Gallery during pack: the files in the folder of the manifest, plus the published projects in lib/. The module is named after the manifest file.</summary>
public sealed class PowerShellModule(string path) : BuildStep(path)
{
    /// <summary>The target framework the projects are published for. Omit it for projects with one target framework.</summary>
    public string? Framework { get; init; }

    /// <summary>The projects to publish into the lib/ folder of the module.</summary>
    public IReadOnlyList<string> Projects { get; init; } = [];

    /// <summary>An optional script that runs in a new PowerShell session after the module is imported. It fails the pack by throwing, by exiting with a nonzero code, or by leaving a nonzero $LASTEXITCODE.</summary>
    public string? SmokeTest { get; init; }

    internal override string Kind => "powershell-module";
    internal override string DuplicateAdvice => "Two module manifests cannot have the same file name";

    internal override void Validate(string location)
    {
        ExplicitPath(Path, location + ".Path");
        if (!Path.EndsWith(".psd1", StringComparison.OrdinalIgnoreCase))
            throw Error(location + ".Path", "expected a module manifest (.psd1)");

        if (Framework != null)
            Text(Framework, location + ".Framework");

        if (Projects.Count == 0)
            throw Error(location + ".Projects", "must not be empty");

        for (int index = 0; index < Projects.Count; index++)
            ExplicitPath(Projects[index], $"{location}.Projects[{index}]");

        if (SmokeTest != null)
            ExplicitPath(SmokeTest, location + ".SmokeTest");
    }

    private static void ExplicitPath(string path, string location)
    {
        if (Text(path, location).AsSpan().IndexOfAny('*', '?') >= 0)
            throw Error(location, "expected an explicit path");
    }

    internal override ResolvedAction Resolve(string path, string location) => new ResolvedAction<PowerShellModule>(this, path, location);

    internal string[] ProjectPaths(string directory) => Projects.Select(project => new ProjectSelector(project).Resolve(directory)).ToArray();

    internal string? SmokeTestPath(string directory) => SmokeTest == null ? null : BuildFiles.FullPath(SmokeTest, directory);
}