namespace Genbox.Sdk.Builder.Configuration;

// An option without a value name is a flag.
internal sealed record CommandLineOption(string Name, string? ValueName, string Description, BuildCommand[] Commands, Action<CommandLine, string> Apply)
{
    public bool Repeatable { get; init; }

    public override string ToString() => $"  {(ValueName == null ? Name : $"{Name} {ValueName}"),-26} {Description}";
}