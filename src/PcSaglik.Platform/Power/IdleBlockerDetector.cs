using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Settings;
using static PcSaglik.Platform.Power.PowerNative;
using PcSaglik.Core.Localization;

namespace PcSaglik.Platform.Power;

/// <summary>
/// Otomatik kapatmayı engelleyen durumları tespit eder (tam ekran/toplantı durumu ActivityProvider'dan gelir):
/// - Ses/video çalıyor (son 60 sn içinde ses duyuldu)
/// - Bir uygulama Windows'tan uykuyu engellemesini istemiş ("powercfg /requests" mantığı; indirme, video, sunum…)
/// - Windows Update çalışıyor
/// - Kullanıcının istisna listesindeki bir uygulama açık
///
/// İşlem listesi görece pahalı olduğundan en fazla 20 sn'de bir okunur. Hiçbir yöntem yönetici izni gerektirmez.
/// </summary>
public sealed class IdleBlockerDetector(ILogger<IdleBlockerDetector> log) : IDisposable
{
    private static readonly TimeSpan AudioMemory = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ProcessCacheTime = TimeSpan.FromSeconds(20);
    /// <summary>Windows Update'in kurulum/tarama işlemleri.</summary>
    private static readonly string[] UpdateProcesses = ["TiWorker", "MoUsoCoreWorker", "wuauclt"];

    private readonly AudioActivity _audio = new();
    private DateTime _lastAudioAt = DateTime.MinValue;
    private DateTime _processesReadAt = DateTime.MinValue;
    private HashSet<string> _processes = new(StringComparer.OrdinalIgnoreCase);
    private bool _powerErrorLogged;

    /// <summary>Etkin engellerin Türkçe açıklamaları. Boş liste = engel yok.</summary>
    public IReadOnlyList<string> Detect(AutoShutdownSettings s, DateTime now)
    {
        var reasons = new List<string>();

        if (s.BlockOnAudio)
        {
            var playing = _audio.IsPlaying();
            if (playing == true) _lastAudioAt = now;
            if (now - _lastAudioAt < AudioMemory) reasons.Add(L.T("Ses veya video çalıyor"));
        }

        if (s.BlockOnPowerRequests && PowerRequestReason() is { } pr) reasons.Add(pr);

        if (s.BlockOnWindowsUpdate || s.ExceptionApps.Count > 0)
        {
            var procs = RunningProcesses(now);
            if (s.BlockOnWindowsUpdate && UpdateProcesses.Any(procs.Contains))
                reasons.Add(L.T("Windows Update çalışıyor (güncelleme kuruluyor veya taranıyor)"));
            var exceptions = s.ExceptionApps.Where(procs.Contains).ToList();
            if (exceptions.Count > 0)
                reasons.Add(L.T("İstisna listesindeki uygulama açık: ") + string.Join(", ", exceptions));
        }

        return reasons;
    }

    /// <summary>
    /// Sistem genelindeki yürütme durumu: bir uygulama "sistem/ekran açık kalsın" istediyse Windows kendi uykusunu da
    /// erteler. Hangi uygulama olduğunu görmek yönetici izni gerektirir (powercfg /requests), burada yalnızca varlığı okunur.
    /// </summary>
    private string? PowerRequestReason()
    {
        try
        {
            if (CallNtPowerInformation(SystemExecutionState, IntPtr.Zero, 0, out var state, 4) != 0) return null;
            if ((state & ES_DISPLAY_REQUIRED) != 0)
                return L.T("Bir uygulama ekranın açık kalmasını istiyor (video, sunum veya toplantı olabilir)");
            if ((state & (ES_SYSTEM_REQUIRED | ES_AWAYMODE_REQUIRED)) != 0)
                return L.T("Bir uygulama uykunun engellenmesini istiyor (indirme, yedekleme veya ses akışı olabilir)");
        }
        catch (Exception ex)
        {
            if (!_powerErrorLogged) { _powerErrorLogged = true; log.LogDebug(ex, "Uyku engelleme istekleri okunamadı"); }
        }
        return null;
    }

    private HashSet<string> RunningProcesses(DateTime now)
    {
        if (now - _processesReadAt < ProcessCacheTime) return _processes;
        _processesReadAt = now;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try { set.Add(p.ProcessName); }
            catch { /* işlem bu arada kapandı */ }
            finally { p.Dispose(); }
        }
        _processes = set;
        return set;
    }

    public void Dispose() => _audio.Dispose();
}
