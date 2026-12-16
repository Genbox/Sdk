using System.Diagnostics;
using System.Text.Json;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Roles.Tests;

// A temporary repository whose projects import the role SDKs from this checkout.
internal sealed class SdkRepository : IDisposable
{
    public const string DefaultBody = "<PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>";

    private readonly TestDirectory _directory = new TestDirectory();

    public SdkRepository()
    {
        // The projects use the .NET SDK this checkout pins, and global.json marks the repository root.
        File.Copy(Path.Combine(Checkout, "global.json"), Path.Combine(Root, "global.json"));

        // MSBuild stops at the first Directory.Build file. Empty ones keep files above the temporary directory out. A test can replace them.
        _directory.Write("Directory.Build.props", "<Project />");
        _directory.Write("Directory.Build.targets", "<Project />");
    }

    internal static string Checkout { get; } = FindCheckout();

    public string Root => _directory.Root;

    public void Dispose() => _directory.Dispose();

    public string AddProject(string name, string role, string body = DefaultBody)
    {
        string sdk = Path.Combine(Checkout, "Src", "Genbox.Sdk." + role, "Sdk").Replace('\\', '/');
        return AddFile($"Src/{name}/{name}.csproj", $"""
                                                     <Project>
                                                       <Import Project="{sdk}/Sdk.props" />
                                                       {body}
                                                       <Import Project="{sdk}/Sdk.targets" />
                                                     </Project>
                                                     """);
    }

    public string AddFile(string relativePath, string content) => _directory.Write(relativePath, content);

    // Reads properties and items after evaluation, or after the targets in the arguments have run.
    public Evaluation Evaluate(string project, string[] properties, string[]? items = null, params string[] arguments)
    {
        ProcessStartInfo startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        // The test host's MSBuild settings must not reach the child process. Neither must a CI environment: a test that
        // depends on CI behaviour sets the property itself.
        foreach (string variable in (string[])["MSBuildSDKsPath", "MSBUILD_EXE_PATH", "MSBuildExtensionsPath", "GITHUB_ACTIONS", "CI", "TF_BUILD", "ContinuousIntegrationBuild"])
            startInfo.Environment.Remove(variable);

        // Without its own file, NuGet would search above the temporary directory for central package versions.
        startInfo.Environment["DirectoryPackagesPropsPath"] = Path.Combine(Root, "Directory.Packages.props");

        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(project);
        startInfo.ArgumentList.Add("-nologo");

        // Two or more requested values make MSBuild answer in JSON.
        bool solution = project.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase);

        if (!solution)
        {
            foreach (string property in properties.Append("MSBuildProjectName").Append("MSBuildProjectFile"))
                startInfo.ArgumentList.Add("-getProperty:" + property);
        }

        foreach (string item in items ?? [])
            startInfo.ArgumentList.Add("-getItem:" + item);

        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        // Drain stderr separately so warnings cannot interrupt the JSON written to stdout.
        using Process process = Process.Start(startInfo)!;

        // Keep draining both pipes until MSBuild exits, even if the test is cancelled.
        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        Task<string> errors = process.StandardError.ReadToEndAsync(CancellationToken.None);

        // A stuck build node fails one test instead of hanging the run.
        if (!process.WaitForExit(TimeSpan.FromMinutes(5)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"MSBuild did not finish {project} within five minutes.");
        }

        // MSBuild has exited. Finish reading its pipes before returning to synchronous tests.
#pragma warning disable VSTHRD002
        string stdout = standardOutput.GetAwaiter().GetResult();
        string output = stdout + errors.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        int json = stdout.IndexOf('{', StringComparison.Ordinal);
        if (solution || process.ExitCode != 0 || json < 0)
            return new Evaluation { ExitCode = process.ExitCode, Output = output };

        Evaluation result = JsonSerializer.Deserialize<Evaluation>(stdout[json..])!;
        return result with { Output = output };
    }

    private static string FindCheckout()
    {
        for (DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Genbox.Sdk.slnx")))
                return directory.FullName;
        }

        throw new InvalidOperationException("The tests run from a build inside the Genbox.Sdk checkout.");
    }
}