using System.Globalization;
using System.Text.Json;

namespace Genbox.Sdk.Builder.Reporting;

internal static class BenchmarkReport
{
    public static string Render(string id, string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement benchmarks = document.RootElement.GetProperty("Benchmarks");
        if (benchmarks.GetArrayLength() == 0)
            throw new InvalidOperationException("No benchmarks produced measurements.");

        List<string> rows = [$"## Benchmarks for {Markdown.Cell(id)}", "", "| Benchmark | Mean (ns) | Standard error (ns) | Allocated bytes/op |", "| --- | ---: | ---: | ---: |"];
        using JsonElement.ArrayEnumerator results = benchmarks.EnumerateArray();

        foreach (JsonElement benchmark in results)
        {
            if (!benchmark.TryGetProperty("Statistics", out JsonElement stats) || stats.ValueKind != JsonValueKind.Object)
                throw new InvalidOperationException("Some benchmarks produced no measurements.");

            string name = Markdown.Cell(benchmark.GetProperty("FullName").GetString()!);
            double mean = stats.GetProperty("Mean").GetDouble();
            double error = stats.GetProperty("StandardError").GetDouble();
            long allocated = benchmark.GetProperty("Memory").GetProperty("BytesAllocatedPerOperation").GetInt64();
            rows.Add(string.Create(CultureInfo.InvariantCulture, $"| {name} | {mean:N2} | {error:N2} | {allocated} |"));
        }

        return string.Join('\n', rows);
    }
}