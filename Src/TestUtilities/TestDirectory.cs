using System.Text;

namespace Genbox.Sdk.Tests;

internal sealed class TestDirectory : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("genbox-tests-").FullName;

    public void Dispose()
    {
        // On Windows a build process can briefly hold its working directory open after the command exits.
        const int sharingViolation = unchecked((int)0x80070020);

        for (int attempt = 0;; attempt++)
        {
            try
            {
                Directory.Delete(Root, true);
                return;
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && error.HResult == sharingViolation && attempt < 10)
            {
                Thread.Sleep(100);
            }
        }
    }

    public string Write(string relativePath, string content = "", Encoding? encoding = null)
    {
        string path = Path.GetFullPath(relativePath, Root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (encoding == null)
            File.WriteAllText(path, content);
        else
            File.WriteAllText(path, content, encoding);

        return path;
    }
}