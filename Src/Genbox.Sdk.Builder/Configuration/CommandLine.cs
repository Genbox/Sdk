using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Configuration;

// Reads "<action> --option value --option=value --flag".
internal sealed class CommandLine
{
    private static readonly BuildCommand[] All = Enum.GetValues<BuildCommand>();
    private static readonly BuildCommand[] Builds = [BuildCommand.Build, BuildCommand.Test, BuildCommand.Pack, BuildCommand.Benchmark];

    private static readonly CommandLineOption[] Options =
    [
        new CommandLineOption("--help", null, "Show this help.", All, (line, _) => line.Help = true),
        new CommandLineOption("--name", "<action>", "Select a solution, project, manifest or named benchmark.", Builds, (line, value) => line.Name = value),
        new CommandLineOption("--group", "<group>", "Select an opt-in test group.", [BuildCommand.Test, BuildCommand.List], (line, value) => line.Group = value),
        new CommandLineOption("--configuration", "<name>", "MSBuild configuration. Default: Release.", Builds, (line, value) => line.Configuration = value),
        new CommandLineOption("--property", "Name=Value", "Set an MSBuild property. Repeat for more.", Builds, (line, value) => line.AddProperty(value)) { Repeatable = true },
        new CommandLineOption("--output", "<directory>", "Output directory, relative to Build.cs.", Builds, (line, value) => line.Output = value),
        new CommandLineOption("--coverage", null, "Collect and render test coverage.", [BuildCommand.Test, BuildCommand.Pack], (line, _) => line.Coverage = true),
        new CommandLineOption("--binlog", null, "Write MSBuild binary logs under logs/ in the output directory.", Builds, (line, _) => line.Binlog = true),
        new CommandLineOption("--continuous-integration", null, "Use locked restores and CI build settings.", Builds, (line, _) => line.ContinuousIntegration = true),
        new CommandLineOption("--validate-release", null, "Check release metadata and run the package validation rules.", [BuildCommand.Pack], (line, _) => line.ValidateRelease = true),
        new CommandLineOption("--expected-version", "<v>", "Require this version of the packages and the PowerShell modules.", [BuildCommand.Pack], (line, value) => line.ExpectedVersion = value),
        new CommandLineOption("--apply", null, "Replace the outdated files in full if they have no local edits.", [BuildCommand.Update], (line, _) => line.Apply = true)
    ];

    private readonly Dictionary<string, string> _properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Properties => _properties;
    public BuildCommand Command { get; private set; } = BuildCommand.Test;
    public string Configuration { get; private set; } = "Release";
    public string? Output { get; private set; }
    public string? Name { get; private set; }
    public string? Group { get; private set; }
    public string? ExpectedVersion { get; private set; }
    public bool Coverage { get; private set; }
    public bool Binlog { get; private set; }
    public bool ContinuousIntegration { get; private set; }
    public bool ValidateRelease { get; private set; }
    public bool Help { get; private set; }
    public bool Apply { get; private set; }

    public static string HelpText => $"""
                                      Genbox.Sdk.Builder runs the actions that Build.cs configures.

                                        dotnet Build.cs -- <action> [options]
                                        dotnet Build.cs -- list [--group <group>]
                                        dotnet Build.cs -- update [--apply]

                                      Supported options by action:
                                        {string.Join("\n  ", All.Select(DescribeCommand))}

                                      Options:
                                      {string.Join('\n', Options.AsEnumerable())}

                                      Only pack creates packages: the declared NuGet packages, and the PowerShell modules in powershell/.
                                      Without --apply, update previews the changes to global.json and the shared rule and Rider files.

                                      Pass a nonempty value separately or after "=". Flags take no value. Without "--", dotnet reads options such as --help itself.
                                      """;

    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        CommandLine result = new CommandLine();
        HashSet<CommandLineOption> seen = [];
        bool hasAction = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
                throw new InvalidOperationException("Arguments must not be blank.");

            if (!arg.StartsWith('-'))
            {
                if (hasAction)
                    throw new InvalidOperationException($"Unexpected argument: {arg}");

                result.Command = CommandNames.Parse(arg);
                hasAction = true;
                continue;
            }

            int separator = arg.IndexOf('=', StringComparison.Ordinal);
            string name = separator < 0 ? arg : arg[..separator];
            string? value = separator < 0 ? null : arg[(separator + 1)..];
            CommandLineOption? option = Array.Find(Options, option => option.Name == name);
            if (option == null)
                throw new InvalidOperationException($"Unknown option: {arg}. Run with --help to list the options.");

            if (option.ValueName == null && value != null)
                throw new InvalidOperationException($"{name} takes no value.");

            if (!seen.Add(option) && !option.Repeatable)
                throw new InvalidOperationException($"Duplicate option: {name}");

            if (option.ValueName != null)
            {
                if (value == null && i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    value = args[++i];

                if (string.IsNullOrWhiteSpace(value))
                    throw new InvalidOperationException($"{name} needs a nonempty value.");
            }

            option.Apply(result, value ?? "");
        }

        result.Validate(seen);
        return result;
    }

    private void Validate(HashSet<CommandLineOption> seen)
    {
        if (Help && Apply)
            throw new InvalidOperationException("Use only one of --help or --apply.");

        foreach (CommandLineOption option in seen)
        {
            if (!option.Commands.Contains(Command))
                throw new InvalidOperationException($"{Command.Name()} does not support {option.Name}. Run with --help to see supported options.");
        }

        if (Properties.ContainsKey("Configuration"))
            throw new InvalidOperationException("Use --configuration to set the build configuration.");

        if (!Patterns.IsConfigurationName(Configuration))
            throw new InvalidOperationException("--configuration must be a name without a path.");
    }

    private void AddProperty(string value)
    {
        int separator = value.IndexOf('=', StringComparison.Ordinal);
        if (separator <= 0 || !Patterns.PropertyNameRegex.IsMatch(value[..separator]))
            throw new InvalidOperationException("Use --property Name=Value.");

        if (!_properties.TryAdd(value[..separator], value[(separator + 1)..]))
            throw new InvalidOperationException($"Duplicate property '{value[..separator]}' (names are case-insensitive).");
    }

    private static string DescribeCommand(BuildCommand command) => $"{command.Name(),-10} {string.Join(' ', Options.Where(option => option.Commands.Contains(command)).Select(option => option.Name))}";
}