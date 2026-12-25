using System.Text;
using Genbox.Sdk.Builder.Configuration;
using Genbox.Sdk.Builder.Execution;
using Genbox.Sdk.Builder.Infrastructure;
using Genbox.Sdk.Builder.Reporting;
using Genbox.Sdk.Builder.Updates;

namespace Genbox.Sdk.Builder;

/// <summary>The entry point of a repository's Build.cs.</summary>
public static class BuilderHost
{
    /// <summary>Runs the action that <paramref name="args" /> selects. Returns the process exit code.</summary>
    /// <param name="args">The arguments after "--" on the dotnet command line. Pass "--help" for the actions and options.</param>
    /// <param name="actions">The actions and package policy of the repository.</param>
    public static int Run(IReadOnlyList<string> args, IReadOnlyList<BuildStep> actions)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(actions);

        // A file-based app knows the directory of its Build.cs, so the build runs the same from any working directory.
        string directory = AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Environment.CurrentDirectory;
        Console.OutputEncoding = new UTF8Encoding(false);
        return Run(args, actions, directory);
    }

    internal static int Run(IReadOnlyList<string> args, IReadOnlyList<BuildStep> actions, string directory)
    {
        CommandLine options;

        try
        {
            options = CommandLine.Parse(args);
        }
        catch (Exception exception)
        {
            return Failure(exception, new BuildSummary(), "builder", []);
        }

        if (options.Help)
        {
            Console.WriteLine(CommandLine.HelpText);
            return 0;
        }

        return options.Command switch
        {
            BuildCommand.List => Print(() => List(directory, actions, options.Group)),
            BuildCommand.Update => Print(() => new RepositoryUpdater(directory).Run(options.Apply)),
            _ => Execute(directory, actions, options)
        };
    }

    // Builder reports its own failures as InvalidOperationException. Anything else is a defect, so the log keeps its type and stack.
    internal static string Describe(Exception exception, bool log)
    {
        if (exception is InvalidOperationException)
            return exception.Message;

        return log ? exception.ToString() : $"{exception.GetType().Name}: {exception.Message}";
    }

    private static void List(string directory, IReadOnlyList<BuildStep> actions, string? group)
    {
        foreach (string line in ActionReport.Describe(BuildConfiguration.List(directory, actions, group)))
            Console.WriteLine(line);
    }

    // These commands have no stages, so a failure prints only the error.
    private static int Print(Action command)
    {
        try
        {
            command();
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(Describe(exception, true));
            return 1;
        }
    }

    private static int Execute(string directory, IReadOnlyList<BuildStep> actions, CommandLine options)
    {
        BuildSummary summary = new BuildSummary();
        IReadOnlyList<BuildStage> stages = [];

        try
        {
            using BuildSession session = new BuildSession(directory, actions, options, CiEnvironment.IsCi(options.ContinuousIntegration), summary);
            stages = session.Plan.Stages;
            TaskValidation.ValidateAll(session);
            BuildTasks.Execute(session);
        }
        catch (Exception exception)
        {
            return Failure(exception, summary, options.Command.Name(), stages);
        }

        Console.WriteLine(summary.Render(options.Command.Name(), stages, 0));
        Console.WriteLine();
        return 0;
    }

    private static int Failure(Exception exception, BuildSummary summary, string action, IReadOnlyList<BuildStage> stages)
    {
        Console.Error.WriteLine(Describe(exception, true));
        Console.WriteLine(summary.Render(action, stages, 1, Describe(exception, false)));
        Console.WriteLine();
        return 1;
    }
}