# Genbox.Sdk.Build

The MSBuild SDK of a repository's `Build.cs`. It references the `Genbox.Sdk.Builder` package of the same version and builds `Build.cs` apart from the repository's `Directory.Build.props`, `Directory.Build.targets`, `Directory.Packages.props`, and `.editorconfig`.

The managed `global.json` pins the Build SDK and all seven roles. Reference the Build SDK without a version in `Build.cs`.

```csharp
#!/usr/bin/env dotnet
#:sdk Genbox.Sdk.Build

return BuilderHost.Run(args,
[
    new Solution("MyLibrary.slnx", Package.Library("Genbox.MyLibrary")),
    new Test("MyLibrary.Tests")
]);
```

`MyLibrary.Tests` resolves to `Src/MyLibrary.Tests/MyLibrary.Tests.csproj`. Use `new Test("*.Tests")` to select all matching projects under `Src` that follow this convention. For other layouts, pass an explicit project path. Run `dotnet Build.cs` for a local build and test. Use `dotnet Build.cs -- test --binlog` to collect MSBuild logs. Only `dotnet Build.cs -- pack` also creates packages. Run `dotnet Build.cs -- --help` to list the actions and options.
