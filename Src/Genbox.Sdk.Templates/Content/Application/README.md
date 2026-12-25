# GenboxRawProjectName

<!--#if (packaged) -->
[![NuGet](https://img.shields.io/nuget/v/GenboxPackageId.svg?style=flat-square&label=nuget)](https://www.nuget.org/packages/GenboxPackageId/)
<!--#endif -->
<!--#if (includeLicense) -->
[![License](https://img.shields.io/github/license/Genbox/GenboxRawProjectName?style=flat-square)](https://github.com/Genbox/GenboxRawProjectName/blob/main/LICENSE.txt)

<!--#endif -->
## Description

Describe the problem this application solves and where to use it.

## Features

- Create a greeting for a supplied name.

## Example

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

Run the example with `dotnet run --project "Src/GenboxRawProjectName.Examples"`.
<!--#endif -->
<!--#if (packaged) -->

Run `dotnet Build.cs -- pack` to create the `GenboxPackageId` NuGet package.
<!--#endif -->
<!--#if (tests) -->

Run `dotnet Build.cs -- test --coverage` and open `artifacts/build/release/coverage/index.html`. Failed tests can still produce a report. If generation fails, Builder leaves the report unpublished.
<!--#endif -->
