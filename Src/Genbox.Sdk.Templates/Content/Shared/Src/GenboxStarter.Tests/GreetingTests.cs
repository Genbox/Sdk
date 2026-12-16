namespace GenboxPublicNamespace.Tests;

public sealed class GreetingTests
{
    [Fact]
    public void Create_WithName_IncludesNameInGreeting()
    {
        Assert.Equal("Hello, Ada!", Greeting.Create("Ada"));
    }
}