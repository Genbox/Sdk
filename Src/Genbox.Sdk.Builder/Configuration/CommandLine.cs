using Genbox.Sdk.Builder.Infrastructure;

namespace Genbox.Sdk.Builder.Configuration;

// Reads "<action> --option value --option=value --flag".
internal sealed class CommandLine
{
    private static readonly string[] BuildOptions = ["--help", "--configuration", "--output", "--name", "--property", "--binlog", "--continuous-integration"];
    private readonly Dictionary<string, string> _properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Properties => _properties;
    public BuildCommand Command { get; private set; } = BuildCommand.Test;
    public string Configuration { get; private set; } = "Release";
    public string? Output { get; private set; }
    public string Name { get; private set; } = "";
    public string? Group { get; private set; }
    public string ExpectedVersion { get; private set; } = "";
    public bool Coverage { get; private set; }
    public bool Binlog { get; private set; }
    public bool ContinuousIntegration { get; private set; }
    public bool ValidateRelease { get; private set; }
    public CommandMode Mode { get; private set; }

    public static string Help => $"""
                                  Genbox.Sdk.Builder runs the actions that Build.cs configures.

                                    dotnet Build.cs -- <action> [options]
                                    dotnet Build.cs -- list [--group <group>]
                                    dotnet Build.cs -- update [--apply]

                                  Supported options by action:
                                    {string.Join("\n  ", Enum.GetValues<BuildCommand>().Select(DescribeOptions))}

                                  Options:
                                    --name <action>            Select a solution, project, manifest or named benchmark.
                                    --group <group>            Select an opt-in test group for test or list.
                                    --configuration <name>     MSBuild configuration. Default: Release.
                                    --property Name=Value      Set an MSBuild property. Repeat for more.
                                    --output <directory>       Output directory, relative to Build.cs.
                                    --coverage                 Collect and render coverage during test or pack.
                                    --binlog                   Write MSBuild binary logs under logs/ in the output directory.
                                    --continuous-integration   Use locked restores and CI build settings.

                                  Packages (only pack creates packages, using the declared packages for NuGet and writing PowerShell modules into powershell/):
                                    --validate-release         Check release metadata and run the package validation rules.
                                    --expected-version <v>     Require this version of the packages and the PowerShell modules.

                                  Update (previews the changes to global.json and the shared rule and Rider files):
                                    --apply                    Replace those files in full if they have no local edits.

                                  Pass a nonempty value separately or after "=". Flags take no value. Without "--", dotnet reads options such as --help itself.
                                  """;

    public static CommandLine Parse(IReadOnlyList<string> args)
    {
        CommandLine result = new CommandLine();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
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
            string key = separator < 0 ? arg : arg[..separator];
            if (!seen.Add(key) && key != "--property")
                throw new InvalidOperationException($"Duplicate option: {key}");

            string Value()
            {
                string? value = separator >= 0 ? arg[(separator + 1)..] : null;
                if (value == null && i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    value = args[++i];

                return string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException($"{key} needs a nonempty value.") : value;
            }

            void SetMode(CommandMode mode)
            {
                if (result.Mode != CommandMode.Run)
                    throw new InvalidOperationException("Use only one of --help or --apply.");

                result.Mode = mode;
            }

            switch (arg)
            {
                case "--help":
                    SetMode(CommandMode.Help);
                    continue;
                case "--apply":
                    SetMode(CommandMode.Apply);
                    continue;
                case "--coverage":
                    result.Coverage = true;
                    continue;
                case "--binlog":
                    result.Binlog = true;
                    continue;
                case "--continuous-integration":
                    result.ContinuousIntegration = true;
                    continue;
                case "--validate-release":
                    result.ValidateRelease = true;
                    continue;
            }

            switch (key)
            {
                case "--configuration":
                    result.Configuration = Value();
                    break;
                case "--output":
                    result.Output = Value();
                    break;
                case "--name":
                    result.Name = Value();
                    break;
                case "--group":
                    result.Group = Value();
                    break;
                case "--expected-version":
                    result.ExpectedVersion = Value();
                    break;
                case "--property":
                    result.AddProperty(Value());
                    break;
                default:
                    throw new InvalidOperationException($"Unknown option: {arg}. Run with --help to list the options.");
            }
        }

        result.Validate(seen);
        return result;
    }

    private void Validate(HashSet<string> seen)
    {
        string[] supported = SupportedOptions(Command);

        foreach (string option in seen)
        {
            if (!supported.Contains(option, StringComparer.Ordinal))
                throw new InvalidOperationException($"{Command.Name()} does not support {option}. Run with --help to see supported options.");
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

    private static string[] SupportedOptions(BuildCommand command) => command switch
    {
        BuildCommand.Build or BuildCommand.Benchmark => BuildOptions,
        BuildCommand.Test => [.. BuildOptions, "--group", "--coverage"],
        BuildCommand.Pack => [.. BuildOptions, "--validate-release", "--expected-version", "--coverage"],
        BuildCommand.List => ["--help", "--group"],
        BuildCommand.Update => ["--help", "--apply"],
        _ => throw new ArgumentOutOfRangeException(nameof(command))
    };

    private static string DescribeOptions(BuildCommand command) => $"{command.Name(),-10} {string.Join(' ', SupportedOptions(command))}";
}