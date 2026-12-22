using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Controls;

/// <summary>Pasta/halka grafik dilimi.</summary>
public sealed record ChartSlice(string Label, double Value, Color Color, string Detail);

/// <summary>Yığılmış çubuk: her değer bir seriye (kategoriye) aittir.</summary>
public sealed record ChartBar(string Label, IReadOnlyList<double> Values, string Tooltip);

/// <summary>Çizgi grafik serisi. NaN değerler boşluk olarak çizilir (ör. bilgisayar kapalıyken).</summary>
public sealed record ChartSeries(string Name, Color Color, IReadOnlyList<double> Values, string Unit);

/// <summary>Yatay eşik çizgisi (ör. "Dikkat 80 °C").</summary>
public sealed record ChartThreshold(double Value, Color Color, string Label);

/// <summary>
/// Grafiklerin ortak tabanı: tema fırçaları, yazı, giriş animasyonu ve imleç altında kendi çizdiği ipucu kutusu.
/// Grafik kütüphanesi yüklenmez (bellek); her şey OnRender ile çizilir.
/// </summary>
public abstract class ChartBase : FrameworkElement
{
    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(nameof(Foreground), typeof(Brush), typeof(ChartBase),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(nameof(GridBrush), typeof(Brush), typeof(ChartBase),
        new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TooltipBackgroundProperty = DependencyProperty.Register(nameof(TooltipBackground), typeof(Brush), typeof(ChartBase),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TooltipForegroundProperty = DependencyProperty.Register(nameof(TooltipForeground), typeof(Brush), typeof(ChartBase),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Değiştiğinde giriş animasyonu yeniden oynatılır (ör. rapor dönemi değişince). Her veri yenilemesinde oynatılmaz.</summary>
    public static readonly DependencyProperty AnimationKeyProperty = DependencyProperty.Register(nameof(AnimationKey), typeof(object), typeof(ChartBase),
        new PropertyMetadata(null, (d, _) => ((ChartBase)d).Animate()));
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(nameof(Progress), typeof(double), typeof(ChartBase),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public Brush TooltipBackground { get => (Brush)GetValue(TooltipBackgroundProperty); set => SetValue(TooltipBackgroundProperty, value); }
    public Brush TooltipForeground { get => (Brush)GetValue(TooltipForegroundProperty); set => SetValue(TooltipForegroundProperty, value); }
    public object? AnimationKey { get => GetValue(AnimationKeyProperty); set => SetValue(AnimationKeyProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }

    protected static CultureInfo Tr => L.Culture;
    protected Point? Mouse;

    protected ChartBase()
    {
        FlowDirection = FlowDirection.LeftToRight; // sağdan sola dillerde çizim ve yazı aynalanmasın
        Loaded += (_, _) => Animate();
        MouseMove += (_, e) => { Mouse = e.GetPosition(this); InvalidateVisual(); };
        MouseLeave += (_, _) => { Mouse = null; InvalidateVisual(); };
        // Saydam arka plan çizilmezse fare olayları yalnızca çizgilerin üstünde gelir.
        Cursor = Cursors.Arrow;
    }

    private void Animate()
    {
        if (!IsLoaded) return;
        BeginAnimation(ProgressProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    protected FormattedText Text(string s, double size, Brush brush, FontWeight? weight = null) =>
        new(s, L.TextCulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal),
            size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected static Brush Solid(Color c, double opacity = 1)
    {
        var b = new SolidColorBrush(c) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Fare olaylarını tüm alanda almak için görünmez arka plan.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
    }

    /// <summary>İmlecin yanında, sınırlar içinde kalan ipucu kutusu.</summary>
    protected void DrawTooltip(DrawingContext dc, Point at, IReadOnlyList<(string Text, Color? Dot)> lines)
    {
        if (lines.Count == 0) return;
        var texts = lines.Select((l, i) => Text(l.Text, 12, TooltipForeground, i == 0 ? FontWeights.SemiBold : null)).ToList();
        const double pad = 8, dot = 10;
        var w = texts.Select((t, i) => t.Width + (lines[i].Dot is null ? 0 : dot + 4)).Max() + pad * 2;
        var h = texts.Sum(t => t.Height + 2) + pad * 2 - 2;
        var x = at.X + 14;
        var y = at.Y + 14;
        if (x + w > ActualWidth) x = Math.Max(0, at.X - w - 10);
        if (y + h > ActualHeight) y = Math.Max(0, ActualHeight - h);
        var shadow = Solid(Colors.Black, 0.18);
        dc.DrawRoundedRectangle(shadow, null, new Rect(x + 1, y + 2, w, h), 6, 6);
        dc.DrawRoundedRectangle(TooltipBackground, new Pen(GridBrush, 1), new Rect(x, y, w, h), 6, 6);
        var cy = y + pad;
        for (var i = 0; i < texts.Count; i++)
        {
            var tx = x + pad;
            if (lines[i].Dot is { } c)
            {
                dc.DrawEllipse(Solid(c), null, new Point(tx + dot / 2, cy + texts[i].Height / 2), dot / 2 - 1, dot / 2 - 1);
                tx += dot + 4;
            }
            dc.DrawText(texts[i], new Point(tx, cy));
            cy += texts[i].Height + 2;
        }
    }
}

/// <summary>Halka (pasta) grafik. Ortada toplam, üzerine gelince dilim ayrıntısı.</summary>
public sealed class DonutChart : ChartBase
{
    public static readonly DependencyProperty SlicesProperty = DependencyProperty.Register(nameof(Slices), typeof(IReadOnlyList<ChartSlice>), typeof(DonutChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CenterTextProperty = DependencyProperty.Register(nameof(CenterText), typeof(string), typeof(DonutChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CenterSubTextProperty = DependencyProperty.Register(nameof(CenterSubText), typeof(string), typeof(DonutChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty CenterBrushProperty = DependencyProperty.Register(nameof(CenterBrush), typeof(Brush), typeof(DonutChart),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartSlice>? Slices { get => (IReadOnlyList<ChartSlice>?)GetValue(SlicesProperty); set => SetValue(SlicesProperty, value); }
    public string CenterText { get => (string)GetValue(CenterTextProperty); set => SetValue(CenterTextProperty, value); }
    public string CenterSubText { get => (string)GetValue(CenterSubTextProperty); set => SetValue(CenterSubTextProperty, value); }
    public Brush CenterBrush { get => (Brush)GetValue(CenterBrushProperty); set => SetValue(CenterBrushProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 10) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = size / 2 - 6;
        var thick = Math.Max(14, r * 0.28);
        var slices = (Slices ?? []).Where(s => s.Value > 0).ToList();
        var total = slices.Sum(s => s.Value);

        dc.DrawEllipse(null, new Pen(GridBrush, thick), c, r - thick / 2, r - thick / 2);

        int? hover = null;
        if (Mouse is { } m && total > 0)
        {
            var dx = m.X - c.X; var dy = m.Y - c.Y;
            var dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist >= r - thick - 4 && dist <= r + 4)
            {
                var ang = (Math.Atan2(dy, dx) * 180 / Math.PI + 90 + 360) % 360;
                double acc = 0;
                for (var i = 0; i < slices.Count; i++)
                {
                    var sw = slices[i].Value / total * 360;
                    if (ang >= acc && ang < acc + sw) { hover = i; break; }
                    acc += sw;
                }
            }
        }

        if (total > 0)
        {
            var sweepTotal = 360 * Progress;
            double start = 0;
            for (var i = 0; i < slices.Count; i++)
            {
                var sweep = slices[i].Value / total * 360;
                var visible = Math.Min(sweep, Math.Max(0, sweepTotal - start));
                if (visible <= 0.05) break;
                var gap = slices.Count > 1 ? Math.Min(1.2, visible / 3) : 0;
                var rr = hover == i ? r + 3 : r;
                DrawArc(dc, c, rr - thick / 2, start + gap / 2, visible - gap, new Pen(Solid(slices[i].Color), hover == i ? thick + 4 : thick));
                start += sweep;
            }
        }

        var big = Text(CenterText ?? "", Math.Max(14, r * 0.22), CenterBrush, FontWeights.SemiBold);
        var small = Text(CenterSubText ?? "", 12, Foreground);
        dc.DrawText(big, new Point(c.X - big.Width / 2, c.Y - big.Height / 2 - (small.Width > 0 ? 8 : 0)));
        if (small.Width > 0) dc.DrawText(small, new Point(c.X - small.Width / 2, c.Y + big.Height / 2 - 6));

        if (hover is { } h && Mouse is { } mp)
            DrawTooltip(dc, mp, [(slices[h].Label, slices[h].Color), (slices[h].Detail, null)]);
    }

    private static void DrawArc(DrawingContext dc, Point c, double r, double startDeg, double sweepDeg, Pen pen)
    {
        if (sweepDeg <= 0) return;
        pen.StartLineCap = pen.EndLineCap = PenLineCap.Flat;
        if (sweepDeg >= 359.9)
        {
            dc.DrawEllipse(null, pen, c, r, r);
            return;
        }
        Point P(double deg)
        {
            var rad = (deg - 90) * Math.PI / 180;
            return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
        }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(startDeg), false, false);
            ctx.ArcTo(P(startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }
}

/// <summary>Yığılmış çubuk grafik (zaman çizelgesi). Değerler saniyedir; eksen dakika veya saat olarak yazılır.</summary>
public sealed class StackedBarChart : ChartBase
{
    public static readonly DependencyProperty BarsProperty = DependencyProperty.Register(nameof(Bars), typeof(IReadOnlyList<ChartBar>), typeof(StackedBarChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SeriesColorsProperty = DependencyProperty.Register(nameof(SeriesColors), typeof(IReadOnlyList<Color>), typeof(StackedBarChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Eksenin üst sınırı (sn). 0 ise veriye göre.</summary>
    public static readonly DependencyProperty MaxValueProperty = DependencyProperty.Register(nameof(MaxValue), typeof(double), typeof(StackedBarChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Vurgulanan çubuk (ör. şu anki saat / bugün). -1 = yok.</summary>
    public static readonly DependencyProperty HighlightIndexProperty = DependencyProperty.Register(nameof(HighlightIndex), typeof(int), typeof(StackedBarChart),
        new FrameworkPropertyMetadata(-1, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Kaç çubukta bir etiket yazılacağı.</summary>
    public static readonly DependencyProperty LabelEveryProperty = DependencyProperty.Register(nameof(LabelEvery), typeof(int), typeof(StackedBarChart),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(StackedBarChart),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartBar>? Bars { get => (IReadOnlyList<ChartBar>?)GetValue(BarsProperty); set => SetValue(BarsProperty, value); }
    public IReadOnlyList<Color>? SeriesColors { get => (IReadOnlyList<Color>?)GetValue(SeriesColorsProperty); set => SetValue(SeriesColorsProperty, value); }
    public double MaxValue { get => (double)GetValue(MaxValueProperty); set => SetValue(MaxValueProperty, value); }
    public int HighlightIndex { get => (int)GetValue(HighlightIndexProperty); set => SetValue(HighlightIndexProperty, value); }
    public int LabelEvery { get => (int)GetValue(LabelEveryProperty); set => SetValue(LabelEveryProperty, value); }
    public Brush AccentBrush { get => (Brush)GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }

    private static string AxisLabel(double seconds, double max) =>
        max >= 2 * 3600 ? L.F($"{seconds / 3600:0.#} sa") : L.F($"{seconds / 60:0} dk");

    /// <summary>Okunur eksen adımı (sn).</summary>
    private static double NiceStep(double max)
    {
        double[] steps = [5 * 60, 10 * 60, 15 * 60, 30 * 60, 3600, 2 * 3600, 3 * 3600, 4 * 3600, 6 * 3600];
        foreach (var s in steps) if (max / s <= 4) return s;
        return 6 * 3600;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var bars = Bars;
        if (bars is null || bars.Count == 0 || ActualWidth < 40 || ActualHeight < 40) return;
        var colors = SeriesColors ?? [];
        var dataMax = bars.Max(b => b.Values.Sum());
        var max = MaxValue > 0 ? Math.Max(MaxValue, dataMax) : Math.Max(dataMax * 1.1, 15 * 60);
        var step = NiceStep(max);
        max = Math.Ceiling(max / step) * step;

        const double left = 44, bottom = 22, top = 6;
        var plotW = ActualWidth - left - 4;
        var plotH = ActualHeight - bottom - top;
        var gridPen = new Pen(GridBrush, 1);

        for (var v = 0.0; v <= max + 1; v += step)
        {
            var y = top + plotH - v / max * plotH;
            dc.DrawLine(gridPen, new Point(left, y), new Point(left + plotW, y));
            var t = Text(AxisLabel(v, max), 11, Foreground);
            dc.DrawText(t, new Point(left - t.Width - 6, y - t.Height / 2));
        }

        var slot = plotW / bars.Count;
        var barW = Math.Max(2, Math.Min(slot * 0.68, 46));
        int? hover = null;
        if (Mouse is { } m && m.X >= left && m.X <= left + plotW && m.Y >= top && m.Y <= top + plotH + bottom)
            hover = Math.Clamp((int)((m.X - left) / slot), 0, bars.Count - 1);

        for (var i = 0; i < bars.Count; i++)
        {
            var x = left + slot * i + (slot - barW) / 2;
            if (hover == i)
                dc.DrawRoundedRectangle(Solid(Colors.Gray, 0.12), null, new Rect(left + slot * i + 1, top, slot - 2, plotH), 4, 4);

            var y = top + plotH;
            var vals = bars[i].Values;
            for (var sIdx = 0; sIdx < vals.Count; sIdx++)
            {
                if (vals[sIdx] <= 0) continue;
                var h = vals[sIdx] / max * plotH * Progress;
                var color = sIdx < colors.Count ? colors[sIdx] : Colors.Gray;
                dc.DrawRectangle(Solid(color), null, new Rect(x, y - h, barW, Math.Max(h, 0.5)));
                y -= h;
            }

            if (i == HighlightIndex)
                dc.DrawRoundedRectangle(null, new Pen(AccentBrush, 1.5), new Rect(x - 2, top, barW + 4, plotH + 1), 3, 3);

            var every = Math.Max(1, LabelEvery);
            if (i % every == 0 || i == HighlightIndex)
            {
                var lt = Text(bars[i].Label, 11, i == HighlightIndex ? AccentBrush : Foreground, i == HighlightIndex ? FontWeights.SemiBold : null);
                dc.DrawText(lt, new Point(left + slot * i + slot / 2 - lt.Width / 2, top + plotH + 4));
            }
        }

        if (hover is { } hv && Mouse is { } mp)
        {
            var lines = new List<(string, Color?)> { (bars[hv].Tooltip, null) };
            if (bars[hv].Values.Sum() <= 0) lines.Add((L.T("Kullanım yok"), null));
            DrawTooltip(dc, mp, lines);
        }
    }
}

/// <summary>
/// Çizgi grafik (24 saat / 7 gün eğilimleri). Boşluklar (NaN) bağlanmaz. Üzerine gelince o andaki tüm seriler gösterilir.
/// </summary>
public sealed class LineChart : ChartBase
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series), typeof(IReadOnlyList<ChartSeries>), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty XLabelsProperty = DependencyProperty.Register(nameof(XLabels), typeof(IReadOnlyList<string>), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>İpucunda gösterilen ayrıntılı zaman etiketleri (XLabels ile aynı uzunlukta).</summary>
    public static readonly DependencyProperty PointLabelsProperty = DependencyProperty.Register(nameof(PointLabels), typeof(IReadOnlyList<string>), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThresholdsProperty = DependencyProperty.Register(nameof(Thresholds), typeof(IReadOnlyList<ChartThreshold>), typeof(LineChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(LineChart),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>NaN ise veriye göre ölçeklenir.</summary>
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(LineChart),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string), typeof(LineChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<ChartSeries>? Series { get => (IReadOnlyList<ChartSeries>?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public IReadOnlyList<string>? XLabels { get => (IReadOnlyList<string>?)GetValue(XLabelsProperty); set => SetValue(XLabelsProperty, value); }
    public IReadOnlyList<string>? PointLabels { get => (IReadOnlyList<string>?)GetValue(PointLabelsProperty); set => SetValue(PointLabelsProperty, value); }
    public IReadOnlyList<ChartThreshold>? Thresholds { get => (IReadOnlyList<ChartThreshold>?)GetValue(ThresholdsProperty); set => SetValue(ThresholdsProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var series = Series;
        if (series is null || series.Count == 0 || ActualWidth < 60 || ActualHeight < 40) return;
        var n = series.Max(s => s.Values.Count);
        if (n < 2) return;

        var min = Minimum;
        var max = Maximum;
        if (double.IsNaN(max))
        {
            var dataMax = series.SelectMany(s => s.Values).Where(v => !double.IsNaN(v)).DefaultIfEmpty(10).Max();
            var thr = (Thresholds ?? []).Select(t => t.Value).DefaultIfEmpty(0).Max();
            max = Math.Ceiling(Math.Max(dataMax, thr) * 1.1 / 10) * 10;
            if (max <= min) max = min + 10;
        }

        const double left = 40, bottom = 22, top = 8, right = 6;
        var plotW = ActualWidth - left - right;
        var plotH = ActualHeight - bottom - top;
        double X(int i) => left + plotW * i / (n - 1);
        double Y(double v) => top + plotH - (Math.Clamp(v, min, max) - min) / (max - min) * plotH;

        var gridPen = new Pen(GridBrush, 1);
        const int gridLines = 4;
        for (var g = 0; g <= gridLines; g++)
        {
            var v = min + (max - min) * g / gridLines;
            var y = Y(v);
            dc.DrawLine(gridPen, new Point(left, y), new Point(left + plotW, y));
            var t = Text(v.ToString("0", Tr) + Unit, 11, Foreground);
            dc.DrawText(t, new Point(left - t.Width - 6, y - t.Height / 2));
        }

        foreach (var th in Thresholds ?? [])
        {
            if (th.Value <= min || th.Value >= max) continue;
            var y = Y(th.Value);
            var pen = new Pen(Solid(th.Color, 0.8), 1) { DashStyle = DashStyles.Dash };
            dc.DrawLine(pen, new Point(left, y), new Point(left + plotW, y));
            var t = Text(th.Label, 10, Solid(th.Color));
            dc.DrawText(t, new Point(left + plotW - t.Width - 2, y - t.Height - 1));
        }

        var labels = XLabels;
        if (labels is not null)
        {
            for (var i = 0; i < labels.Count && i < n; i++)
            {
                if (string.IsNullOrEmpty(labels[i])) continue;
                var t = Text(labels[i], 11, Foreground);
                var x = Math.Clamp(X(i) - t.Width / 2, left - 4, ActualWidth - t.Width);
                dc.DrawText(t, new Point(x, top + plotH + 4));
            }
        }

        // Giriş animasyonu: soldan sağa açılır.
        var visible = Math.Max(1, (int)Math.Ceiling((n - 1) * Progress));
        foreach (var s in series)
        {
            var g = new StreamGeometry();
            var area = new StreamGeometry();
            using (var ctx = g.Open())
            using (var actx = area.Open())
            {
                var open = false;
                var runStart = 0;
                for (var i = 0; i <= Math.Min(visible, s.Values.Count - 1); i++)
                {
                    var v = s.Values[i];
                    if (double.IsNaN(v))
                    {
                        if (open) CloseArea(actx, i - 1);
                        open = false;
                        continue;
                    }
                    var p = new Point(X(i), Y(v));
                    if (!open)
                    {
                        ctx.BeginFigure(p, false, false);
                        actx.BeginFigure(new Point(p.X, top + plotH), true, true);
                        actx.LineTo(p, false, false);
                        open = true;
                        runStart = i;
                        // Tek noktalık bölümler görünsün
                        if (i + 1 >= s.Values.Count || double.IsNaN(s.Values[i + 1])) ctx.LineTo(new Point(p.X + 1.5, p.Y), true, false);
                    }
                    else
                    {
                        ctx.LineTo(p, true, true);
                        actx.LineTo(p, false, false);
                    }
                }
                if (open) CloseArea(actx, Math.Min(visible, s.Values.Count - 1));
                _ = runStart;

                void CloseArea(StreamGeometryContext a, int lastIdx)
                {
                    // Son geçerli noktanın altına in.
                    a.LineTo(new Point(X(lastIdx), top + plotH), false, false);
                }
            }
            g.Freeze();
            area.Freeze();
            dc.DrawGeometry(Solid(s.Color, 0.10), null, area);
            dc.DrawGeometry(null, new Pen(Solid(s.Color), 1.6) { LineJoin = PenLineJoin.Round }, g);
        }

        if (Mouse is { } m && m.X >= left && m.X <= left + plotW)
        {
            var idx = Math.Clamp((int)Math.Round((m.X - left) / plotW * (n - 1)), 0, n - 1);
            var x = X(idx);
            dc.DrawLine(new Pen(Foreground, 1) { DashStyle = DashStyles.Dot }, new Point(x, top), new Point(x, top + plotH));
            var lines = new List<(string, Color?)>();
            var title = PointLabels is { } pl && idx < pl.Count ? pl[idx] : labels is not null && idx < labels.Count ? labels[idx] : "";
            lines.Add((title, null));
            var any = false;
            foreach (var s in series)
            {
                if (idx >= s.Values.Count) continue;
                var v = s.Values[idx];
                if (!double.IsNaN(v))
                {
                    any = true;
                    dc.DrawEllipse(Solid(s.Color), new Pen(TooltipBackground, 1.5), new Point(x, Y(v)), 3.5, 3.5);
                }
                lines.Add(($"{s.Name}: {(double.IsNaN(v) ? L.T("veri yok") : v.ToString("0", Tr) + s.Unit)}", s.Color));
            }
            if (!any) lines.Add((L.T("Bu aralıkta ölçüm yok (bilgisayar kapalı veya uykuda)"), null));
            DrawTooltip(dc, m, lines);
        }
    }
}
