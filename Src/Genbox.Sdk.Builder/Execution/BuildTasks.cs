using Genbox.Sdk.Builder.Actions;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Builder.Reporting;

namespace Genbox.Sdk.Builder.Execution;

internal static class BuildTasks
{
    public static void Execute(BuildSession session)
    {
        foreach (BuildStage stage in session.Plan.Stages)
            session.Summary.Measure(stage, () => ExecuteStage(session, stage));
    }

    private static void ExecuteStage(BuildSession session, BuildStage stage)
    {
        switch (stage)
        {
            case BuildStage.Prepare:
                session.Prepare();
                break;
            case BuildStage.Build:
                BuildSolutions(session);
                break;
            case BuildStage.Test:
                ExecuteTest(session);
                break;
            case BuildStage.Pack:
                ExecutePack(session);
                break;
            case BuildStage.Benchmark:
                new BenchmarkService(session).Benchmark();
                break;
            default:
                throw new InvalidOperationException($"Unknown stage '{stage}'.");
        }
    }

    internal static void BuildSolutions(BuildSession session)
    {
        foreach (ResolvedAction<Solution> solution in session.Plan.Solutions)
            session.DotNet.Build(solution.Path);
    }

    internal static void TestAll(BuildSession session)
    {
        foreach (ResolvedAction<Test> test in session.Plan.Tests)
            session.DotNet.Test(test.Path, session.ResultsDirectory(test));
    }

    private static void ExecuteTest(BuildSession session)
    {
        bool passed = false;

        try
        {
            TestAll(session);
            passed = true;
        }
        finally
        {
            TestReport.Write(session, passed);
        }
    }

    private static void ExecutePack(BuildSession session)
    {
        using PackOutputs outputs = new PackOutputs(session);
        IReadOnlyList<PackageMetadata> packages = session.Plan.PackageSolutions.Count > 0 ? new PackageService(session).Stage(outputs.Packages, outputs.NuGetWork) : [];
        if (session.Plan.Modules.Count > 0)
            new PowerShellModuleService(session).Stage(outputs.Modules, outputs.PowerShellWork, packages);

        outputs.Commit();
    }
}