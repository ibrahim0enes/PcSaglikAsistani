using PcSaglik.Core.Localization;

using System.Globalization;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Power;

/// <summary>
/// Akıllı boşta kalma motoru. Her izleme turunda <see cref="Tick"/> çağrılır.
///
/// "Boşta" sayılmak için HEPSİ birlikte sağlanmalıdır:
/// - Gerekli süre boyunca fare/klavye girdisi yok (gece aralığında daha kısa süre kullanılabilir).
/// - Aynı süre boyunca sistem sakin: CPU, disk, ağ ve GPU'nun son 2 dakikalık ortalaması eşiklerin altında.
/// - Hiçbir engel yok: ses/video çalmıyor, tam ekran/oyun/sunum/toplantı yok, uyku engelleme isteği yok,
///   Windows Update çalışmıyor, istisna uygulama açık değil.
///
/// Bir engel ortaya çıktığında veya sistem meşgulleştiğinde "sakin" sayacı sıfırlanır: işlem ancak engel bittikten
/// sonra tam bekleme süresi daha geçerse başlar (ör. indirme bitti → 30 dk daha bekle).
///
/// Koşullar sağlanınca motor bir geri sayım başlatır (<see cref="CountdownStarted"/>). Geri sayım yalnızca bir kez
/// uygulanabilir (<see cref="TryBeginExecute"/>); iptal, erteleme ve uyku dönüşü sayacı baştan başlatır.
/// Sınıf iş parçacığı güvenlidir.
/// </summary>
public sealed class AutoShutdownEngine
{
    /// <summary>Kaynak kullanımı bu pencerenin ortalamasıyla değerlendirilir.</summary>
    public static readonly TimeSpan AverageWindow = TimeSpan.FromMinutes(2);
    /// <summary>İki tur arasında bundan uzun boşluk: bilgisayar uyudu / hazırda bekledi.</summary>
    public static readonly TimeSpan SleepGap = TimeSpan.FromMinutes(2);
    /// <summary>Bundan kısa süredir girdi yoksa kullanıcı "kullanımda" sayılır.</summary>
    public static readonly TimeSpan ActiveThreshold = TimeSpan.FromMinutes(1);
    /// <summary>Pencere işlemi tetiklemezse motor bu kadar gecikmeyle kendisi tetikler.</summary>
    public static readonly TimeSpan ExecuteGrace = TimeSpan.FromSeconds(5);

    private static CultureInfo Tr => L.Culture;

    private readonly IClock _clock;
    private readonly object _gate = new();
    private readonly Queue<(DateTime At, double Cpu, double Disk, double Net, double Gpu)> _samples = new();
    private AutoShutdownSettings _settings;
    private DateTime _quietSince;
    private DateTime? _lastTick;
    private DateTime? _snoozedUntil;
    private CountdownInfo? _countdown;
    private bool _blockedReported;
    /// <summary>
    /// Bir işlem uygulandıktan (veya test modunda simüle edildikten) sonra false olur; kullanıcı geri dönüp girdi
    /// yapana kadar yeniden tetiklenmez. Böylece uyku başarısız olursa veya Modern Bekleme'de bilgisayar uyanık
    /// kalırsa uyarı tekrar tekrar gösterilmez.
    /// </summary>
    private bool _armed = true;

    public AutoShutdownEngine(AutoShutdownSettings settings, IClock clock)
    {
        _settings = settings;
        _clock = clock;
        // Uygulama açılır açılmaz kapatma olmasın: sayaç uygulamanın başlangıcından itibaren işler.
        _quietSince = clock.Now;
    }

    public AutoShutdownStatus Status { get; private set; } = AutoShutdownStatus.Initial;

    public CountdownInfo? Countdown { get { lock (_gate) return _countdown; } }

    public void UpdateSettings(AutoShutdownSettings settings)
    {
        lock (_gate)
        {
            var wasEnabled = _settings.Enabled;
            _settings = settings;
            // Yeni açıldıysa tam bekleme süresi baştan işlesin.
            if (!wasEnabled && settings.Enabled) ResetQuiet(_clock.Now);
        }
    }

    /// <summary>Bu anda gereken boşta kalma süresi (gece aralığında daha kısa olabilir).</summary>
    public TimeSpan RequiredIdle(DateTime now)
    {
        var s = _settings;
        return TimeSpan.FromMinutes(s.ScheduleEnabled && InWindow(s, now) ? s.WindowIdleMinutes : s.IdleMinutes);
    }

