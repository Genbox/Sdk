namespace Genbox.Sdk.Builder.Infrastructure;

internal static class CiEnvironment
{
    public static string? GitHubActions => Environment.GetEnvironmentVariable("GITHUB_ACTIONS");
    public static string? Ci => Environment.GetEnvironmentVariable("CI");
    public static bool IsGitHubActions => IsTrue(GitHubActions);

    public static bool IsCi(bool requested, string? githubActions, string? ci) => requested || IsTrue(githubActions) || ci == "1" || IsTrue(ci);

    private static bool IsTrue(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}