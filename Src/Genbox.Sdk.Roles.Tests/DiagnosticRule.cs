using Microsoft.CodeAnalysis;

namespace Genbox.Sdk.Roles.Tests;

internal sealed record DiagnosticRule(DiagnosticDescriptor Descriptor, string? RequiredRole, bool EnabledByDefault)
{
    public bool AppliesTo(string role)
    {
        if (RequiredRole != null && RequiredRole != role)
            return false;

        // Sonar scopes some analyzers to production sources even when their severity is explicitly enabled.
        return role != "Genbox.Sdk.Test" || !Descriptor.CustomTags.Contains("MainSourceScope", StringComparer.Ordinal) ||
               Descriptor.CustomTags.Contains("TestSourceScope", StringComparer.Ordinal);
    }
}