using System.Globalization;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;
using GenboxPublicNamespace.Benchmarks;

// A local run preserves its reports. Builder supplies its own --artifacts directory.
string timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture);
ManualConfig config = ManualConfig.Create(DefaultConfig.Instance)
                                  .WithArtifactsPath(Path.Combine("BenchmarkDotNet.Artifacts", timestamp));

BenchmarkSwitcher.FromAssembly(typeof(GreetingBenchmarks).Assembly).Run(args.Length == 0 ? ["--launchCount", "3"] : args, config);