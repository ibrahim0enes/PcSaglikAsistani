using System.Globalization;

namespace PcSaglik.Core.Layout;

/// <summary>Kapanırken saklanan pencere konumu (fiziksel piksel) ve ekranı kaplama durumu.</summary>
public sealed record SavedPlacement(int Left, int Top, int Width, int Height, bool Maximized)
{
    private const int MinSize = 200, MaxCoordinate = 100_000;

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Left};{Top};{Width};{Height};{(Maximized ? 1 : 0)}");

    /// <summary>Bozuk veya anlamsız kayıt null döner; pencere o zaman varsayılan yerinde açılır.</summary>
    public static SavedPlacement? Parse(string? text)
    {
        var p = (text ?? "").Split(';');
        if (p.Length != 5) return null;
        var v = new int[5];
        for (var i = 0; i < 5; i++)
            if (!int.TryParse(p[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v[i]) || Math.Abs((long)v[i]) > MaxCoordinate) return null;
        return v[2] < MinSize || v[3] < MinSize ? null : new(v[0], v[1], v[2], v[3], v[4] == 1);
    }

    /// <summary>
    /// Ekran çözünürlüğü değişmiş veya ikinci ekran çıkarılmış olabilir: pencereyi verilen çalışma alanına sığdırır ve içine alır.
    /// </summary>
    public SavedPlacement FitInto(int areaLeft, int areaTop, int areaRight, int areaBottom)
    {
        var w = (int)WindowBounds.Fit(Width, areaRight - areaLeft);
        var h = (int)WindowBounds.Fit(Height, areaBottom - areaTop);
        return this with
        {
            Left = (int)WindowBounds.KeepInside(Left, w, areaLeft, areaRight),
            Top = (int)WindowBounds.KeepInside(Top, h, areaTop, areaBottom),
            Width = w,
            Height = h,
        };
    }
}