    /// <summary>Saat aralığı gece yarısını geçebilir (ör. 23:00–07:00).</summary>
    public static bool InWindow(AutoShutdownSettings s, DateTime now)
    {
        var t = TimeOnly.FromDateTime(now);
        return s.WindowStart <= s.WindowEnd
            ? t >= s.WindowStart && t < s.WindowEnd
            : t >= s.WindowStart || t < s.WindowEnd;
    }

    public AutoShutdownDecision? Tick(IdleInputs x)
    {
        lock (_gate)
        {
            var now = _clock.Now;
            var s = _settings;

            // Uyku/hazırda bekleme dönüşü: geçmiş ölçümler geçersiz, sayaç baştan.
            if (_lastTick is { } last && now - last > SleepGap)
            {
                ResetQuiet(now);
                _samples.Clear();
                _countdown = null;
            }
            _lastTick = now;
            AddSample(now, x);
            if (x.InputIdle < ActiveThreshold)
            {
                _blockedReported = false;
                _armed = true;
            }

            if (_countdown is { } cd)
            {
                Status = new(AutoShutdownState.Countdown,
                    L.F($"Geri sayım: {PowerText.ActionName(cd.Action)} • {Math.Max(0, (int)(cd.Deadline - now).TotalSeconds)} sn"),
                    x.InputIdle, RequiredIdle(now), [], cd.Deadline);
                if (now >= cd.Deadline + ExecuteGrace && TakeCountdown(now) is { } due)
                {
                    _armed = false;
                    return new ExecuteDue(due);
                }
                return null;
            }

            if (!s.Enabled) return Idle(AutoShutdownState.Disabled, L.T("Kapalı"), now);
            if (s.PausedUntil is { } p && p > now)
                return Idle(AutoShutdownState.Paused, L.F($"Geçici olarak durduruldu ({Until(p, now)})"), now, p);
            if (_snoozedUntil is { } z && z > now)
                return Idle(AutoShutdownState.Snoozed, L.F($"Ertelendi ({Until(z, now)})"), now, z);
            if (!_armed)
                return Idle(AutoShutdownState.Waiting, L.T("İşlem uygulandı; kullanıcı dönünce yeniden başlar"), now);
            if (s.OnlyDuringWindow && !InWindow(s, now))
                return Idle(AutoShutdownState.OutsideHours,
                    L.F($"Yalnızca {s.WindowStart:HH\\:mm}–{s.WindowEnd:HH\\:mm} arasında çalışır"), now);

            var required = RequiredIdle(now);
            var reasons = new List<string>(x.Blockers);
            var (cpu, disk, net, gpu) = Averages();
            if (cpu > s.CpuMaxPercent)
                reasons.Add(L.F($"İşlemci meşgul (ort. %{cpu.ToString("0", Tr)}): derleme, render veya arka plan işi sürüyor olabilir"));
            if (disk > s.DiskMaxMBps * 1024 * 1024)
                reasons.Add(L.F($"Disk etkinliği yüksek (ort. {Format.Rate(disk)}): kopyalama veya kurulum sürüyor olabilir"));
            if (net > s.NetMaxKBps * 1024)
                reasons.Add(L.F($"Ağ trafiği var (ort. {Format.Rate(net)}): indirme veya yükleme sürüyor olabilir"));
            if (gpu > s.GpuMaxPercent)
                reasons.Add(L.F($"Ekran kartı meşgul (ort. %{gpu.ToString("0", Tr)}): render veya oyun sürüyor olabilir"));

            if (reasons.Count > 0)
            {
                _quietSince = now;
                Status = new(AutoShutdownState.Blocked, L.T("Bekliyor: ") + reasons[0], x.InputIdle, required, reasons);
                if (x.InputIdle >= required && !_blockedReported)
                {
                    _blockedReported = true;
                    return new BlockedWhileIdle(reasons, x.InputIdle);
                }
                return null;
            }

            var quietFor = now - _quietSince;
            var idleFor = x.InputIdle < quietFor ? x.InputIdle : quietFor;
            if (x.InputIdle < ActiveThreshold)
            {
                Status = new(AutoShutdownState.Active,
                    L.F($"Kullanımda • boşta kalınca {Format.Duration(required)} sonra {L.InSentence(PowerText.ActionName(s.Action))}"),
                    idleFor, required, []);
                return null;
            }

            Status = new(AutoShutdownState.Waiting,
                L.F($"Boşta: {Format.Duration(idleFor)} / {Format.Duration(required)}"), idleFor, required, []);
            if (idleFor < required) return null;

            var info = new CountdownInfo(s.Action, now, now.AddSeconds(s.CountdownSeconds), s.TestMode,
                BuildReason(x.InputIdle, cpu, disk, net, gpu, now));
            _countdown = info;
            Status = Status with { State = AutoShutdownState.Countdown, Text = L.T("Geri sayım başladı") };
            return new CountdownStarted(info);
        }
    }

