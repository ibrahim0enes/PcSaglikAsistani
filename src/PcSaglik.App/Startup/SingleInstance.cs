namespace PcSaglik.App.Startup;

/// <summary>
/// Tek örnek garantisi. İkinci örnek açılırsa mevcut örneğe "pencereni göster" sinyali gönderip kapanır.
/// Not: Mevcut örnek yönetici olarak çalışıyorsa, normal izinli işlem Windows güvenliği nedeniyle sinyal gönderemeyebilir;
/// bu durumda kullanıcıya tepsi simgesini kullanması söylenir.
/// </summary>
public static class SingleInstance
{
    private const string MutexName = @"Local\PcSaglikAsistani.Instance";
    private const string ShowEventName = @"Local\PcSaglikAsistani.Show";

    private static Mutex? _mutex;
    private static EventWaitHandle? _showEvent;
    private static RegisteredWaitHandle? _registration;

    public static bool TryAcquire(TimeSpan wait)
    {
        try
        {
            _mutex = new Mutex(false, MutexName);
        }
        catch (UnauthorizedAccessException)
        {
            return false; // Yönetici olarak çalışan bir örnek var.
        }

        bool acquired;
        try { acquired = _mutex.WaitOne(wait); }
        catch (AbandonedMutexException) { acquired = true; } // Önceki örnek çöktü; sahipliği devral.

        if (!acquired)
        {
            _mutex.Dispose();
            _mutex = null;
        }
        return acquired;
    }

    /// <summary>Çalışan örneğe pencereyi göstermesini söyler. Başarısızsa false.</summary>
    public static bool SignalExisting()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ShowEventName);
            return ev.Set();
        }
        catch
        {
            return false;
        }
    }

    public static void ListenForShowRequests(Action onShow)
    {
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _registration = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => onShow(), null, Timeout.Infinite, false);
    }

    /// <summary>Kapanışta veya yönetici olarak yeniden başlatmadan önce çağrılır. Mutex'i alan (UI) iş parçacığında çağrılmalıdır.</summary>
    public static void Release()
    {
        _registration?.Unregister(null);
        _registration = null;
        _showEvent?.Dispose();
        _showEvent = null;
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { /* zaten bırakılmış */ }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
