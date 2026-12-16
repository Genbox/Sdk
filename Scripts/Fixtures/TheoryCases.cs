namespace Genbox.Greeter.Tests;

public sealed class GreetingCase
{
    public string Name { get; set; } = "";
    public override string ToString() => Name;
}

public sealed class TheoryCaseTests
{
    public static TheoryData<GreetingCase> Cases => [new GreetingCase { Name = "Ada" }];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Create_WithCase_IncludesName(GreetingCase greetingCase)
    {
        Assert.Contains(greetingCase.Name, Greeting.Create(greetingCase.Name), StringComparison.Ordinal);
    }

    // xUnit1016 is off, so a theory over internal types uses an internal test method and an internal MemberData method.
    internal static TheoryData<InternalCase> GetInternalCases() => [new InternalCase("Grace")];

    [Theory]
    [MemberData(nameof(GetInternalCases))]
    internal void Create_WithInternalCase_IncludesName(InternalCase internalCase)
    {
        Assert.Contains(internalCase.Name, Greeting.Create(internalCase.Name), StringComparison.Ordinal);
    }
}

internal sealed record InternalCase(string Name);
