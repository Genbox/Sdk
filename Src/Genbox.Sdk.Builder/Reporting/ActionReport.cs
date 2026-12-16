using Genbox.Sdk.Builder.Configuration;

namespace Genbox.Sdk.Builder.Reporting;

internal static class ActionReport
{
    // The kind column fits the longest kind, such as powershell-module.
    public static IEnumerable<string> Describe(BuildConfiguration config)
    {
        int width = config.Actions.Select(action => action.Kind.Length).Append(12).Max();

        foreach (ResolvedAction action in config.Actions)
        {
            string path = Path.GetRelativePath(config.Directory, action.Path);
            string selection = action is ResolvedAction<Test> { Step.Group: {} testGroup } ? $"  (--group {testGroup})" : "";
            yield return $"{action.Kind.PadRight(width)} {action.Id,-20} {path}{selection}";

            if (action is ResolvedAction<Solution> { Step.Packages.Count: > 0 })
                yield return $"{"pack".PadRight(width)} {action.Id,-20} {path}";
        }
    }
}