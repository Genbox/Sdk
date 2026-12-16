namespace Genbox.Sdk.Builder.Configuration;

internal sealed record ModulePlan(PowerShellModule Step, string Id, string Path, string Location, IReadOnlyList<string> Projects, string? SmokeTest)
    : ResolvedAction(Id, Path, Location, Step.Kind);