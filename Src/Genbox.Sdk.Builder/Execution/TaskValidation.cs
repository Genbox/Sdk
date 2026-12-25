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
        Inputs(BuildStage.Build, plan.Solutions);
        Inputs(BuildStage.Test, plan.Tests);
        Inputs(BuildStage.Benchmark, plan.Benchmarks);

        foreach (ResolvedModule module in plan.Modules)
        {
            foreach (string path in module.Projects.Prepend(module.Path))
                Input(BuildStage.Pack, module, path);

            if (module.SmokeTest is {} smokeTest)
                Require(BuildStage.Pack, File.Exists(smokeTest), $"{module.Location}: configured smoke test does not exist: {smokeTest}");
        }

        if (plan.Modules.Count > 0 && session.PowerShell.Check() is {} unsupported)
            Require(BuildStage.Pack, false, unsupported);

        if (session.ChecksPushedSources && ReleaseSources.Check(session) is {} unpushed)
            Require(BuildStage.Pack, false, unpushed);
    }

    private void Require(BuildStage stage, bool condition, string message)
    {
        if (!condition)
            _errors.Add($"  {stage}: {message}");
    }

    private void Inputs(BuildStage stage, IEnumerable<ResolvedAction> actions)
    {
        foreach (ResolvedAction action in actions)
            Input(stage, action, action.Path);
    }

    private void Input(BuildStage stage, ResolvedAction action, string path)
    {
        if (_checkedInputs.Add(path))
            Require(stage, File.Exists(path), $"{action.Location}: configured input does not exist: {path}");
    }
}