    /// <summary>
    /// Geri sayımı uygulamak üzere alır. Yalnızca bir kez başarılı olur (pencere ve yedek yol yarışırsa çift işlem olmaz).
    /// Sonrasında sayaç baştan başlar; uyanınca hemen tekrar tetiklenmez.
    /// </summary>
    public CountdownInfo? TryBeginExecute()
    {
        lock (_gate)
        {
            var cd = TakeCountdown(_clock.Now);
            if (cd is not null) _armed = false;
            return cd;
        }
    }

    /// <summary>Kullanıcı iptal etti: yeni bir tam boşta kalma süresi gerekir.</summary>
    public CountdownInfo? Cancel()
    {
        lock (_gate)
        {
            var cd = TakeCountdown(_clock.Now);
            _blockedReported = false;
            return cd;
        }
    }

    /// <summary>Ertele: ayarlardaki süre boyunca hiçbir işlem yapılmaz.</summary>
    public CountdownInfo? Snooze()
    {
        lock (_gate)
        {
            var now = _clock.Now;
            var cd = TakeCountdown(now);
            _snoozedUntil = now.AddMinutes(_settings.SnoozeMinutes);
            return cd;
        }
    }

    public DateTime? SnoozedUntil { get { lock (_gate) return _snoozedUntil; } }

    /// <summary>
    /// Akışı denemek için elle geri sayım başlatır. Her zaman simülasyondur (test modu kapalı olsa bile hiçbir şey
    /// kapatılmaz). Başka bir geri sayım sürüyorsa null döner.
    /// </summary>
    public CountdownInfo? StartTest()
    {
        lock (_gate)
        {
            if (_countdown is not null) return null;
            var now = _clock.Now;
            _countdown = new CountdownInfo(_settings.Action, now, now.AddSeconds(_settings.CountdownSeconds), Simulated: true,
                L.T("Elle başlatılan deneme (Ayarlar → Otomatik kapatma → Akışı dene). Gerçek bir işlem uygulanmayacak."));
            return _countdown;
        }
    }

    private CountdownInfo? TakeCountdown(DateTime now)
    {
        var cd = _countdown;
        if (cd is null) return null;
        _countdown = null;
        ResetQuiet(now);
        return cd;
    }

    private void ResetQuiet(DateTime now) => _quietSince = now;

    private AutoShutdownDecision? Idle(AutoShutdownState state, string text, DateTime now, DateTime? until = null)
    {
        ResetQuiet(now);
        Status = new(state, text, TimeSpan.Zero, RequiredIdle(now), [], until);
        return null;
    }

    private void AddSample(DateTime now, IdleInputs x)
    {
        _samples.Enqueue((now, x.CpuPercent ?? 0, x.DiskBytesPerSec ?? 0, x.NetBytesPerSec ?? 0, x.GpuPercent ?? 0));
        while (_samples.Count > 0 && now - _samples.Peek().At > AverageWindow) _samples.Dequeue();
    }

    private (double Cpu, double Disk, double Net, double Gpu) Averages()
    {
        if (_samples.Count == 0) return (0, 0, 0, 0);
        double c = 0, d = 0, n = 0, g = 0;
        foreach (var s in _samples) { c += s.Cpu; d += s.Disk; n += s.Net; g += s.Gpu; }
        var k = _samples.Count;
        return (c / k, d / k, n / k, g / k);
    }

    private string BuildReason(TimeSpan inputIdle, double cpu, double disk, double net, double gpu, DateTime now)
    {
        var s = _settings;
        var window = s.ScheduleEnabled && InWindow(s, now)
            ? L.F($" (saat aralığı {s.WindowStart:HH\\:mm}–{s.WindowEnd:HH\\:mm} kuralı: {s.WindowIdleMinutes} dk)")
            : "";
        return L.F($"{Format.Duration(inputIdle)} boyunca fare/klavye kullanılmadı{window}. " +
               $"Son 2 dakikada işlemci ort. %{cpu.ToString("0", Tr)}, disk {Format.Rate(disk)}, ağ {Format.Rate(net)}, " +
               $"ekran kartı %{gpu.ToString("0", Tr)}. Ses/video, tam ekran uygulama ve uyku engelleyici bulunmadı.");
    }

    /// <summary>Türkçe ek uyumu sorununa girmemek için "bitiş: 14:30" biçimi.</summary>
    public static string Until(DateTime t, DateTime now) =>
        t.Date == now.Date ? L.F($"bitiş: {t:HH\\:mm}") : L.F($"bitiş: {t.ToString(L.T("d MMMM HH\\:mm"), Tr)}");
}
