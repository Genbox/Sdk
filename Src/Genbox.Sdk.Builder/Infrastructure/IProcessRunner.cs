namespace Genbox.Sdk.Builder.Infrastructure;

internal interface IProcessRunner
{
    void Run(string executable, IEnumerable<string> arguments, string directory);

    // Returns only standard output, so warnings cannot corrupt machine-readable output.
    string Capture(string executable, IEnumerable<string> arguments, string directory);
}