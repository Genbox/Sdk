using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Packaging;
using static Genbox.Sdk.Builder.BuildStep;

namespace Genbox.Sdk.Builder.Configuration;

// Actions and package declarations resolved relative to Build.cs.
internal sealed class BuildConfiguration
{
    public required string Directory { get; init; }
    public required IReadOnlyList<ResolvedAction> Actions { get; init; }

    public static BuildConfiguration Create(string directory, IReadOnlyList<BuildStep> actions, string? group, Func<BuildStep, bool> include)
    {
        try
        {
            List<ResolvedAction> entries = CreateActions(actions, directory, include);
            if (group != null && entries.Count == 0)
                throw new InvalidOperationException($"Unknown test group '{group}'. Run 'dotnet Build.cs -- list' to see the configured groups.");

            return new BuildConfiguration { Directory = directory, Actions = entries };
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidOperationException($"Build.cs: {error.Message}", error);
        }
    }

    private static List<ResolvedAction> CreateActions(IReadOnlyList<BuildStep> steps, string directory, Func<BuildStep, bool> include)
    {
        List<ResolvedAction> entries = new List<ResolvedAction>();
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < steps.Count; index++)
        {
            if (!include(steps[index]))
                continue;

            string location = $"Actions[{index}]";
            BuildStep step = steps[index];
            step.Validate(location);
            string kind = step.Kind;
            ProjectSelector selector = new ProjectSelector(step.Path);
            string[] paths = step switch
            {
                Test or Benchmark => selector.Expand(directory, location),
                _ => [BuildFiles.FullPath(step.Path, directory)]
            };

            if (paths.Length == 0)
                throw Error(location, $"the pattern '{step.Path}' of the {kind} action matches no file");

            foreach (string path in paths)
            {
                string id = step is Benchmark { Name: {} name } ? name : Path.GetFileNameWithoutExtension(path);
                if (id is "" or "." or "..")
                    throw Error(location, "the input must have a usable filename");

                if (step is Test test && steps.OfType<Test>().Any(other =>
                        !string.Equals(other.Group, test.Group, StringComparison.OrdinalIgnoreCase) &&
                        new ProjectSelector(other.Path).Matches(directory, selector, id)))
                    throw Error(location, $"test project '{path}' belongs to more than one test group. Check overlapping wildcard entries and ungrouped tests");

                if (!ids.Add(kind + ":" + id))
                    throw Error(location, $"a second {kind} action is called '{id}'. " + DuplicateAdvice(step));

                entries.Add(step switch
                {
                    Solution solution => new ResolvedAction<Solution>(solution, id, path, location),
                    Test project => new ResolvedAction<Test>(project, id, path, location),
                    Benchmark benchmark => new ResolvedAction<Benchmark>(benchmark, id, path, location),
                    PowerShellModule module => new ModulePlan(module, id, path, location,
                        module.Projects.Select(project => new ProjectSelector(project).Resolve(directory)).ToArray(),
                        module.SmokeTest == null ? null : BuildFiles.FullPath(module.SmokeTest, directory)),
                    _ => throw Error(location, "unknown build step")
                });
            }
        }

        return entries;
    }

    private static string DuplicateAdvice(BuildStep step) => step switch
    {
        PowerShellModule => "Two module manifests cannot have the same file name",
        Benchmark when !step.Path.Contains('*', StringComparison.Ordinal) => "Give it another name",
        _ => $"Use distinct file names for '{step.Path}'"
    };

    public Dictionary<string, PackageDeclaration> IndexPackages(IReadOnlyCollection<ResolvedAction<Solution>> producers)
    {
        Dictionary<string, PackageDeclaration> packages = new Dictionary<string, PackageDeclaration>(StringComparer.OrdinalIgnoreCase);

        // A named pack still checks ownership across all solutions.
        HashSet<string> allIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ResolvedAction<Solution> action in Actions.OfType<ResolvedAction<Solution>>())
        {
            bool selected = producers.Contains(action);

            for (int i = 0; i < action.Step.Packages.Count; i++)
            {
                string location = $"Build.cs: {action.Location}.Packages[{i}]";
                Package package = action.Step.Packages[i];
                if (!PackageMetadata.IsValidId(package.Id))
                    throw Error(location, $"invalid NuGet package ID '{package.Id}'");

                if (!allIds.Add(package.Id))
                    throw Error(location, $"duplicate package ID '{package.Id}' (IDs are case-insensitive)");

                if (selected)
                    packages.Add(package.Id, new PackageDeclaration(action, package));
            }
        }

        return packages;
    }
}