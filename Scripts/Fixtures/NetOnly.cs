#if NET
namespace Genbox.Multi;

/// <summary>A type that exists only in the .NET build of the package.</summary>
public sealed record NetOnly(Mood Value);
#endif
