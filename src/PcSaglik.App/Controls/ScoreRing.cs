using PcSaglik.Core.Localization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PcSaglik.App.Converters;
using PcSaglik.Core.Models;

namespace PcSaglik.App.Controls;

/// <summary>Sağlık Skoru halkası: 0–100 değeri yumuşak animasyonla çizer, rengi durum seviyesine göre değişir.</summary>
public sealed class ScoreRing : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ScoreRing), new PropertyMetadata(0.0, OnValueChanged));

    private static readonly DependencyProperty DisplayValueProperty = DependencyProperty.Register(
        "DisplayValue", typeof(double), typeof(ScoreRing), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(StatusLevel), typeof(ScoreRing), new FrameworkPropertyMetadata(StatusLevel.Unknown, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
        nameof(Caption), typeof(string), typeof(ScoreRing), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(ScoreRing), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(ScoreRing), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public StatusLevel Level { get => (StatusLevel)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public string Caption { get => (string)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public ScoreRing() => FlowDirection = FlowDirection.LeftToRight; // sağdan sola dillerde sayı aynalanmasın

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ring = (ScoreRing)d;
        ring.BeginAnimation(DisplayValueProperty, new DoubleAnimation((double)e.NewValue, TimeSpan.FromMilliseconds(700))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = (size - Thickness) / 2;
        var value = Math.Clamp((double)GetValue(DisplayValueProperty), 0, 100);
        var brush = StatusToBrushConverter.For(Level);

        var track = new Pen(new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)), Thickness);
        dc.DrawEllipse(null, track, center, r, r);

        if (value > 0.1)
        {
            var pen = new Pen(brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            var angle = 360 * value / 100;
            if (angle >= 359.9)
            {
                dc.DrawEllipse(null, pen, center, r, r);
            }
            else
            {
                var rad = angle * Math.PI / 180;
                var start = new Point(center.X, center.Y - r);
                var end = new Point(center.X + r * Math.Sin(rad), center.Y - r * Math.Cos(rad));
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(start, false, false);
                    ctx.ArcTo(end, new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
            }
        }

        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var typeface = new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var text = new FormattedText(Level == StatusLevel.Unknown ? "—" : value.ToString("0"), L.TextCulture,
            FlowDirection.LeftToRight, typeface, size * 0.3, Foreground, dpi);
        var captionText = new FormattedText(Caption ?? "", L.TextCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), Math.Max(11, size * 0.09), brush, dpi);
        var totalH = text.Height + captionText.Height;
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - totalH / 2));
        dc.DrawText(captionText, new Point(center.X - captionText.Width / 2, center.Y - totalH / 2 + text.Height));
    }
}
