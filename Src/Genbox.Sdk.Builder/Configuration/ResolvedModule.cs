namespace Genbox.Sdk.Builder.Configuration;

internal sealed record ResolvedModule(PowerShellModule Step, string Path, string Location, IReadOnlyList<string> Projects, string? SmokeTest) : ResolvedAction(Step, Path, Location);
