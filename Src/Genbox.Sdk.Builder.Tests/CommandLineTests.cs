using Genbox.Sdk.Builder.Configuration;

namespace Genbox.Sdk.Builder.Tests;

public sealed class CommandLineTests
{
    [Fact]
    public void Parse_ActionWithOptionsAndFlags_SetsEachOption()
    {
        CommandLine options = CommandLine.Parse(["--validate-release", "pack", "--configuration", "Debug", "--expected-version=1.2.3"]);

        Assert.Equal(BuildCommand.Pack, options.Command);
        Assert.Equal("Debug", options.Configuration);
        Assert.Equal("1.2.3", options.ExpectedVersion);
        Assert.True(options.ValidateRelease);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../out")]
    [InlineData(@"..\out")]
    public void Parse_ConfigurationWithPath_Throws(string configuration) => Assert.Throws<InvalidOperationException>(() => CommandLine.Parse(["test", "--configuration", configuration]));

    [Fact]
    public void Parse_FlagWithValue_SaysThatItTakesNone()
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => CommandLine.Parse(["test", "--binlog=false"]));
        Assert.Equal("--binlog takes no value.", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("--unknown")]
    [InlineData("pack", "test")]
    [InlineData("--binlog", "--binlog")]
    [InlineData("--configuration=C:")]
    [InlineData("--property", "novalue")]
    [InlineData("--property=configuration=Release")]
    [InlineData("--property", "Version\n=1.2.3")]
    [InlineData("--property", "A=1", "--property", "a=2")]
    [InlineData("coverage")]
    [InlineData("build", "--coverage")]
    [InlineData("list", "--output", "out")]
    [InlineData("update", "--apply", "--property", "Version=2")]
    [InlineData("pack", "--apply")]
    [InlineData("test", "--validate-release")]
    [InlineData("build", "--expected-version", "1.0")]
    [InlineData("pack", "--group", "live")]
    public void Parse_InvalidArguments_Throws(params string[] args) => Assert.Throws<InvalidOperationException>(() => CommandLine.Parse(args));

    [Theory]
    [InlineData("--output")]
    [InlineData("--output", "--binlog")]
    [InlineData("--output", "")]
    [InlineData("--output=  ")]
    public void Parse_MissingOrBlankOptionValue_ThrowsWithOptionName(params string[] args)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => CommandLine.Parse(args));
        Assert.Contains("--output needs a nonempty value", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RepeatedPropertyOptions_KeepsEveryProperty()
    {
        CommandLine options = CommandLine.Parse(["--property", "A=1", "--property", "B=x=y", "--property=C="]);

        Assert.Equal("1", options.Properties["a"]);
        Assert.Equal("x=y", options.Properties["B"]);
        Assert.Equal("", options.Properties["C"]);
    }

    [Fact]
    public void Parse_UpdateWithoutApply_DefaultsToPreview()
    {
        Assert.False(CommandLine.Parse(["update"]).Apply);
        Assert.True(CommandLine.Parse(["UPDATE", "--apply"]).Apply);
        Assert.Throws<InvalidOperationException>(() => CommandLine.Parse(["update", "--apply", "--help"]));
    }
}