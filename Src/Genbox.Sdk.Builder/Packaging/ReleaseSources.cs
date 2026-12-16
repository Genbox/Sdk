using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Packaging;

// The Symbols rule of the package validator compares the sources in the PDBs with the pushed commit. Without this check it reports every file of an unpushed tree after the build.
internal static class ReleaseSources
{
    // Inside a checkout a failed Git command must fail validation, even if it printed no output.
    public static string? Check(BuildSession run)
    {
        if (!BuildFiles.IsGitRoot(run.Root))
            return null;

        int changed = run.Process.GitChanges(run.Root, [":(icase)*.cs", ":(icase)*.vb", ":(icase)*.fs"]).Length;
        if (changed > 0)
            return $"Release validation compares the sources with the pushed commit. Commit and push first: {changed} source paths have uncommitted changes.";

        // The checkout of a tag in CI has no remote-tracking branches, so the commit would always look unpushed.
        if (!run.IsCi && run.Process.Capture("git", ["rev-list", "-n", "1", "HEAD", "--not", "--remotes"], run.Root).Length > 0)
            return "Release validation compares the sources with the pushed commit. Push the commit first.";

        return null;
    }
}