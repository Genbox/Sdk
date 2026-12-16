namespace Genbox.Sdk.Builder.Reporting;

internal sealed record TestFailure(string Name, string Message)
{
    private const int MaxMessageLength = 1000;

    public string Message { get; } = Message.Length > MaxMessageLength ? Message[..Cut(Message)] + "…" : Message;

    // Do not split a surrogate pair at the cut.
    private static int Cut(string message) => char.IsHighSurrogate(message[MaxMessageLength - 1]) ? MaxMessageLength - 1 : MaxMessageLength;

    // GitHub workflow commands must stay on one line even for multiline test names and assertions.
    public string Annotation()
    {
        string text = $"{Name} — {Message}";
        return "::error title=Failed test::" + text.Replace("%", "%25", StringComparison.Ordinal)
                                                   .Replace("\r", "%0D", StringComparison.Ordinal)
                                                   .Replace("\n", "%0A", StringComparison.Ordinal);
    }
}