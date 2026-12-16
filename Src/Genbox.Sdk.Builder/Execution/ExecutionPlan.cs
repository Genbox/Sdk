using System.Collections.ObjectModel;
using Genbox.Sdk.Builder.Configuration;

namespace Genbox.Sdk.Builder.Execution;

internal sealed record ExecutionPlan(
    IReadOnlyList<BuildStage> Stages,
    IReadOnlyList<ResolvedAction<Solution>> Solutions,
    IReadOnlyList<ResolvedAction<Solution>> PackageSolutions,
    IReadOnlyDictionary<string, PackageDeclaration> Packages,
    IReadOnlyList<ResolvedAction<Test>> Tests,
    IReadOnlyList<ResolvedAction<Benchmark>> Benchmarks,
    IReadOnlyList<ModulePlan> Modules)
{
    private static readonly IReadOnlyDictionary<string, PackageDeclaration> EmptyPackages = ReadOnlyDictionary<string, PackageDeclaration>.Empty;

    public bool RunsTests => Tests.Count > 0;

    public static BuildConfiguration List(string directory, IReadOnlyList<BuildStep> actions, string? group = null) => BuildConfiguration.Create(directory, actions, group, step => group == null || (step is Test test && string.Equals(test.Group, group, StringComparison.OrdinalIgnoreCase)));

    public static ExecutionPlan Create(string directory, IReadOnlyList<BuildStep> actions, CommandLine options)
    {
        BuildCommand command = options.Command;
        bool packs = command == BuildCommand.Pack;
        bool buildSolutions = command is BuildCommand.Build or BuildCommand.Pack
                              || (command == BuildCommand.Test && options.Name.Length == 0 && options.Group == null);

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
        IReadOnlyList<ResolvedAction> available = config.Actions;
        bool Matches(ResolvedAction action) => options.Name.Length == 0 || action.Id.Equals(options.Name, StringComparison.OrdinalIgnoreCase);

        // A named pack keeps every default prerequisite. A named test runs just that project.
        ResolvedAction<Solution>[] solutions = buildSolutions ? available.OfType<ResolvedAction<Solution>>().Where(action => packs || Matches(action)).ToArray() : [];
        ResolvedAction<Test>[] tests = available.OfType<ResolvedAction<Test>>().Where(action => packs || Matches(action)).ToArray();
        ResolvedAction<Benchmark>[] benchmarks = available.OfType<ResolvedAction<Benchmark>>().Where(Matches).ToArray();
        ModulePlan[] modules = available.OfType<ModulePlan>().Where(Matches).ToArray();
        ResolvedAction<Solution>[] producers = packs
            ? available.OfType<ResolvedAction<Solution>>().Where(action => action.Step.Packages.Count > 0 && Matches(action)).ToArray()
            : [];

        IReadOnlyDictionary<string, PackageDeclaration> packages = packs ? config.IndexPackages(producers) : EmptyPackages;

        if (packs && producers.Length == 0 && modules.Length == 0)
            throw new InvalidOperationException("No matching packages for pack. Pass the expected packages to a Solution action.");

        if (command == BuildCommand.Test && options.Name.Length > 0 && tests.Length == 0)
            throw new InvalidOperationException($"No test action named '{options.Name}' matches this selection.");

        if (!packs && solutions.Length == 0 && tests.Length == 0 && benchmarks.Length == 0)
            throw new InvalidOperationException($"No {command.Name()} action matches this selection. Grouped tests require --group.");

        if (options.Coverage && tests.Length == 0)
            throw new InvalidOperationException("--coverage requires at least one selected test project.");

        List<BuildStage> stages = [BuildStage.Prepare];
        if (solutions.Length > 0)
            stages.Add(BuildStage.Build);

        if (tests.Length > 0)
            stages.Add(BuildStage.Test);

        if (packs)
            stages.Add(BuildStage.Pack);

        if (benchmarks.Length > 0)
            stages.Add(BuildStage.Benchmark);

        return new ExecutionPlan(stages, solutions, producers, packages, tests, benchmarks, modules);
    }
}