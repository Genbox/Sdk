using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Packaging;
using static Genbox.Sdk.Builder.BuildStep;

namespace Genbox.Sdk.Builder.Configuration;

// Actions and package declarations resolved relative to Build.cs.
internal sealed class BuildConfiguration
{
    public required string Directory { get; init; }
    public required IReadOnlyList<ResolvedAction> Actions { get; init; }

    public static BuildConfiguration List(string directory, IReadOnlyList<BuildStep> steps, string? group = null) =>
        Create(directory, steps, group, step => group == null || (step is Test test && string.Equals(test.Group, group, StringComparison.OrdinalIgnoreCase)));

    public static BuildConfiguration Create(string directory, IReadOnlyList<BuildStep> steps, string? group, Func<BuildStep, bool> include)
    {
        try
        {
            List<ResolvedAction> actions = [];

            foreach ((int index, BuildStep step) in steps.Index())
            {
                if (include(step))
                    actions.AddRange(Resolve(step, directory, Location(index)));
            }

            CheckGroups(actions, steps, directory);
            CheckNames(actions);
            if (group != null && actions.Count == 0)
                throw new InvalidOperationException($"Unknown test group '{group}'. Run 'dotnet Build.cs -- list' to see the configured groups.");

            return new BuildConfiguration { Directory = directory, Actions = actions };
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidOperationException($"Build.cs: {error.Message}", error);
        }
    }

    // A package ID has one owner across all solutions, even when a named pack selects only one of them.
    public Dictionary<string, PackageDeclaration> IndexPackages()
    {
        Dictionary<string, PackageDeclaration> packages = new Dictionary<string, PackageDeclaration>(StringComparer.OrdinalIgnoreCase);

        foreach (ResolvedAction<Solution> action in Actions.OfType<ResolvedAction<Solution>>())
        {
            for (int i = 0; i < action.Step.Packages.Count; i++)
            {
                string location = $"Build.cs: {action.Location}.{nameof(Solution.Packages)}[{i}]";
                Package package = action.Step.Packages[i];
                if (!PackageMetadata.IsValidId(package.Id))
                    throw Error(location, $"invalid NuGet package ID '{package.Id}'");

                if (!packages.TryAdd(package.Id, new PackageDeclaration(action, package)))
                    throw Error(location, $"duplicate package ID '{package.Id}' (IDs are case-insensitive)");
            }
        }

        return packages;
    }

    private static string Location(int index) => $"Actions[{index}]";

    private static IEnumerable<ResolvedAction> Resolve(BuildStep step, string directory, string location)
    {
        step.Validate(location);
        string[] paths = step.Expand(directory, location);
        if (paths.Length == 0)
            throw Error(location, $"the pattern '{step.Path}' of the {step.Kind} action matches no file");

        foreach (string path in paths)
        {
            ResolvedAction action = step.Resolve(directory, path, location);
            if (action.Id is "" or "." or "..")
                throw Error(location, "the input must have a usable filename");

            yield return action;
        }
    }

    // Expand every declared test, because the tests of unselected groups are not resolved.
    private static void CheckGroups(IReadOnlyList<ResolvedAction> actions, IReadOnlyList<BuildStep> steps, string directory)
    {
        ResolvedAction<Test>[] tests = actions.OfType<ResolvedAction<Test>>().ToArray();
        if (tests.Length == 0)
            return;

        foreach ((int index, BuildStep step) in steps.Index())
        {
            if (step is not Test other)
                continue;

            string[] paths = other.Expand(directory, Location(index));
            ResolvedAction<Test>? shared = Array.Find(tests, action =>
                !string.Equals(other.Group, action.Step.Group, StringComparison.OrdinalIgnoreCase) && paths.Contains(action.Path, BuildFiles.PathComparer));

            if (shared != null)
                throw Error(shared.Location, $"test project '{shared.Path}' belongs to more than one test group. Check overlapping wildcard entries and ungrouped tests");
        }
    }

    private static void CheckNames(IReadOnlyList<ResolvedAction> actions)
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ResolvedAction action in actions)
        {
            if (!names.Add(action.Kind + ":" + action.Id))
                throw Error(action.Location, $"a second {action.Kind} action is called '{action.Id}'. {action.Declaration.DuplicateAdvice}");
        }
    }
}