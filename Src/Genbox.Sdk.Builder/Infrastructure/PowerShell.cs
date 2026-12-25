using System.Text;

namespace Genbox.Sdk.Builder.Infrastructure;

// The pwsh on PATH, which packs the modules.
internal sealed class PowerShell(IProcessRunner process, string root)
{
    private static readonly string[] Options = ["-NoLogo", "-NoProfile", "-NonInteractive"];

    private string Executable => field ??= BuildFiles.FindCommand("pwsh")
                                           ?? throw new InvalidOperationException("pwsh is not on PATH. Install PowerShell 7.5 or later, or 7.4 with PSResourceGet 1.1 or later.");

    // Returns why this PowerShell cannot pack modules, or null.
    public string? Check()
    {
        try
        {
            string found = process.Capture(Executable, [.. Options, "-Command", Encoding.UTF8.GetString(BuildFiles.Resource("PowerShellRequirements.ps1"))], root);
            return found.Length == 0 ? null : $"pwsh is {found}. PowerShell modules need PSResourceGet 1.1 or later. Use PowerShell 7.5 or later, or run Install-PSResource Microsoft.PowerShell.PSResourceGet.";
        }
        catch (InvalidOperationException error)
        {
            return error.Message;
        }
    }

    public void Run(string script, IEnumerable<string> arguments) => process.Run(Executable, [.. Options, "-File", script, .. arguments], root);
}
