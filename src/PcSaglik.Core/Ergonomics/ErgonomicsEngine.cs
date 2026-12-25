using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Models;
using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Ergonomics;

/// <summary>
/// Sağlıklı kullanım motoru. Her izleme turunda <see cref="Tick"/> çağrılır; gösterilmesi gereken hatırlatmayı döndürür.
///
/// Kurallar:
/// - Etkin kullanım süresi her hatırlatma türü için ayrı sayaçta birikir.
/// - Girdi olmadan geçen süre <c>BreakIdleThresholdMinutes</c>'ı aşarsa (ve tam ekran video gibi pasif kullanım yoksa)
///   mola sayılır: göz, duruş ve mola sayaçları ile kesintisiz kullanım oturumu sıfırlanır. Su sayacı sıfırlanmaz.
/// - Bilgisayar uyku/hazırda beklemeden dönerse (turlar arası boşluk eşikten büyük) bu da mola sayılır.
/// - Rahatsız etmeme durumunda (tam ekran, oyun, sunum, toplantı) hatırlatma gösterilmez, durum bitince gösterilir.
/// - Kullanıcı hatırlatmaları geçici susturduysa süre bitene kadar hiçbiri gösterilmez.
/// - Aynı anda birden fazla hatırlatma gerekirse öncelik sırasıyla tek bir tanesi gösterilir; ikisi arasında en az
///   <c>MinGapBetweenRemindersMinutes</c> bırakılır.
///
/// Sınıf iş parçacığı güvenlidir: izleme döngüsü ve arayüz aynı anda çağırabilir.
/// </summary>
public sealed class ErgonomicsEngine
{
    private static readonly ReminderKind[] IntervalKinds = [ReminderKind.Break, ReminderKind.Eye, ReminderKind.Posture, ReminderKind.Water];

    private readonly IClock _clock;
    private readonly object _gate = new();
    private ErgonomicsSettings _settings;

    private readonly Dictionary<ReminderKind, TimeSpan> _counters = new();
    private readonly HashSet<double> _tiersShown = [];
    private readonly HashSet<ReminderKind> _deferredReported = [];
    private DateTime? _lastTick;
    private DateTime? _sessionStart;
    private bool _onBreak = true; // başlangıçta oturum yok; ilk etkin turda başlar
    private DateTime _lastShownAt = DateTime.MinValue;
    private DateTime? _lastNightShown;
    private DateTime? _longUseSnoozedUntil;
    private DateTime? _manualBreakUntil;

    /// <summary>Kesintisiz kullanım oturumu bitti (başlangıç, bitiş).</summary>
    public event Action<DateTime, DateTime>? SessionEnded;
    /// <summary>Mola başladı (başlangıç zamanı, neden).</summary>
    public event Action<DateTime, BreakSource>? BreakStarted;
    /// <summary>Hatırlatma rahatsız etmeme nedeniyle ertelendi (her hatırlatma için bir kez).</summary>
    public event Action<ReminderKind>? ReminderDeferred;

    public ErgonomicsEngine(ErgonomicsSettings settings, IClock clock)
    {
        _settings = settings;
        _clock = clock;
        foreach (var k in IntervalKinds) _counters[k] = TimeSpan.Zero;
    }

    public void UpdateSettings(ErgonomicsSettings settings)
    {
        lock (_gate) _settings = settings;
    }

    /// <summary>Şu anki kesintisiz kullanım süresi (molada ise sıfır).</summary>
    public TimeSpan ContinuousUse
    {
        get { lock (_gate) return _sessionStart is { } s && !_onBreak ? _clock.Now - s : TimeSpan.Zero; }
    }

    public bool IsOnBreak { get { lock (_gate) return _onBreak; } }

    public DateTime? ManualBreakUntil { get { lock (_gate) return _manualBreakUntil; } }

    /// <summary>Belirtilen tür için bir sonraki hatırlatmaya kalan etkin kullanım süresi.</summary>
    public TimeSpan? TimeUntil(ReminderKind kind)
    {
        lock (_gate)
        {
            if (!_settings.Enabled || !IsEnabled(kind) || !_counters.TryGetValue(kind, out var c)) return null;
            var left = Interval(kind) - c;
            return left < TimeSpan.Zero ? TimeSpan.Zero : left;
        }
    }

