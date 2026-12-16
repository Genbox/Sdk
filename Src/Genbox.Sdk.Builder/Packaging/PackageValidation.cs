using Meziantou.Framework;
using Meziantou.Framework.NuGetPackageValidation;
using static Meziantou.Framework.NuGetPackageValidation.NuGetPackageValidationRules;

namespace Genbox.Sdk.Builder.Packaging;

internal sealed record PackageValidation(IReadOnlyList<NuGetPackageValidationRule> Rules, string Description, bool RequiresSymbols = false, bool ValidatesSourceLink = false)
{
    public static readonly PackageValidation Common = new PackageValidation([AuthorMustBeSet, DescriptionMustBeSet, LicenseMustBeSet, ReadmeMustBeSet, RepositoryMustBeSet, TagsMustBeSet, AssembliesMustBeOptimized], "metadata, optimization");

    public static readonly PackageValidation PrivateLibrary = new PackageValidation([.. Common.Rules, XmlDocumentationMustBePresent], Common.Description + ", XML documentation", true);

    public static readonly PackageValidation Library = new PackageValidation([.. PrivateLibrary.Rules, Symbols], PrivateLibrary.Description + ", Source Link", true, true);

    // Returns one line per failed rule. Builder is a console app without a synchronization context, so waiting cannot deadlock.
    public IEnumerable<string> Validate(string package)
    {
#pragma warning disable VSTHRD002
        NuGetPackageValidationResult result = NuGetPackageValidator.ValidateAsync(FullPath.FromPath(package), Rules, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        return result.Errors.Select(error => $"{Path.GetFileName(package)}: NPV{error.ErrorCode} {error.Message}" + (error.FileName is { Length: > 0 } file ? $" ({file})" : ""));
    }
}