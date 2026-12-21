namespace PcSaglik.App.Services;

/// <summary>Mini grafikler için son N örneğin bellekte tutulduğu halka tampon. Eksik değerler NaN olarak saklanır.</summary>
public sealed class MetricHistory(int capacity = 90)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Queue<double>> _series = new();

    public void Add(string key, double? value)
    {
        lock (_gate)
        {
            if (!_series.TryGetValue(key, out var q)) _series[key] = q = new Queue<double>(capacity);
            if (q.Count == capacity) q.Dequeue();
            q.Enqueue(value ?? double.NaN);
        }
    }

    public double[] Get(string key)
    {
        lock (_gate) return _series.TryGetValue(key, out var q) ? q.ToArray() : [];
    }
}
