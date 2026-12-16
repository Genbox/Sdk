#pragma warning disable MA0182 // The compiler checks this sample without running it.
using System;
using System.Diagnostics;

namespace Genbox.Hello;

internal static class BannedCheck
{
    internal static void Check(TimeProvider clock, long timestamp, Type type, string path, string[] args, System.Security.SecureString password)
    {
        _ = clock.GetLocalNow(); // RS0030
        _ = DateTime.FromFileTime(timestamp); // RS0030
        _ = new System.Text.UTF7Encoding(); // RS0030
        _ = Tuple.Create(1, 2); // RS0030
        _ = new Tuple<int, int>(1, 2); // RS0030
        using var first = Process.Start(path, args); // RS0030
        using var second = Process.Start(path, "user", password, "domain"); // RS0030
        using var third = Process.Start(path, "args", "user", password, "domain"); // RS0030
        _ = System.Reflection.Assembly.GetAssembly(type); // RS0030
        _ = Environment.TickCount; // RS0030

        _ = clock.GetUtcNow();
        _ = DateTime.FromFileTimeUtc(timestamp);
        _ = System.Text.Encoding.UTF8;
        _ = (1, 2);
        var start = new ProcessStartInfo(path, args) { UseShellExecute = false };
        if (OperatingSystem.IsWindows())
            start.Password = password;

        using var process = Process.Start(start);
        _ = type.Assembly;
        _ = Environment.TickCount64;
    }
}