namespace Genbox.Sdk.Builder.Reporting;

internal sealed record PowerShellModuleResult(string Name, string Version, string? Prerelease, int LibraryFiles, long PackageBytes, IReadOnlyList<string> Checks);