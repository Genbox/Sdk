using System.Text.RegularExpressions;

namespace Genbox.Sdk.Builder.Infrastructure;

internal static partial class Patterns
{
    internal const int TimeoutMilliseconds = 5000;

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.None, TimeoutMilliseconds)]
    internal static partial Regex PropertyNameRegex { get; }

    [GeneratedRegex(@"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z", RegexOptions.None, TimeoutMilliseconds)]
    internal static partial Regex NameRegex { get; }

    // The configuration names a directory under artifacts/build, so it must stay one relative segment.
    internal static bool IsConfigurationName(string name) => name is not ("." or "..") && name.IndexOfAny(['/', '\\', ':']) < 0 && !Path.IsPathRooted(name);
}