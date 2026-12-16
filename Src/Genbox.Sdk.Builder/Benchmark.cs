namespace Genbox.Sdk.Builder;

/// <summary>Runs a BenchmarkDotNet project.</summary>
public sealed class Benchmark(string path) : BuildStep(path)
{
    public string? Name { get; init; }

    /// <summary>BenchmarkDotNet filter patterns.</summary>
    public IReadOnlyList<string> Filter { get; init; } = ["*"];

    internal override string Kind => "benchmark";

    internal override void Validate(string location)
    {
        Text(Path, location + ".Path");
        if (Name != null && Path.Contains('*', StringComparison.Ordinal))
            throw Error(location + ".Name", "a named benchmark must specify one project. Remove Name or use an explicit project");

        Identifier(Name, location + ".Name");
        if (Filter.Count == 0)
            throw Error(location + ".Filter", "must not be empty");

        for (int i = 0; i < Filter.Count; i++)
        {
            if (Text(Filter[i], $"{location}.Filter[{i}]").StartsWith('-'))
                throw Error(location + ".Filter", "benchmark patterns cannot start with '-'");
        }
    }
}