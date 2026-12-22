using System.Runtime.InteropServices;

namespace PcSaglik.Platform.Jobs;

/// <summary>
/// İş sürerken Windows'un bilgisayarı uykuya almasını engeller (ekran yine kapanabilir). Windows'un kendi
/// "sistem gerekli" isteğidir; powercfg /requests çıktısında görünür, ayar değiştirmez. Çağıran iş parçacığına bağlıdır:
/// açma ve kapatma aynı (arayüz) iş parçacığından yapılmalıdır.
/// </summary>
public static class KeepAwake
{
    private const uint ES_CONTINUOUS = 0x80000000;
    private const uint ES_SYSTEM_REQUIRED = 0x00000001;

    public static bool Set(bool awake) =>
        SetThreadExecutionState(awake ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED : ES_CONTINUOUS) != 0;

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}

/// <summary>
/// Bir klasörde (alt klasörler dahil) son dosya değişikliğinin zamanı. Yalnızca olay zamanı tutulur; dosya adı veya
/// içeriği saklanmaz. İzleme arabelleği taşarsa "değişiklik oldu" sayılır (güvenli taraf: iş sürüyor).
/// </summary>
public sealed class FolderActivityWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private long _lastChangeTicks;

    public FolderActivityWatcher(string path)
    {
        _lastChangeTicks = DateTime.Now.Ticks;
        _watcher = new FileSystemWatcher(path)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };
        _watcher.Changed += (_, _) => Touch();
        _watcher.Created += (_, _) => Touch();
        _watcher.Deleted += (_, _) => Touch();
        _watcher.Renamed += (_, _) => Touch();
        _watcher.Error += (_, _) => Touch();
        _watcher.EnableRaisingEvents = true;
    }

    public DateTime LastChange => new(Interlocked.Read(ref _lastChangeTicks));

    private void Touch() => Interlocked.Exchange(ref _lastChangeTicks, DateTime.Now.Ticks);

    public void Dispose() => _watcher.Dispose();
}

/// <summary>Pil var mı (dizüstü/tablet)? Enerji tahmininde varsayılan boşta gücü seçmek için.</summary>
public static class DeviceInfo
{
    public static bool HasBattery()
    {
        try { return GetSystemPowerStatus(out var s) && s.BatteryFlag != 128 && s.BatteryFlag != 255; }
        catch { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
}
