using System.Globalization;
using System.Text;

namespace Genbox.Greeter.Benchmarks;

public class ComparisonBenchmarks
{
    private readonly Dictionary<int, int> _items = new() { [1] = 2 };
    private readonly List<int> _values = [1, 2, 3];
    [Params(1, 2)] public int Key { get; set; }
    [Params("abc123", "abc456")] public string Text { get; set; } = null!;

    [Benchmark] public List<int> Copy() => _values.ToList();
    [Benchmark] public int Lookup() => _items.ContainsKey(Key) ? _items[Key] : -1;
    [Benchmark] public bool Keys() => _items.Keys.Contains(Key);
    [Benchmark] public bool Search() => _values.Any(n => n == Key);
    [Benchmark] public int Sum() => new[] { 1, 2, 3 }.Sum();
    [Benchmark] public int Parse() => int.Parse(Text.Substring(3), CultureInfo.InvariantCulture);
    [Benchmark] public bool Prefix() => Text.StartsWith("a", StringComparison.Ordinal);
    [Benchmark] public string Append() => new StringBuilder().Append("x").Append(Text[0].ToString()).ToString();

    [Benchmark]
    public Dictionary<int, int> Add()
    {
        var items = new Dictionary<int, int>(_items);
        if (!items.ContainsKey(Key))
            items.Add(Key, 2);
        return items;
    }
}