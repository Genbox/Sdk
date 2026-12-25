namespace Genbox.Multi;

/// <summary>Indexes from the end, which .NET Standard 2.0 supports only with a polyfill.</summary>
public static class LastItem
{
    /// <summary>Gets the last character.</summary>
    /// <param name="text">The text.</param>
    public static char Get(string text)
    {
        Index last = ^1;
        return text is { Length: > 0 } ? text[last.GetOffset(text.Length)] : '\0';
    }

    /// <summary>Gets the last value.</summary>
    /// <param name="values">The values.</param>
    public static int Get(params int[] values) => values is { Length: > 0 } ? values[^1] : 0;
}
