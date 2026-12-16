namespace GenboxPublicNamespace;

/// <summary>Creates greetings.</summary>
public static class Greeting
{
    /// <summary>Creates a greeting addressed to the specified person.</summary>
    /// <param name="name">The name to use in the greeting.</param>
    /// <returns>The greeting text.</returns>
    public static string Create(string name) => $"Hello, {name}!";
}