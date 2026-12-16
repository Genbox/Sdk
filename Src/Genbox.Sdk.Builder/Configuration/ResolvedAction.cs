namespace Genbox.Sdk.Builder.Configuration;

internal abstract record ResolvedAction(string Id, string Path, string Location, string Kind);

internal sealed record ResolvedAction<T>(T Step, string Id, string Path, string Location)
    : ResolvedAction(Id, Path, Location, Step.Kind) where T : BuildStep;