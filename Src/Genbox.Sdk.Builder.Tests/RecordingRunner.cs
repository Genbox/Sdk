using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Tests;

// Records the commands of a session instead of running them.
internal sealed class RecordingRunner : IProcessRunner
{
    public List<IReadOnlyList<string>> Commands { get; } = [];
    public bool FailFirst { get; init; }

    public void Run(string executable, IEnumerable<string> arguments, string directory)
    {
        Commands.Add([.. arguments]);
        if (FailFirst && Commands.Count == 1)
            throw new InvalidOperationException();
    }

    public string Capture(string executable, IEnumerable<string> arguments, string directory)
    {
        Run(executable, arguments, directory);
        return """{"Properties":{"TargetFileName":"Lib.dll","PackageId":"My.Lib"}}""";
    }
}