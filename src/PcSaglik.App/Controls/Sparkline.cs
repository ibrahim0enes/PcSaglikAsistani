using System.Windows;
using System.Windows.Media;

namespace PcSaglik.App.Controls;

/// <summary>Hafif mini grafik (son ~3 dakika). Eksik (NaN) değerler atlanır. Grafik kütüphanesi yüklemeden çizilir.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline), new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Üst sınır. NaN ise verinin en büyük değerine göre ölçeklenir.</summary>
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(Sparkline), new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>Grafiğin kaç örnek genişliğinde çizileceği (az veriyle sağdan dolar).</summary>
    public int Capacity { get; set; } = 90;

    public Sparkline() => FlowDirection = FlowDirection.LeftToRight; // zaman ekseni her dilde soldan sağa

    protected override void OnRender(DrawingContext dc)
    {
        var values = Values;
        if (values is null || values.Count < 2 || ActualWidth <= 0 || ActualHeight <= 0) return;

        var max = double.IsNaN(Maximum) ? Math.Max(1, values.Where(v => !double.IsNaN(v)).DefaultIfEmpty(1).Max() * 1.15) : Maximum;
        var step = ActualWidth / Math.Max(Capacity - 1, values.Count - 1);
        var offset = ActualWidth - step * (values.Count - 1);
        var h = ActualHeight;

        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var lc = line.Open())
        using (var ac = area.Open())
        {
            var started = false;
            Point first = default, last = default;
            for (var i = 0; i < values.Count; i++)
            {
                if (double.IsNaN(values[i])) continue;
                var p = new Point(offset + i * step, h - Math.Clamp(values[i] / max, 0, 1) * (h - 2) - 1);
                if (!started)
                {
                    lc.BeginFigure(p, false, false);
                    ac.BeginFigure(new Point(p.X, h), true, true);
                    ac.LineTo(p, false, false);
                    first = p;
                    started = true;
                }
                else
                {
                    lc.LineTo(p, true, true);
                    ac.LineTo(p, false, false);
                }
                last = p;
            }
            if (!started) return;
            ac.LineTo(new Point(last.X, h), false, false);
            _ = first;
        }
        line.Freeze();
        area.Freeze();

        var fill = Stroke.Clone();
        fill.Opacity = 0.15;
        fill.Freeze();
        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, new Pen(Stroke, 1.6) { LineJoin = PenLineJoin.Round }, line);
    }
}
