using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Models;
using PcSaglik.Data;

namespace PcSaglik.App.ViewModels;

public sealed record UpcomingReminder(string Name, string When, bool Enabled);
public sealed record OutcomeStat(string Name, int Count);

/// <summary>Kullanım &amp; Sağlık: kesintisiz kullanım, molalar, sıradaki hatırlatmalar ve bugünkü hatırlatma istatistikleri.</summary>
public sealed partial class ErgonomicsViewModel : LivePageViewModel
{
    private readonly ErgonomicsEngine _engine;
    private readonly ReminderCoordinator _reminders;
    private readonly HistoryRepository? _history;
    private readonly SettingsService _settings;
    private readonly Action<string> _navigate;
    private DateTime _statsLoaded = DateTime.MinValue;

    public ErgonomicsViewModel(MonitoringService monitor, ErgonomicsEngine engine, ReminderCoordinator reminders,
        HistoryRepository? history, SettingsService settings, Action<string> navigate) : base(monitor, secondTicker: true)
    {
        _engine = engine;
        _reminders = reminders;
        _history = history;
        _settings = settings;
        _navigate = navigate;
        Refresh();
        OnSecond();
    }

    public string Disclaimer => ReminderContent.MedicalDisclaimer;

    [ObservableProperty] public partial string ContinuousUse { get; set; } = "";
    [ObservableProperty] public partial string ScreenTimeToday { get; set; } = "";
    [ObservableProperty] public partial string BreaksToday { get; set; } = "";
    [ObservableProperty] public partial string LongestSession { get; set; } = "";
    [ObservableProperty] public partial string? DoNotDisturb { get; set; }
    [ObservableProperty] public partial IReadOnlyList<UpcomingReminder> Upcoming { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<OutcomeStat> Stats { get; set; } = [];

    protected override void Refresh()
    {
        DoNotDisturb = Monitor.Latest?.Activity is { DoNotDisturb: true } a
            ? $"Şu an rahatsız etmeme modundasın ({a.DoNotDisturbReason}). Hatırlatmalar bekletiliyor."
            : null;

        if (DateTime.Now - _statsLoaded > TimeSpan.FromSeconds(30) && _history is not null)
        {
            _statsLoaded = DateTime.Now;
            try
            {
                var d = _history.CountReminderOutcomesSince(DateTime.Today);
                int C(ReminderOutcome o) => d.TryGetValue(o, out var n) ? n : 0;
                Stats =
                [
                    new("Gösterilen", C(ReminderOutcome.Shown)),
                    new("Uygulanan", C(ReminderOutcome.Done)),
                    new("Ertelenen", C(ReminderOutcome.Snoozed)),
                    new("Atlanan", C(ReminderOutcome.Skipped) + C(ReminderOutcome.Ignored)),
                    new("Tam ekran/toplantı nedeniyle bekletilen", C(ReminderOutcome.Deferred)),
                ];
            }
            catch { /* istatistik okunamazsa eski değer kalsın */ }
        }
    }

    protected override void OnSecond()
    {
        var onBreak = _engine.IsOnBreak;
        ContinuousUse = onBreak ? "Moladasın" : Format.Clock(_engine.ContinuousUse);
        ScreenTimeToday = Format.Duration(Monitor.ScreenTimeToday);
        BreaksToday = Monitor.BreaksToday.ToString();
        var longest = Monitor.LongestSessionToday > _engine.ContinuousUse ? Monitor.LongestSessionToday : _engine.ContinuousUse;
        LongestSession = Format.Duration(longest);

        var e = _settings.Current.Ergonomics;
        string When(ReminderKind k) => !e.Enabled ? "Kapalı" : _engine.TimeUntil(k) is { } t
            ? onBreak ? "Moladan sonra" : $"{Math.Max(1, (int)Math.Ceiling(t.TotalMinutes))} dk sonra"
            : "Kapalı";
        Upcoming =
        [
            new("Göz molası (20-20-20)", When(ReminderKind.Eye), e.EyeEnabled),
            new("Duruş kontrolü", When(ReminderKind.Posture), e.PostureEnabled),
            new("Mola", When(ReminderKind.Break), e.BreakEnabled),
            new("Su içme", When(ReminderKind.Water), e.WaterEnabled),
            new("Uzun kullanım uyarıları", e.LongUseEnabled ? string.Join(" / ", e.LongUseTiersHours.Select(h => $"{h:0.#} sa")) : "Kapalı", e.LongUseEnabled),
            new("Gece uyarısı", e.NightEnabled ? $"{e.NightStart:HH\\:mm} – {e.NightEnd:HH\\:mm}" : "Kapalı", e.NightEnabled),
        ];
    }

    [RelayCommand] private void StartBreak() => _reminders.StartBreak();
    [RelayCommand] private void OpenSettings() => _navigate("settings");
}
