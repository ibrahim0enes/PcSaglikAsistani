namespace PcSaglik.Core.Monitoring;

/// <summary>Bir zaman dilimindeki ortalama ölçümler (grafik noktası). Bilgisayar kapalıysa tüm değerler null.</summary>
public sealed record TrendPoint(DateTime Start, double? Cpu, double? Ram, double? Gpu, double? CpuTemp, double? CpuTempMax, double? GpuTemp)
{
    public static TrendPoint Empty(DateTime start) => new(start, null, null, null, null, null, null);
    public bool HasData => Cpu is not null || Ram is not null || CpuTemp is not null || GpuTemp is not null;
}

public static class TrendBuilder
{
    /// <summary>
    /// Dilimlere ayrılmış ham noktaları <paramref name="from"/>'dan başlayan <paramref name="count"/> dilimlik
    /// tam bir diziye yerleştirir; verisi olmayan dilimler boş kalır (grafikte boşluk olarak çizilir).
    /// </summary>
    public static IReadOnlyList<TrendPoint> Fill(IEnumerable<TrendPoint> raw, DateTime from, TimeSpan bucket, int count)
    {
        var result = new TrendPoint[count];
        for (var i = 0; i < count; i++) result[i] = TrendPoint.Empty(from + bucket * i);
        foreach (var p in raw)
        {
            var idx = (int)Math.Floor((p.Start - from) / bucket);
            if (idx >= 0 && idx < count) result[idx] = p with { Start = result[idx].Start };
        }
        return result;
    }
}
