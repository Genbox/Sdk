namespace GenboxPublicNamespace.Benchmarks;

public class GreetingBenchmarks
{
    [Benchmark]
    public string Create() => Greeting.Create("Ada");
}