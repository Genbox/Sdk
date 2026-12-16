namespace Genbox.Sdk.Builder.Configuration;

internal static class CommandNames
{
    private static readonly Dictionary<string, BuildCommand> Commands = Enum.GetValues<BuildCommand>().ToDictionary(command => command.Name(), StringComparer.OrdinalIgnoreCase);

    public static string Name(this BuildCommand command) => command.ToString().ToLowerInvariant();

    public static BuildCommand Parse(string name) => Commands.TryGetValue(name, out BuildCommand command)
        ? command
        : throw new InvalidOperationException($"Unknown action '{name}'. Run with --help to list the actions.");
}