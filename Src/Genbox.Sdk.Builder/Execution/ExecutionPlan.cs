using System.Collections.ObjectModel;
using Genbox.Sdk.Builder.Configuration;

namespace Genbox.Sdk.Builder.Execution;

internal sealed record ExecutionPlan(
    IReadOnlyList<ResolvedAction<Solution>> Solutions,
    IReadOnlyList<ResolvedAction<Solution>> PackageSolutions,
    IReadOnlyDictionary<string, PackageDeclaration> Packages,
    IReadOnlyList<ResolvedAction<Test>> Tests,
    IReadOnlyList<ResolvedAction<Benchmark>> Benchmarks,
    IReadOnlyList<ResolvedModule> Modules)
{
    private static readonly IReadOnlyDictionary<string, PackageDeclaration> EmptyPackages = ReadOnlyDictionary<string, PackageDeclaration>.Empty;

    public bool RunsTests => Tests.Count > 0;

    public IReadOnlyList<BuildStage> Stages { get; } =
    [
        BuildStage.Prepare,
        .. Stage(BuildStage.Build, Solutions.Count > 0),
        .. Stage(BuildStage.Test, Tests.Count > 0),
        .. Stage(BuildStage.Pack, PackageSolutions.Count > 0 || Modules.Count > 0),
        .. Stage(BuildStage.Benchmark, Benchmarks.Count > 0)
    ];

    public static ExecutionPlan Create(string directory, IReadOnlyList<BuildStep> actions, CommandLine options)
    {
        BuildCommand command = options.Command;
        bool packs = command == BuildCommand.Pack;
        bool buildSolutions = command is BuildCommand.Build or BuildCommand.Pack
                              || (command == BuildCommand.Test && options.Name == null && options.Group == null);

        // Skip irrelevant wildcards and package declarations before resolving paths.
        bool Uses(BuildStep step) => step switch
        {
            Solution => buildSolutions,
            Test test => string.Equals(test.Group, options.Group, StringComparison.OrdinalIgnoreCase) && command is BuildCommand.Test or BuildCommand.Pack,
            Benchmark => command == BuildCommand.Benchmark,
            PowerShellModule => packs,
            _ => false
        };

        BuildConfiguration config = BuildConfiguration.Create(directory, actions, options.Group, Uses);
        bool HasName(ResolvedAction action) => options.Name == null || action.Id.Equals(options.Name, StringComparison.OrdinalIgnoreCase);

        // A named pack still builds and tests everything first. A named test runs just that project.
        bool IsPackPrerequisite(ResolvedAction action) => packs && action is ResolvedAction<Solution> or ResolvedAction<Test>;
        T[] Select<T>() where T : ResolvedAction => config.Actions.OfType<T>().Where(action => HasName(action) || IsPackPrerequisite(action)).ToArray();

        ResolvedAction<Solution>[] solutions = Select<ResolvedAction<Solution>>();
        ResolvedAction<Test>[] tests = Select<ResolvedAction<Test>>();
        ResolvedAction<Benchmark>[] benchmarks = Select<ResolvedAction<Benchmark>>();
        ResolvedModule[] modules = Select<ResolvedModule>();
        ResolvedAction<Solution>[] producers = packs ? solutions.Where(action => action.Step.Packages.Count > 0 && HasName(action)).ToArray() : [];

        IReadOnlyDictionary<string, PackageDeclaration> packages = packs
            ? config.IndexPackages().Where(entry => producers.Contains(entry.Value.Solution)).ToDictionary(StringComparer.OrdinalIgnoreCase)
            : EmptyPackages;

        if (packs && producers.Length == 0 && modules.Length == 0)
            throw new InvalidOperationException("No matching packages for pack. Pass the expected packages to a Solution action.");

        if (command == BuildCommand.Test && options.Name != null && tests.Length == 0)
            throw new InvalidOperationException($"No test action named '{options.Name}' matches this selection.");

        if (!packs && solutions.Length == 0 && tests.Length == 0 && benchmarks.Length == 0)
            throw new InvalidOperationException($"No {command.Name()} action matches this selection. Grouped tests require --group.");

        if (options.Coverage && tests.Length == 0)
            throw new InvalidOperationException("--coverage requires at least one selected test project.");

        return new ExecutionPlan(solutions, producers, packages, tests, benchmarks, modules);
    }

    private static BuildStage[] Stage(BuildStage stage, bool planned) => planned ? [stage] : [];
}