    /// <summary>Kullanıcı "Mola ver" dedi: süre boyunca mola sayılır.</summary>
    public void StartManualBreak(TimeSpan? duration = null)
    {
        List<Action> events;
        lock (_gate)
        {
            _manualBreakUntil = _clock.Now + (duration ?? TimeSpan.FromMinutes(_settings.BreakDurationMinutes));
            events = BeginBreak(_clock.Now, BreakSource.Manual);
        }
        foreach (var e in events) e();
    }

    /// <summary>Manuel molayı erken bitir.</summary>
    public void EndManualBreak()
    {
        lock (_gate) _manualBreakUntil = null;
    }

    /// <summary>Bir hatırlatmaya kullanıcının verdiği yanıtı işler.</summary>
    public void Acknowledge(ReminderKind kind, ReminderOutcome outcome, double tier = 0)
    {
        lock (_gate)
        {
            if (outcome != ReminderOutcome.Snoozed) return; // Gösterildiğinde sayaç zaten sıfırlandı.
            var snooze = TimeSpan.FromMinutes(_settings.SnoozeMinutes);
            switch (kind)
            {
                case ReminderKind.LongUse:
                    _tiersShown.Remove(tier);
                    _longUseSnoozedUntil = _clock.Now + snooze;
                    break;
                case ReminderKind.Night:
                    _lastNightShown = _clock.Now - TimeSpan.FromMinutes(_settings.NightRepeatMinutes) + snooze;
                    break;
                default:
                    var c = Interval(kind) - snooze;
                    _counters[kind] = c < TimeSpan.Zero ? TimeSpan.Zero : c;
                    break;
            }
        }
    }

    /// <summary>Bir izleme turunu işler. Gösterilmesi gereken hatırlatma varsa döndürür.</summary>
    public ReminderRequest? Tick(ActivitySample activity)
    {
        List<Action> events = [];
        ReminderRequest? result;
        lock (_gate)
        {
            result = TickCore(activity, events);
        }
        // Olayları kilit dışında yayınla (abonelerin motoru tekrar çağırması kilitlenmeye yol açmasın).
        foreach (var e in events) e();
        return result;
    }

    private ReminderRequest? TickCore(ActivitySample a, List<Action> events)
    {
        var now = _clock.Now;
        var delta = _lastTick is { } lt ? now - lt : TimeSpan.Zero;
        if (delta < TimeSpan.Zero) delta = TimeSpan.Zero; // saat geri alındıysa
        _lastTick = now;

        var threshold = TimeSpan.FromMinutes(_settings.BreakIdleThresholdMinutes);
        if (_manualBreakUntil is { } until && now >= until) _manualBreakUntil = null;

        var idleBreak = a.InputIdle >= threshold && !a.PassiveScreenUse;
        var sleptBreak = delta >= threshold; // uyku/hazırda bekletmeden dönüş
        var manualBreak = _manualBreakUntil is not null;

        if (idleBreak || sleptBreak || manualBreak)
        {
            if (!_onBreak)
            {
                var start = sleptBreak ? now - delta : idleBreak ? now - a.InputIdle : now;
                var source = sleptBreak ? BreakSource.Sleep : manualBreak ? BreakSource.Manual : BreakSource.Idle;
                events.AddRange(BeginBreak(start, source));
            }
            return null;
        }

        if (_onBreak)
        {
            _onBreak = false;
            _sessionStart = now;
        }
        else
        {
            foreach (var k in IntervalKinds) _counters[k] += delta;
        }

        // Susturulmuşken sayaçlar işlemeye devam eder: süre bitince en öncelikli hatırlatma gösterilir, diğerleri aralıklı gelir.
        if (!_settings.Enabled || _settings.IsMuted(now)) return null;

        var due = FindDue(now);
        if (due is null) return null;

        if (_settings.RespectDoNotDisturb && a.DoNotDisturb)
        {
            if (_deferredReported.Add(due.Value.Kind))
            {
                var k = due.Value.Kind;
                events.Add(() => ReminderDeferred?.Invoke(k));
            }
            return null;
        }

        if (now - _lastShownAt < TimeSpan.FromMinutes(_settings.MinGapBetweenRemindersMinutes)) return null;

        MarkShown(due.Value.Kind, due.Value.Tier, now);
        return new ReminderRequest(due.Value.Kind, now, now - (_sessionStart ?? now), due.Value.Tier);
    }

