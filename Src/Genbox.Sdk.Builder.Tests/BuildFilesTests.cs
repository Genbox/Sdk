using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Tests;

namespace Genbox.Sdk.Builder.Tests;

public sealed class BuildFilesTests
{
    // Starting a process by name on Windows appends only .exe, so a pwsh.cmd shim would pass validation and then fail to start.
    [Fact]
    public void FindCommand_WithShimsAndExecutables_FindsOnlyWhatProcessStartRuns()
    {
        using TestDirectory directory = new TestDirectory();
        string shims = Path.GetDirectoryName(directory.Write("shims/pwsh.cmd"))!;
        directory.Write("shims/pwsh.bat");
        string tools = Path.GetDirectoryName(directory.Write("tools/pwsh.exe"))!;
        string unix = Path.GetDirectoryName(directory.Write("bin/pwsh"))!;
        string path = string.Join(Path.PathSeparator, shims, "\"" + tools + "\"", unix);

        Assert.Equal(Path.Combine(tools, "pwsh.exe"), BuildFiles.FindCommand("pwsh", path, true));
        Assert.Equal(Path.Combine(unix, "pwsh"), BuildFiles.FindCommand("pwsh", path, false));
        Assert.Equal(Path.Combine(unix, "pwsh"), BuildFiles.FindCommand("pwsh", Path.GetRelativePath(Environment.CurrentDirectory, unix), false));
        Assert.Equal(Path.Combine(shims, "pwsh.cmd"), BuildFiles.FindCommand("pwsh.cmd", path, true));
        Assert.Null(BuildFiles.FindCommand("pwsh", shims, true));
        Assert.Null(BuildFiles.FindCommand("missing", path, true));
        Assert.Null(BuildFiles.FindCommand("pwsh", null, false));
    }
}