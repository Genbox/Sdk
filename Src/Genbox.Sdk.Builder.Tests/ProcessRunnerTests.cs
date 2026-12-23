using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Tests;

public sealed class ProcessRunnerTests
{
    [Fact]
    public void Capture_WithStandardError_ReturnsOnlyStandardOutput()
    {
        ProcessRunner runner = new ProcessRunner();
        (string shell, string[] arguments) = Shell("echo warning 1>&2 & echo 42", "echo warning >&2; echo 42");

        string output = runner.Capture(shell, arguments, AppContext.BaseDirectory);

        Assert.Equal("42", output);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Run_DiagnosticsWithNonzeroExitCode_ThrowsWithExitCode(bool capture)
    {
        ProcessRunner runner = new ProcessRunner();
        (string shell, string[] arguments) = Shell("echo Api.txt(1,1): error RS0017: removed & exit /b 1", "echo 'Api.txt(1,1): error RS0017: removed'; exit 1");

        InvalidOperationException error = capture
            ? Assert.Throws<InvalidOperationException>(() => runner.Capture(shell, arguments, AppContext.BaseDirectory))
            : Assert.Throws<InvalidOperationException>(() => runner.Run(shell, arguments, AppContext.BaseDirectory));

        Assert.Contains("exit code 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Capture_FailedProcess_ReportsStandardOutputDiagnostics()
    {
        List<string> observed = new List<string>();
        ProcessRunner runner = new ProcessRunner(observed.Add);
        (string shell, string[] arguments) = Shell("echo Lib.cs(1,1): error CS1002: ; expected & exit /b 1", "echo 'Lib.cs(1,1): error CS1002: ; expected'; exit 1");

        Assert.Throws<InvalidOperationException>(() => runner.Capture(shell, arguments, AppContext.BaseDirectory));
        Assert.Contains(observed, line => line.Contains("CS1002", StringComparison.Ordinal));
    }

    // The shell of the platform, so the tests need no other tools.
    private static (string Shell, string[] Arguments) Shell(string windows, string unix) => OperatingSystem.IsWindows() ? ("cmd.exe", ["/d", "/s", "/c", windows]) : ("/bin/sh", ["-c", unix]);
}