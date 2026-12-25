using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Packaging;

namespace Genbox.Sdk.Builder.Execution;

// Validators inspect prerequisites without preparing outputs, restoring tools, or executing tasks.
internal sealed class TaskValidation(BuildSession session)
{
    private readonly HashSet<string> _checkedInputs = new HashSet<string>(BuildFiles.PathComparer);
    private readonly List<string> _errors = [];

    public static void ValidateAll(BuildSession session)
    {
        TaskValidation context = new TaskValidation(session);
        context.Validate(session.Plan);

        if (context._errors.Count > 0)
            throw new InvalidOperationException("Task validation failed:\n" + string.Join('\n', context._errors));
    }

    private void Validate(ExecutionPlan plan)
    {
        Inputs(BuildCommand.Build, plan.Solutions);
        Inputs(BuildCommand.Test, plan.Tests);
        Inputs(BuildCommand.Benchmark, plan.Benchmarks);

        foreach (ResolvedAction<PowerShellModule> module in plan.Modules)
        {
            foreach (string path in module.Step.ProjectPaths(session.Root).Prepend(module.Path))
                Input(BuildCommand.Pack, module, path);

            if (module.Step.SmokeTestPath(session.Root) is {} smokeTest)
                Require(BuildCommand.Pack, File.Exists(smokeTest), $"{module.Location}: configured smoke test does not exist: {smokeTest}");
        }

        if (plan.Modules.Count > 0)
            CheckPowerShell();

        if (session.ChecksPushedSources && ReleaseSources.Check(session) is {} error)
            Require(BuildCommand.Pack, false, error);
    }

    private void Require(BuildCommand command, bool condition, string message)
    {
        if (!condition)
            _errors.Add($"  {command}: {message}");
    }

    private void Inputs(BuildCommand command, IEnumerable<ResolvedAction> actions)
    {
        foreach (ResolvedAction action in actions)
            Input(command, action, action.Path);
    }

    private void Input(BuildCommand command, ResolvedAction action, string path)
    {
        if (_checkedInputs.Add(path))
            Require(command, File.Exists(path), $"{action.Location}: configured input does not exist: {path}");
    }

    private void CheckPowerShell()
    {
        const string required = PowerShellModuleService.Requirements;
        string? path = session.PowerShellPath;
        Require(BuildCommand.Pack, path != null, $"pwsh is not on PATH. Install {required}.");
        if (path == null)
            return;

        try
        {
            if (PowerShellModuleService.CheckPowerShell(session.Process, session.Root, path) is {} error)
                Require(BuildCommand.Pack, false, error);
        }
        catch (InvalidOperationException error)
        {
            Require(BuildCommand.Pack, false, error.Message);
        }
    }
}