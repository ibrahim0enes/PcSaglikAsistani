using PcSaglik.Platform.SystemIntegration;

namespace PcSaglik.App.Startup;

/// <summary>
/// Tek örnek garantisi. İkinci örnek açılırsa mevcut örneğe "pencereni göster" sinyali gönderip kapanır.
/// Mevcut örnek yönetici olarak çalışsa bile bu sinyali alır (<see cref="UserSignal"/>); kapatma sinyali ise Windows'un
/// varsayılan korumasında kalır. Sinyal gönderilemezse kullanıcıya tepsi simgesini kullanması söylenir.
/// </summary>
public static class SingleInstance
{
    private const string MutexName = @"Local\PcSaglikAsistani.Instance";
    private const string ShowEventName = @"Local\PcSaglikAsistani.Show";
    private const string ExitEventName = @"Local\PcSaglikAsistani.Exit";

    private static Mutex? _mutex;
    private static EventWaitHandle? _showEvent;
    private static RegisteredWaitHandle? _registration;
    private static EventWaitHandle? _exitEvent;
    private static RegisteredWaitHandle? _exitRegistration;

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

    /// <summary>Çalışan örnek henüz açılıyor olabilir: sinyali <paramref name="wait"/> süresince yeniden dener.</summary>
    public static bool SignalExisting(TimeSpan wait)
    {
        var until = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        while (!SignalExisting())
        {
            if (Environment.TickCount64 >= until) return false;
            Thread.Sleep(200);
        }
        return true;
    }

    /// <summary>Çalışan örneğe pencereyi göstermesini söyler. Başarısızsa false.</summary>
    public static bool SignalExisting()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ShowEventName);
            UserSignal.AllowForeground();
            return ev.Set();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Çalışan örneğe kapanmasını söyler (kurulum/kaldırma). Çalışan örnek yoksa false.</summary>
    public static bool SignalExit()
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(ExitEventName);
            return ev.Set();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Çalışan bir örnek var mı (en fazla <paramref name="wait"/> kadar kapanmasını bekler)?</summary>
    public static bool IsRunning(TimeSpan wait)
    {
        try
        {
            using var m = new Mutex(false, MutexName);
            bool acquired;
            try { acquired = m.WaitOne(wait); }
            catch (AbandonedMutexException) { acquired = true; }
            if (acquired) m.ReleaseMutex();
            return !acquired;
        }
        catch (UnauthorizedAccessException) { return true; }
    }

    public static void ListenForExitRequests(Action onExit)
    {
        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        _exitRegistration = ThreadPool.RegisterWaitForSingleObject(_exitEvent, (_, _) => onExit(), null, Timeout.Infinite, true);
    }

    public static void ListenForShowRequests(Action onShow)
    {
        try { _showEvent = UserSignal.Create(ShowEventName); }
        catch (System.ComponentModel.Win32Exception) { _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName); }
        _registration = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => onShow(), null, Timeout.Infinite, false);
    }

    /// <summary>Kapanışta veya yönetici olarak yeniden başlatmadan önce çağrılır. Mutex'i alan (UI) iş parçacığında çağrılmalıdır.</summary>
    public static void Release()
    {
        _registration?.Unregister(null);
        _registration = null;
        _exitRegistration?.Unregister(null);
        _exitRegistration = null;
        _exitEvent?.Dispose();
        _exitEvent = null;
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
