using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

internal static class PackagingFixture
{
    public static void UseSdkPackaging(this TestDirectory directory)
    {
        foreach (string file in new[] { "Packaging.targets", "StagePackages.targets" })
            directory.Write(file, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)));

        directory.Write("Directory.Build.targets", """<Project><Import Project="Packaging.targets" /></Project>""");
    }
}