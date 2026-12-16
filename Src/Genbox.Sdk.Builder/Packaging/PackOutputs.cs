using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Packaging;

// Pack in a work directory, so a failed pack leaves the packages of the previous run alone.
internal sealed class PackOutputs(BuildSession run) : IDisposable
{
    private const string Marker = ".genbox-pack";
    private readonly string _root = BuildFiles.RecreateOwned(run.Output, ".pack");

    public string Packages => Path.Combine(_root, Path.GetFileName(run.Packages));
    public string Modules => Path.Combine(_root, Path.GetFileName(run.PowerShellModules));
    public string NuGetWork => Path.Combine(_root, "work", "nuget");
    public string PowerShellWork => Path.Combine(_root, "work", "powershell");

    public void Dispose()
    {
        try
        {
            BuildFiles.DeleteOwned(_root, run.Output);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A locked file must not fail a completed pack. The next one clears the directory.
            Console.Error.WriteLine($"Warning: could not clean up {_root}. {error.Message}");
        }
    }

    public void Commit()
    {
        (string Destination, string Staged, bool Selected)[] outputs =
        [
            (run.Packages, Packages, run.Plan.PackageSolutions.Count > 0),
            (run.PowerShellModules, Modules, run.Plan.Modules.Count > 0)
        ];

        // Check both destinations before replacing either one.
        foreach ((string Destination, string Staged, bool Selected) output in outputs)
        {
            if (output.Selected && Path.Exists(output.Destination) && !IsManaged(output.Destination))
                throw new InvalidOperationException($"Builder does not own {output.Destination}. Move it aside or choose another --output directory.");
        }

        foreach ((string Destination, string Staged, bool Selected) output in outputs)
        {
            if (IsManaged(output.Destination))
                Directory.Move(output.Destination, output.Staged + ".previous");

            if (!output.Selected)
                continue;

            File.WriteAllText(Path.Combine(output.Staged, Marker), Path.GetFileName(output.Destination));
            Directory.Move(output.Staged, output.Destination);
        }
    }

    private static bool IsManaged(string directory)
    {
        string marker = Path.Combine(directory, Marker);
        return File.Exists(marker)
               && !File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)
               && !File.GetAttributes(marker).HasFlag(FileAttributes.ReparsePoint)
               && File.ReadAllText(marker) == Path.GetFileName(directory);
    }
}