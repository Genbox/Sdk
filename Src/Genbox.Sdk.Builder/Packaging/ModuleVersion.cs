using System.Diagnostics;
using NuGet.Versioning;

namespace Genbox.Sdk.Builder.Packaging;

internal static class ModuleVersion
{
    // The version is that of the assemblies, without build metadata. The projects, the NuGet packages of the run that they produce, and
    // --expected-version must agree. Other packages of the run, such as an analyzer with its own PackageVersion, can have another version.
    internal static string Check(string location, IReadOnlyList<PublishedProject> assemblies, IReadOnlyList<PackageMetadata> packages, string expectedVersion)
    {
        (string firstProject, _, _, string version) = assemblies[0];

        foreach ((string project, _, _, string other) in assemblies.Skip(1))
        {
            if (!string.Equals(other, version, StringComparison.Ordinal))
                throw new InvalidOperationException($"{location}: {project} has version {other}, but {firstProject} has version {version}. The projects of a module must have one version.");
        }

        foreach (PackageMetadata package in packages)
        {
            // NuGet compares package IDs without case.
            string? project = assemblies.FirstOrDefault(assembly => string.Equals(assembly.PackageId, package.Id, StringComparison.OrdinalIgnoreCase))?.Project;
            if (project != null && !string.Equals(package.Version.OriginalVersion, version, StringComparison.Ordinal))
                throw new InvalidOperationException($"{location}: the module has version {version}, but the package {package.Id} of {project} has version {package.Version}.");
        }

        if (expectedVersion.Length > 0 && !string.Equals(version, expectedVersion, StringComparison.Ordinal))
            throw new InvalidOperationException($"{location}: version {version} does not match expected {expectedVersion}.");

        return version;
    }

    // A manifest has a three-part ModuleVersion and a separate Prerelease label of only letters and digits. 1.2.3-alpha.0.5 becomes 1.2.3 and alpha05.
    internal static (string ModuleVersion, string? Prerelease) Split(string version)
    {
        if (!NuGetVersion.TryParseStrict(version, out NuGetVersion? parsed) || parsed.HasMetadata)
            throw new InvalidOperationException($"Version {version} is not Major.Minor.Patch with an optional prerelease label.");

        string core = parsed.Version.ToString(3);
        if (!parsed.IsPrerelease)
            return (core, null);

        string label = string.Concat(parsed.Release.Where(char.IsAsciiLetterOrDigit));
        if (label.Length == 0)
            throw new InvalidOperationException($"The prerelease label of version {version} has no letters or digits.");

        // A numeric NuGet prerelease cannot have leading zeros. Preserve every digit of MinVer's 0.1, 0.2, etc.
        if (label.Length > 1 && label[0] == '0' && label.All(char.IsAsciiDigit))
            label = "pre" + label;

        return (core, label);
    }

    // MinVer and the .NET SDK write the package version to AssemblyInformationalVersion, which .NET returns as the product version. The commit is build metadata.
    internal static string ReadInformationalVersion(string assembly)
    {
        if (!File.Exists(assembly))
            throw new InvalidOperationException($"The publish output has no {Path.GetFileName(assembly)}. Check that the run properties give the build and the publish the same assembly name.");

        return FileVersionInfo.GetVersionInfo(assembly).ProductVersion is { Length: > 0 } version
            ? version.Split('+')[0]
            : throw new InvalidOperationException($"{assembly} has no AssemblyInformationalVersion.");
    }
}