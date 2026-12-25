using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PcSaglik.App.Controls;

/// <summary>
/// Uzun sayfaları arayüzü dondurmadan kuran dikey panel. İlk karede yalnızca ekrana sığan bölüm ölçülür;
/// kalanı, araya çizim ve fare/klavye girdisi girebilecek küçük dilimlerle tamamlanır.
/// Ölçülmemiş öğelerin şablonu oluşturulmadığı için sayfa açılışındaki asıl maliyet zamana yayılır.
/// </summary>
public sealed class ProgressiveStackPanel : Panel
{
    private const double FirstBudgetMs = 50;
    private const double SliceBudgetMs = 12;

    private int _ready;
    private bool _advance = true;
    private bool _first = true;
    private bool _scheduled;

    /// <summary>Başka bir aşamalı panelin içindeyse ilk karede de yalnızca küçük bir dilim ölçülür.</summary>
    public bool IsNested { get; set; }

    protected override Size MeasureOverride(Size constraint)
    {
        var slot = new Size(constraint.Width, double.PositiveInfinity);
        double width = 0, height = 0;
        var children = InternalChildren;
        _ready = Math.Min(_ready, children.Count);

        void Measure(UIElement child)
        {
            child.Measure(slot);
            width = Math.Max(width, child.DesiredSize.Width);
            height += child.DesiredSize.Height;
        }

        for (var i = 0; i < _ready; i++) Measure(children[i]);

        if (_advance && _ready < children.Count)
        {
            _advance = false;
            var firstScreen = _first && !IsNested;
            var budget = firstScreen ? FirstBudgetMs : SliceBudgetMs;
            var screen = firstScreen ? Window.GetWindow(this)?.ActualHeight ?? 800 : double.PositiveInfinity;
            _first = false;
            var clock = Stopwatch.StartNew();
            do Measure(children[_ready++]);
            while (_ready < children.Count && height < screen && clock.Elapsed.TotalMilliseconds < budget);
        }
        if (_ready < children.Count) ScheduleNext();
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        double y = 0;
        // Ölçülmemiş öğeler yerleştirilmez: Arrange onları ölçmeye zorlardı.
        for (var i = 0; i < Math.Min(_ready, InternalChildren.Count); i++)
        {
            var child = InternalChildren[i];
            child.Arrange(new Rect(0, y, Math.Max(arrangeSize.Width, child.DesiredSize.Width), child.DesiredSize.Height));
            y += child.DesiredSize.Height;
        }
        return arrangeSize;
    }

    private void ScheduleNext()
    {
        if (_scheduled) return;
        _scheduled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _scheduled = false;
            _advance = true;
            InvalidateMeasure();
        });
    }
}
