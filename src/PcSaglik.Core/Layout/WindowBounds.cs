namespace PcSaglik.Core.Layout;

/// <summary>Pencereleri görev çubuğu dışındaki çalışma alanında tutan hesaplar (tek eksen; birimler çağırana ait).</summary>
public static class WindowBounds
{
    /// <summary>İstenen boyut, ayrılan alanı aşmaz.</summary>
    public static double Fit(double desired, double available) => Math.Min(desired, Math.Max(0, available));

    /// <summary>
    /// Pencerenin başlangıç kenarını, tamamı alanın içinde kalacak şekilde düzeltir. Sığmıyorsa alanın başına hizalar:
    /// başlık ve kapatma düğmesi görünür kalır.
    /// </summary>
    public static double KeepInside(double start, double size, double areaStart, double areaEnd) =>
        Math.Max(areaStart, Math.Min(start, areaEnd - size));

    /// <summary>Alanın ortasına yerleştirir; sığmıyorsa alanın başına hizalar.</summary>
    public static double Center(double size, double areaStart, double areaEnd) =>
        KeepInside(areaStart + (areaEnd - areaStart - size) / 2, size, areaStart, areaEnd);
}
