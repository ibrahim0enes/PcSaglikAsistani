using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using PcSaglik.App.Services;

namespace PcSaglik.App.ViewModels;

/// <summary>Sayfa modeli. Pencere kapanınca veya sayfa değişince Dispose edilir (bellek tasarrufu).</summary>
public abstract class PageViewModel : ObservableObject, IDisposable
{
    public virtual void Dispose() { }

    /// <summary>İçerik aynıysa eski listeyi korur; böylece ekrandaki satırlar boş yere baştan kurulmaz.</summary>
    protected static IReadOnlyList<T> Keep<T>(IReadOnlyList<T> old, IReadOnlyList<T> next) => old.SequenceEqual(next) ? old : next;
}

/// <summary>İzleme servisinden canlı veri alan sayfa. Güncellemeler arayüz iş parçacığına taşınır.</summary>
public abstract class LivePageViewModel : PageViewModel
{
    protected MonitoringService Monitor { get; }
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer? _clock;
    private bool _disposed;

    protected LivePageViewModel(MonitoringService monitor, bool secondTicker = false)
    {
        Monitor = monitor;
        Monitor.Updated += OnUpdated;
        if (secondTicker)
        {
            _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clock.Tick += (_, _) => OnSecond();
            _clock.Start();
        }
    }

    private void OnUpdated()
    {
        if (_disposed) return;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (!_disposed) Refresh(); });
    }

    /// <summary>Yeni ölçüm geldiğinde (arayüz iş parçacığında).</summary>
    protected abstract void Refresh();

    /// <summary>Saniyede bir (sayaçlar için).</summary>
    protected virtual void OnSecond() { }

    public override void Dispose()
    {
        _disposed = true;
        Monitor.Updated -= OnUpdated;
        _clock?.Stop();
    }
}
