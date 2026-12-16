namespace Genbox.Sdk.Roles.Tests;

// The shared configuration suppresses a rule in favor of the owners in its "# Covered by" comment. Each owner must be available.
internal static class DiagnosticCoverage
{
    public static void Validate(GlobalConfig config, GlobalConfig shared, HashSet<string> enabled)
    {
        foreach ((string id, string owner) in shared.Coverage)
        {
            if (config == shared && config.Find(id)?.Value != "none")
                config.Report(config.Find(id)?.Line ?? 1, $"Expected {id} to be suppressed in favor of {owner}.");

            if (enabled.Contains(owner) || enabled.Contains(id))
                continue;

            if (config.Role == "Genbox.Sdk.Test" && CoveredInTests(id, enabled))
                continue;

            config.Report(config.Find(owner)?.Line ?? 1, $"{id} relies on unavailable diagnostic {owner} in {config.Role}.");
        }
    }

    // Test projects use CA2211 for visible mutable fields and deliberately omit class sealing and loop concatenation checks.
    private static bool CoveredInTests(string id, HashSet<string> enabled) => id is "RCS1225" or "SS058" || (id == "MA0069" && enabled.Contains("CA2211"));
}