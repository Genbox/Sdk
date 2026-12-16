# GenboxRawProjectName

<!--#if (!web) -->
Run the console app with the .NET SDK.

```powershell
dotnet run --project "Src/GenboxRawProjectName" -- Ada
```

<!--#else -->
Start the web app and open `http://localhost:5000/?name=Ada` to request a greeting.

```powershell
dotnet run --project "Src/GenboxRawProjectName" -- --urls http://localhost:5000
```

<!--#endif -->

<!--#if (examples) -->
Run the example project with `dotnet run --project "Src/GenboxRawProjectName.Examples"`.
<!--#endif -->
<!--#if (tests) -->

Run `dotnet Build.cs -- test --coverage` and open `artifacts/build/release/coverage/index.html`. Failed tests can still produce a report. If generation fails, Builder leaves the report unpublished.
<!--#endif -->
