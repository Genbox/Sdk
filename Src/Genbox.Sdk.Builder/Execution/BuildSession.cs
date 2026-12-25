using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Packaging;
using Genbox.Sdk.Builder.Reporting;

namespace Genbox.Sdk.Builder.Execution;

// Per-invocation state. One run has one configuration and one set of MSBuild properties.
internal sealed class BuildSession : IDisposable
{
    private readonly Stack<FileStream> _locks = new Stack<FileStream>();

    public BuildSession(string directory, IReadOnlyList<BuildStep> actions, CommandLine options, BuildSummary? summary = null, IProcessRunner? process = null)
    {
        Options = options;
        Root = directory;
        Output = options.Output is {} output
            ? Path.GetFullPath(output, Root)
            : Path.Combine(Root, "artifacts", "build", Configuration.ToLowerInvariant());

        if (options.Group is {} group)
            Output = Path.Combine(Output, "groups", group.ToLowerInvariant());

        Plan = ExecutionPlan.Create(directory, actions, options);
        Summary = summary ?? new BuildSummary();
        Process = process ?? new ProcessRunner(Summary.ObserveDiagnostic);
        Git = new GitRepository(Process, Root);
        DotNet = new DotNetService(Process, options, Root, Output);
    }

    public CommandLine Options { get; }
    public ExecutionPlan Plan { get; }
    public DotNetService DotNet { get; }
    public IProcessRunner Process { get; }
    public GitRepository Git { get; }
    public BuildSummary Summary { get; }
    public string Action => Options.Command.Name();
    public string Root { get; }
    public string Output { get; }
    public string Configuration => Options.Configuration;
    public string Packages => Path.Combine(Output, "packages");
    public string PowerShellPath => field ??= BuildFiles.FindCommand("pwsh") ?? throw new InvalidOperationException($"pwsh is not on PATH. Install {PowerShellModuleService.Requirements}.");
    public string PowerShellModules => Path.Combine(Output, "powershell");
    public string TestResults => Path.Combine(Output, "TestResults");
    public bool IsCi => CiEnvironment.IsCi(Options.ContinuousIntegration);
    public bool ReleaseValidation => Options.ValidateRelease;
    public bool ChecksPushedSources => ReleaseValidation && Plan.Packages.Values.Any(entry => entry.Package.Validation.ValidatesSourceLink);

    public void Dispose()
    {
        while (_locks.TryPop(out FileStream? file))
            file.Dispose();
    }

    public string ResultsDirectory(ResolvedAction<Test> test) => Path.Combine(TestResults, test.Id);

    public void Prepare()
    {
        // bin/obj belong to the checkout even when output directories differ.
        Acquire(Path.Combine(Root, "artifacts", ".build.workspace.lock"));
        Acquire(Path.Combine(Output, ".build.lock"));
        if (!Plan.RunsTests)
            return;

        if (Options.Coverage)
            CoverageReport.Clear(this);

        BuildFiles.RecreateOwned(Output, "TestResults");
    }

    private void Acquire(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);

        try
        {
            _locks.Push(new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException error)
        {
            throw new InvalidOperationException($"Another build owns {file}. Wait for it to finish or use a separate checkout.", error);
        }
    }
}