#pragma warning disable MA0182 // The compiler checks this sample without running it.
namespace Genbox.Greeter;

internal static class AwaitCheck
{
    internal static async System.Threading.Tasks.Task RunAsync(System.Threading.Tasks.Task task) => await task;
}