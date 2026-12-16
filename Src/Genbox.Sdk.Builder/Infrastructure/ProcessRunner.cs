using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Genbox.Sdk.Builder.Infrastructure;

internal sealed class ProcessRunner(Action<string>? observe = null)
{
    public void Run(string executable, IEnumerable<string> arguments, string directory) => Execute(executable, arguments, directory, null);

    // Keep stderr out of machine-readable stdout.
    public string Capture(string executable, IEnumerable<string> arguments, string directory) => Execute(executable, arguments, directory, new StringBuilder());

    // Disabling rename detection gives each NUL-delimited entry one status prefix and one path.
    public string[] GitChanges(string directory, IEnumerable<string> paths, bool includeIgnored = false)
    {
        List<string> arguments = ["--no-optional-locks", "status", "--porcelain=v1", "-z", "--no-renames", "--untracked-files=all"];
        if (includeIgnored)
            arguments.Add("--ignored");

        string status = Capture("git", [.. arguments, "--", .. paths], directory);
        return status.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry[3..]).ToArray();
    }

    private string Execute(string executable, IEnumerable<string> arguments, string directory, StringBuilder? stdout)
    {
        ProcessStartInfo start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // The tools that Builder starts send no telemetry, print no banner, and create no development certificate.
        start.Environment["DOTNET_NOLOGO"] = "true";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "true";
        start.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";

        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);

        Console.Error.WriteLine($"[{directory}] {Quote(executable)} " + string.Join(' ', start.ArgumentList.Select(Quote)));
        using Process process = Start(start);
        process.OutputDataReceived += (_, e) =>
        {
            if (stdout == null)
                Log(e.Data, Console.Error);
            else if (e.Data != null)
                stdout.AppendLine(e.Data);
        };

        process.ErrorDataReceived += (_, e) => Log(e.Data, Console.Error);

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        // Leading spaces can be part of a path or a Git status column.
        string output = stdout?.ToString().TrimEnd('\r', '\n') ?? "";

        if (process.ExitCode != 0)
        {
            // Captured stdout skipped the observer. On failure its diagnostics belong in the summary too.
            foreach (string line in output.Split('\n'))
                observe?.Invoke(line.TrimEnd('\r'));

            if (output.Length > 0)
                Console.Error.WriteLine(output);

            throw new InvalidOperationException($"{executable} in {directory} failed (exit code {process.ExitCode}).");
        }

        return output;
    }

    private static string Quote(string value) => value.Any(char.IsWhiteSpace) ? "\"" + value.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"" : value;

    private static Process Start(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start) ?? throw new InvalidOperationException($"Could not start {start.FileName}.");
        }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException($"Could not start {start.FileName}: {error.Message}", error);
        }
    }

    private void Log(string? line, TextWriter log)
    {
        if (line == null)
            return;

        observe?.Invoke(line);
        log.WriteLine(line);
    }
}