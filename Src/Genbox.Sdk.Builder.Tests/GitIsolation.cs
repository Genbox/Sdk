using Genbox.Sdk.Builder.Tests;

[assembly: AssemblyFixture(typeof(GitIsolation))]

namespace Genbox.Sdk.Builder.Tests;

// Git and Builder must see only the temporary repositories of the tests. A test run from a Git hook inherits GIT_DIR and
// GIT_INDEX_FILE of the caller's repository, and the user's Git configuration can add hooks, templates, or signing.
internal sealed class GitIsolation
{
    public GitIsolation()
    {
        foreach (string name in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
            Environment.SetEnvironmentVariable(name, null);

        string config = Path.Combine(AppContext.BaseDirectory, "empty.gitconfig");
        File.WriteAllText(config, "");
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", config);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");

        // The test directories are under the temporary directory. A repository above it must not become a session root.
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    }
}