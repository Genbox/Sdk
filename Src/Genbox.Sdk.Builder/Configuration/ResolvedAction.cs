namespace Genbox.Sdk.Builder.Configuration;

internal abstract record ResolvedAction(BuildStep Declaration, string Path, string Location)
{
    public string Id => Declaration.Id(Path);
    public string Kind => Declaration.Kind;
}

internal sealed record ResolvedAction<T>(T Step, string Path, string Location) : ResolvedAction(Step, Path, Location) where T : BuildStep;