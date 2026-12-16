# GenboxRawProjectName

This C# incremental source generator adds a `Greeting` class to each project that references it. The compiler runs `GreetingGenerator` and compiles `Greeting.g.cs` alongside the project's own code.

```csharp
using GenboxPublicNamespace;

Console.WriteLine(Greeting.Create("Ada")); // Hello, Ada!
```

<!--#if (examples) -->
Run the example with `dotnet run --project "Src/GenboxRawProjectName.Examples"`.

<!--#endif -->
<!--#if (packaged) -->
Run `dotnet Build.cs -- pack` to create the `GenboxPackageId` NuGet package.
<!--#endif -->
<!--#if (tests) -->

Run `dotnet Build.cs -- test --coverage` and open `artifacts/build/release/coverage/index.html`. Failed tests can still produce a report. If generation fails, Builder leaves the report unpublished.
<!--#endif -->
