using Genbox.Sdk.Builder.Packaging;

namespace Genbox.Sdk.Builder;

public sealed record Package
{
    private Package(string id, PackageValidation validation)
    {
        Id = id;
        Validation = validation;
    }

    public string Id { get; }
    internal PackageValidation Validation { get; }

    public static Package Library(string id) => new Package(id, PackageValidation.Library);
    public static Package PrivateLibrary(string id) => new Package(id, PackageValidation.PrivateLibrary);
    public static Package SourceGenerator(string id) => new Package(id, PackageValidation.Common);
    public static Package Tool(string id) => new Package(id, PackageValidation.Common);
}