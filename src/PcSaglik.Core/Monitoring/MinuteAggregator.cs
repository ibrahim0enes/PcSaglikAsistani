using PcSaglik.Core.Models;

namespace PcSaglik.Core.Monitoring;

/// <summary>Bir dakikalık ölçüm özeti (veritabanına yazılır). Değerler ortalamadır; CpuTempMax tepe değerdir.</summary>
public sealed record MinuteAggregate(
    DateTime MinuteStartUtc,
    double? Cpu, double? Ram, double? Gpu,
    double? CpuTemp, double? CpuTempMax, double? GpuTemp,
    double? DiskBytesPerSec, double? NetBytesPerSec,
    int ActiveSeconds, int Samples);

/// <summary>
/// Ham örnekleri bellekte biriktirip dakika sınırında tek bir özet üretir. Böylece veritabanına dakikada bir yazılır.
/// </summary>
public sealed class MinuteAggregator
{
    private DateTime _minute;
    private readonly Acc _cpu = new(), _ram = new(), _gpu = new(), _cpuTemp = new(), _gpuTemp = new(), _disk = new(), _net = new();
    private double? _cpuTempMax;
    private double _activeSeconds;
    private int _samples;

    /// <summary>Örneği ekler. Dakika değiştiyse önceki dakikanın özetini döndürür.</summary>
    /// <param name="activeSeconds">Bu örnekte etkin (ekran başında) geçen süre.</param>
    public MinuteAggregate? Add(SystemSnapshot s, double activeSeconds)
    {
        var utc = s.Timestamp.ToUniversalTime();
        var minute = new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, utc.Minute, 0, DateTimeKind.Utc);
        MinuteAggregate? flushed = null;
        if (_samples > 0 && minute != _minute) flushed = Flush();
        _minute = minute;

        _cpu.Add(s.Metrics.CpuPercent);
        _ram.Add(s.Metrics.RamPercent);
        _gpu.Add(s.Metrics.GpuPercent);
        _cpuTemp.Add(s.Sensors.CpuTemperatureC);
        _gpuTemp.Add(s.Sensors.GpuTemperatureC);
        _disk.Add(s.Metrics.DiskBytesPerSec);
        _net.Add(s.Metrics.NetReceiveBytesPerSec + s.Metrics.NetSendBytesPerSec);
        if (s.Sensors.CpuTemperatureC is { } t) _cpuTempMax = Math.Max(_cpuTempMax ?? t, t);
        _activeSeconds += activeSeconds;
        _samples++;
        return flushed;
    }

    /// <summary>Bekleyen özeti zorla üretir (kapanışta).</summary>
    public MinuteAggregate? Flush()
    {
        if (_samples == 0) return null;
        var r = new MinuteAggregate(_minute, _cpu.Avg, _ram.Avg, _gpu.Avg, _cpuTemp.Avg, _cpuTempMax, _gpuTemp.Avg,
            _disk.Avg, _net.Avg, (int)Math.Round(Math.Min(_activeSeconds, 60)), _samples);
        foreach (var a in new[] { _cpu, _ram, _gpu, _cpuTemp, _gpuTemp, _disk, _net }) a.Reset();
        _cpuTempMax = null;
        _activeSeconds = 0;
        _samples = 0;
        return r;
    }

    private sealed class Acc
    {
        private double _sum; private int _n;
        public void Add(double? v) { if (v is { } x && !double.IsNaN(x)) { _sum += x; _n++; } }
        public double? Avg => _n == 0 ? null : _sum / _n;
        public void Reset() { _sum = 0; _n = 0; }
    }
}
