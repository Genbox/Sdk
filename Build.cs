#!/usr/bin/env dotnet
// Builds this repository with the Builder in this checkout. Usage: dotnet Build.cs -- test --configuration Debug
// Repositories that use Genbox.Sdk reference the released Builder with "#:sdk Genbox.Sdk.Build" instead.
#:project Src/Genbox.Sdk.Builder/Genbox.Sdk.Builder.csproj
#:property RestoreLockedMode=$(GITHUB_ACTIONS)

using Genbox.Sdk.Builder;

return BuilderHost.Run(args,
[
    new Solution("Genbox.Sdk.slnx"),
    new Test("*.Tests"),
    new Test("Genbox.Sdk.IntegrationTests") { Group = "integration" }
]);
