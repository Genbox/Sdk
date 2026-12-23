namespace Genbox.Sdk.Roles.Tests;

public sealed class GlobalConfigTests
{
    private const string Library = "Genbox.Sdk.Library";
    private static readonly Lazy<DiagnosticCatalog> Catalog = new Lazy<DiagnosticCatalog>();

    [Fact]
    public void Validate_ShippedGlobalConfigs_AreConsistent()
    {
        string src = Path.Combine(SdkRepository.Checkout, "Src");
        IEnumerable<string> directories = Directory.EnumerateDirectories(src, "Genbox.Sdk.*").Select(path => Path.Combine(path, "Sdk")).Where(Directory.Exists);
        GlobalConfig[] files = directories.Prepend(Path.Combine(src, "Core"))
                                          .SelectMany(directory => Directory.EnumerateFiles(directory, "*.globalconfig"))
                                          .Order(StringComparer.Ordinal)
                                          .Select(path => GlobalConfig.Parse(Path.GetRelativePath(src, path), Path.GetFileNameWithoutExtension(path), File.ReadAllLines(path)))
                                          .ToArray();

        GlobalConfig shared = Assert.Single(files, f => f.Name == Path.Combine("Core", "Genbox.Sdk.globalconfig"));
        foreach (string role in (string[])["Genbox.Sdk.Test", "Genbox.Sdk.Benchmark", Library])
            Assert.Contains(files, f => f.Name == Path.Combine(role, "Sdk", role + ".globalconfig"));

        Validate(shared, null);
        foreach (GlobalConfig role in files.Where(f => f != shared))
            Validate(role, shared);

        string[] errors = files.SelectMany(f => f.Errors).ToArray();
        Assert.True(errors.Length == 0, string.Join(Environment.NewLine, errors));
    }

    private static void Validate(GlobalConfig config, GlobalConfig? shared)
    {
        ValidateSettings(config, shared);
        DiagnosticCoverage.Validate(config, shared ?? config, Catalog.Value.EnabledDiagnostics(config, shared));
    }

    private static void ValidateSettings(GlobalConfig config, GlobalConfig? shared)
    {
        Require("is_global", "true");
        Require("global_level", shared == null ? "50" : "60");

        foreach ((string key, GlobalConfig.Setting setting) in config.Settings)
        {
            if (key is "is_global" or "global_level")
                continue;

            if (key == "dotnet_public_api_analyzer.require_api_files" && config.Role == Library)
            {
                if (setting.Value is not ("true" or "false"))
                    config.Report(setting.Line, $"{key} requires true or false.");

                continue;
            }

            if (GlobalConfig.GetDiagnosticId(key) is not {} id)
            {
                config.Report(setting.Line, $"Unknown setting '{key}' for {config.Role}.");
                continue;
            }

            DiagnosticRule? rule = Catalog.Value.Find(id);
            if (rule == null)
                config.Report(setting.Line, $"Unknown diagnostic {id}.");
            else if (!rule.AppliesTo(config.Role))
                config.Report(setting.Line, $"{id} is unavailable in {config.Role}.");

            if (setting.Value is not ("default" or "error" or "warning" or "suggestion" or "silent" or "none"))
                config.Report(setting.Line, $"Invalid severity '{setting.Value}' for {id}.");

            if (shared?.Find(id)?.Value == setting.Value)
                config.Report(setting.Line, $"{id} repeats the shared severity.");
        }

        void Require(string key, string expected)
        {
            GlobalConfig.Setting? setting = config.Settings.GetValueOrDefault(key);
            if (setting?.Value != expected)
                config.Report(setting?.Line ?? 1, $"Expected {key} = {expected}.");
        }
    }
}