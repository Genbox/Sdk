namespace Genbox.Multi;

/// <summary>Has a name.</summary>
public interface INamed
{
    /// <summary>Gets the name.</summary>
    string Name { get; }
}

/// <summary>Implements <see cref="INamed" /> only on .NET Standard, so .NET consumers lose the interface.</summary>
public sealed class LostInterface
#if !NET
    : INamed
#endif
{
    private readonly string _name = nameof(LostInterface);

    /// <summary>Gets the name.</summary>
    public string Name => _name;
}
