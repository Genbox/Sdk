namespace Genbox.Greeter.Extras;

/// <summary>Creates loud greetings.</summary>
public static class Shout
{
    /// <summary>Creates an upper case greeting addressed to the specified person.</summary>
    /// <param name="name">The name to use in the greeting.</param>
    /// <returns>The greeting text.</returns>
    public static string Create(string name) => Greeting.Create(name).ToUpperInvariant();

#if EXTRA_API
    /// <summary>Creates a greeting using both names.</summary>
    /// <param name="firstName">The first name.</param>
    /// <param name="lastName">The last name.</param>
    /// <returns>The greeting text.</returns>
    public static string Create(string firstName, string lastName) => Create(firstName + " " + lastName);
#endif
}