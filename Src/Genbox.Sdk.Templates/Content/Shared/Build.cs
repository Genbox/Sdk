#!/usr/bin/env dotnet
// The Builder actions of this repository. Run "dotnet Build.cs -- --help" for the actions and options.
// global.json pins Genbox.Sdk.Build, the SDK that references Builder.
#:sdk Genbox.Sdk.Build

return BuilderHost.Run(args,
[
#if (packaged)
#if (libraryRepository)
    new Solution("GenboxRawProjectName.slnx", Package.Library("GenboxPackageId")),
#elif (generatorRepository)
    new Solution("GenboxRawProjectName.slnx", Package.SourceGenerator("GenboxPackageId")),
#else
    new Solution("GenboxRawProjectName.slnx", Package.Tool("GenboxPackageId")),
#endif
#else
    new Solution("GenboxRawProjectName.slnx"),
#endif
#if (tests)
    new Test("GenboxRawProjectName.Tests"),
#endif
#if (benchmarks)
    new Benchmark("GenboxRawProjectName.Benchmarks"),
#endif
]);