    private List<Action> BeginBreak(DateTime start, BreakSource source)
    {
        List<Action> events = [];
        if (!_onBreak)
        {
            if (_sessionStart is { } s)
            {
                var end = start < s ? s : start;
                events.Add(() => SessionEnded?.Invoke(s, end));
            }
            events.Add(() => BreakStarted?.Invoke(start, source));
        }
        _onBreak = true;
        _sessionStart = null;
        _counters[ReminderKind.Eye] = TimeSpan.Zero;
        _counters[ReminderKind.Posture] = TimeSpan.Zero;
        _counters[ReminderKind.Break] = TimeSpan.Zero;
        _tiersShown.Clear();
        _longUseSnoozedUntil = null;
        _deferredReported.Clear();
        return events;
    }

    private (ReminderKind Kind, double Tier)? FindDue(DateTime now)
    {
        // Öncelik: uzun kullanım > mola > gece > göz > duruş > su
        if (_settings.LongUseEnabled && _sessionStart is { } s && (_longUseSnoozedUntil is null || now >= _longUseSnoozedUntil))
        {
            var use = now - s;
            var reached = _settings.LongUseTiersHours.Where(h => use >= TimeSpan.FromHours(h)).ToList();
            if (reached.Count > 0 && !_tiersShown.Contains(reached[^1]))
                return (ReminderKind.LongUse, reached[^1]);
        }

        if (IsDue(ReminderKind.Break)) return (ReminderKind.Break, 0);

        if (_settings.NightEnabled && IsNight(TimeOnly.FromDateTime(now)) &&
            (_lastNightShown is null || now - _lastNightShown >= TimeSpan.FromMinutes(_settings.NightRepeatMinutes)))
            return (ReminderKind.Night, 0);

        if (IsDue(ReminderKind.Eye)) return (ReminderKind.Eye, 0);
        if (IsDue(ReminderKind.Posture)) return (ReminderKind.Posture, 0);
        if (IsDue(ReminderKind.Water)) return (ReminderKind.Water, 0);
        return null;
    }

    private void MarkShown(ReminderKind kind, double tier, DateTime now)
    {
        _lastShownAt = now;
        _deferredReported.Remove(kind);
        switch (kind)
        {
            case ReminderKind.LongUse:
                // Bu ve altındaki tüm kademeler gösterilmiş sayılır.
                foreach (var h in _settings.LongUseTiersHours.Where(h => h <= tier)) _tiersShown.Add(h);
                _longUseSnoozedUntil = null;
                break;
            case ReminderKind.Night:
                _lastNightShown = now;
                break;
            case ReminderKind.Break:
                // Mola hatırlatması göz ve duruş hatırlatmasını da kapsar.
                _counters[ReminderKind.Break] = TimeSpan.Zero;
                _counters[ReminderKind.Eye] = TimeSpan.Zero;
                _counters[ReminderKind.Posture] = TimeSpan.Zero;
                break;
            default:
                _counters[kind] = TimeSpan.Zero;
                break;
        }
    }

    private bool IsDue(ReminderKind kind) => IsEnabled(kind) && _counters[kind] >= Interval(kind);

    private bool IsEnabled(ReminderKind kind) => kind switch
    {
        ReminderKind.Eye => _settings.EyeEnabled,
        ReminderKind.Posture => _settings.PostureEnabled,
        ReminderKind.Break => _settings.BreakEnabled,
        ReminderKind.Water => _settings.WaterEnabled,
        ReminderKind.LongUse => _settings.LongUseEnabled,
        ReminderKind.Night => _settings.NightEnabled,
        _ => false,
    };

    private TimeSpan Interval(ReminderKind kind) => TimeSpan.FromMinutes(kind switch
    {
        ReminderKind.Eye => _settings.EyeIntervalMinutes,
        ReminderKind.Posture => _settings.PostureIntervalMinutes,
        ReminderKind.Break => _settings.BreakIntervalMinutes,
        ReminderKind.Water => _settings.WaterIntervalMinutes,
        _ => int.MaxValue / 2,
    });

    /// <summary>Gece aralığı gece yarısını geçebilir (ör. 23:30–05:00).</summary>
    public bool IsNight(TimeOnly t)
    {
        var (start, end) = (_settings.NightStart, _settings.NightEnd);
        return start <= end ? t >= start && t < end : t >= start || t < end;
    }
}
