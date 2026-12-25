using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder;

public sealed class Solution(string path, params IReadOnlyList<Package> packages) : BuildStep(path)
{
    public IReadOnlyList<Package> Packages { get; } = packages;

    internal override string Kind => "build";

    internal override void Validate(string location)
    {
        Text(Path, $"{location}.{nameof(Path)}");
        if (!BuildFiles.IsSolution(Path) || Path.AsSpan().IndexOfAny('*', '?') >= 0 || System.IO.Path.GetFileNameWithoutExtension(Path).Length == 0)
            throw Error($"{location}.{nameof(Path)}", "expected a single .slnx file. Convert older solutions with dotnet sln migrate");
    }

    internal override ResolvedAction Resolve(string directory, string path, string location) => new ResolvedAction<Solution>(this, path, location);
}