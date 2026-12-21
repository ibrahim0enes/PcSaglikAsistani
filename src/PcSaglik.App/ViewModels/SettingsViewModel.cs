using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.App.Startup;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;
using PcSaglik.Data;
using PcSaglik.Platform.SystemIntegration;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace PcSaglik.App.ViewModels;

public sealed record ThemeOption(AppTheme Value, string Name);
public sealed record PowerActionOption(PowerAction Value, string Name, bool Available, string? Note);

/// <summary>"Son olaylar" listesindeki bir satır.</summary>
public sealed record PowerEventRow(string Time, string Event, string Detail, bool Test, Core.Models.StatusLevel Level);

/// <summary>Ayarlar: genel, gelişmiş sensörler, sağlıklı kullanım ve otomatik kapatma. Eşikler Aşama 4'te düzenlenebilir olacak.</summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly SettingsService _settings;
    private readonly AdvancedSensorsService _advanced;
    private readonly AutoShutdownService _autoShutdown;
    private readonly System.Windows.Threading.DispatcherTimer _statusTimer;

    public SettingsViewModel(SettingsService settings, AdvancedSensorsService advanced, AutoShutdownService autoShutdown)
    {
        _settings = settings;
        _advanced = advanced;
        _autoShutdown = autoShutdown;
        PowerActions = Enum.GetValues<PowerAction>().Select(a =>
        {
            var (ok, note) = autoShutdown.Power.Availability(a);
            return new PowerActionOption(a, ok ? PowerText.ActionName(a) : PowerText.ActionName(a) + " (kullanılamıyor)", ok, note);
        }).ToList();
        Load(settings.Current);
        UpdateAdvancedStatus();
        RefreshAutoShutdownLive();
        // Canlı durum satırı ve olay listesi için hafif zamanlayıcı (yalnızca bu sayfa açıkken).
        _statusTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _statusTimer.Tick += (_, _) => RefreshAutoShutdownLive();
        _statusTimer.Start();
    }

    public override void Dispose() => _statusTimer.Stop();

    public IReadOnlyList<ThemeOption> Themes { get; } =
        [new(AppTheme.System, "Sistem ayarını kullan"), new(AppTheme.Light, "Açık"), new(AppTheme.Dark, "Koyu")];

    /// <summary>Gece saatleri için yarım saatlik seçenekler.</summary>
    public IReadOnlyList<string> TimeOptions { get; } =
        Enumerable.Range(0, 48).Select(i => new TimeOnly(i / 2, i % 2 * 30).ToString("HH:mm")).ToList();

    public string AdvancedExplanation => AdvancedSensorsService.Explanation;
    public string DataFolder => AppPaths.DataDir;

    [ObservableProperty] public partial ThemeOption SelectedTheme { get; set; } = null!;
    [ObservableProperty] public partial bool StartWithWindows { get; set; }

    [ObservableProperty] public partial bool AdvancedEnabled { get; set; }
    [ObservableProperty] public partial string AdvancedStatus { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }

    [ObservableProperty] public partial bool ErgoEnabled { get; set; }
    [ObservableProperty] public partial bool EyeEnabled { get; set; }
    [ObservableProperty] public partial double EyeInterval { get; set; }
    [ObservableProperty] public partial bool PostureEnabled { get; set; }
    [ObservableProperty] public partial double PostureInterval { get; set; }
    [ObservableProperty] public partial bool BreakEnabled { get; set; }
    [ObservableProperty] public partial double BreakInterval { get; set; }
    [ObservableProperty] public partial double BreakDuration { get; set; }
    [ObservableProperty] public partial bool WaterEnabled { get; set; }
    [ObservableProperty] public partial double WaterInterval { get; set; }
    [ObservableProperty] public partial double IdleThreshold { get; set; }
    [ObservableProperty] public partial double Snooze { get; set; }
    [ObservableProperty] public partial bool LongUseEnabled { get; set; }
    [ObservableProperty] public partial string LongUseTiers { get; set; } = "";
    [ObservableProperty] public partial bool NightEnabled { get; set; }
    [ObservableProperty] public partial string NightStart { get; set; } = "";
    [ObservableProperty] public partial string NightEnd { get; set; } = "";
    [ObservableProperty] public partial bool RespectDnd { get; set; }

    // ---- Otomatik kapatma ----
    public IReadOnlyList<PowerActionOption> PowerActions { get; }
    [ObservableProperty] public partial bool AsEnabled { get; set; }
    [ObservableProperty] public partial bool AsTestMode { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ActionNote))] public partial PowerActionOption SelectedAction { get; set; } = null!;
    public string? ActionNote => SelectedAction?.Note;
    [ObservableProperty] public partial double AsIdle { get; set; }
    [ObservableProperty] public partial bool AsScheduleEnabled { get; set; }
    [ObservableProperty] public partial string AsWindowStart { get; set; } = "";
    [ObservableProperty] public partial string AsWindowEnd { get; set; } = "";
    [ObservableProperty] public partial double AsWindowIdle { get; set; }
    [ObservableProperty] public partial bool AsOnlyDuringWindow { get; set; }
    [ObservableProperty] public partial double AsCountdown { get; set; }
    [ObservableProperty] public partial double AsSnooze { get; set; }
    [ObservableProperty] public partial double AsCpuMax { get; set; }
    [ObservableProperty] public partial double AsDiskMax { get; set; }
    [ObservableProperty] public partial double AsNetMax { get; set; }
    [ObservableProperty] public partial double AsGpuMax { get; set; }
    [ObservableProperty] public partial bool AsBlockAudio { get; set; }
    [ObservableProperty] public partial bool AsBlockFullscreen { get; set; }
    [ObservableProperty] public partial bool AsBlockPowerRequests { get; set; }
    [ObservableProperty] public partial bool AsBlockUpdate { get; set; }
    [ObservableProperty] public partial string AsExceptionApps { get; set; } = "";
    [ObservableProperty] public partial string AsLiveStatus { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<string> AsLiveBlockers { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<PowerEventRow> AsEvents { get; set; } = [];
    [ObservableProperty] public partial bool AsHasNoEvents { get; set; }

    [ObservableProperty] public partial string? StatusMessage { get; set; }

    private void Load(AppSettings s)
    {
        SelectedTheme = Themes.First(t => t.Value == s.General.Theme);
        StartWithWindows = s.General.StartWithWindows;
        AdvancedEnabled = s.General.AdvancedSensors;
        var e = s.Ergonomics;
        ErgoEnabled = e.Enabled;
        EyeEnabled = e.EyeEnabled; EyeInterval = e.EyeIntervalMinutes;
        PostureEnabled = e.PostureEnabled; PostureInterval = e.PostureIntervalMinutes;
        BreakEnabled = e.BreakEnabled; BreakInterval = e.BreakIntervalMinutes; BreakDuration = e.BreakDurationMinutes;
        WaterEnabled = e.WaterEnabled; WaterInterval = e.WaterIntervalMinutes;
        IdleThreshold = e.BreakIdleThresholdMinutes;
        Snooze = e.SnoozeMinutes;
        LongUseEnabled = e.LongUseEnabled;
        LongUseTiers = string.Join(", ", e.LongUseTiersHours.Select(h => h.ToString("0.#", CultureInfo.InvariantCulture)));
        NightEnabled = e.NightEnabled;
        NightStart = e.NightStart.ToString("HH:mm");
        NightEnd = e.NightEnd.ToString("HH:mm");
        RespectDnd = e.RespectDoNotDisturb;

        var a = s.AutoShutdown;
        AsEnabled = a.Enabled;
        AsTestMode = a.TestMode;
        SelectedAction = PowerActions.First(o => o.Value == a.Action);
        AsIdle = a.IdleMinutes;
        AsScheduleEnabled = a.ScheduleEnabled;
        AsWindowStart = a.WindowStart.ToString("HH:mm");
        AsWindowEnd = a.WindowEnd.ToString("HH:mm");
        AsWindowIdle = a.WindowIdleMinutes;
        AsOnlyDuringWindow = a.OnlyDuringWindow;
        AsCountdown = a.CountdownSeconds;
        AsSnooze = a.SnoozeMinutes;
        AsCpuMax = a.CpuMaxPercent;
        AsDiskMax = a.DiskMaxMBps;
        AsNetMax = a.NetMaxKBps;
        AsGpuMax = a.GpuMaxPercent;
        AsBlockAudio = a.BlockOnAudio;
        AsBlockFullscreen = a.BlockOnFullscreen;
        AsBlockPowerRequests = a.BlockOnPowerRequests;
        AsBlockUpdate = a.BlockOnWindowsUpdate;
        AsExceptionApps = string.Join(", ", a.ExceptionApps);
    }

    private void RefreshAutoShutdownLive()
    {
        var st = _autoShutdown.Status;
        AsLiveStatus = _settings.Current.AutoShutdown.Enabled ? st.Text : "Kapalı";
        AsLiveBlockers = st.Blockers.Count > 1 ? st.Blockers : [];
        var rows = _autoShutdown.RecentEvents(12).Select(ev => new PowerEventRow(
            ev.At.ToString(ev.At.Date == DateTime.Today ? "HH:mm:ss" : "dd.MM HH:mm"),
            PowerText.EventName(ev.Kind) + (ev.Action is { } act ? $" • {PowerText.ActionName(act)}" : ""),
            ev.Reason ?? "",
            ev.TestMode,
            ev.Kind switch
            {
                PowerEventKind.Executed => Core.Models.StatusLevel.Critical,
                PowerEventKind.Failed or PowerEventKind.Blocked or PowerEventKind.CountdownStarted => Core.Models.StatusLevel.Warning,
                PowerEventKind.Simulated => Core.Models.StatusLevel.Good,
                _ => Core.Models.StatusLevel.Unknown,
            })).ToList();
        // Liste değişmediyse yeniden bağlama (kaydırma konumu korunur).
        if (rows.Count != AsEvents.Count || !rows.SequenceEqual(AsEvents)) AsEvents = rows;
        AsHasNoEvents = rows.Count == 0;
    }

    [RelayCommand]
    private void TestAutoShutdown()
    {
        StatusMessage = _autoShutdown.StartTest()
            ? "Deneme başladı: uyarı penceresi açıldı. Hiçbir şey gerçekten kapatılmayacak."
            : "Zaten bir geri sayım sürüyor.";
        RefreshAutoShutdownLive();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var cur = _settings.Current.AutoShutdown;
        if (AsEnabled && !SelectedAction.Available)
        {
            StatusMessage = $"Kaydedilmedi: {SelectedAction.Note}";
            return;
        }
        // Test modundan gerçek moda geçiş açık onay ister.
        var goingLive = AsEnabled && !AsTestMode && (!cur.Enabled || cur.TestMode || cur.Action != SelectedAction.Value);
        if (goingLive)
        {
            var confirm = await new WpfUiMessageBox
            {
                Title = "Otomatik kapatma gerçek modda",
                Content = $"Test modu kapatılıyor. Koşullar sağlandığında ({(int)AsIdle} dk boşta, sistem sakin, engel yok) " +
                          $"{(int)AsCountdown} sn'lik uyarıdan sonra bilgisayara gerçekten '{PowerText.ActionName(SelectedAction.Value)}' uygulanacak.\n\n" +
                          "İşlem asla zorlanmaz; uyarı penceresinden iptal edebilir veya erteleyebilirsiniz. Devam edilsin mi?",
                PrimaryButtonText = "Evet, gerçek modda çalışsın",
                CloseButtonText = "Vazgeç",
                MaxWidth = 560,
            }.ShowDialogAsync();
            if (confirm != WpfUiMessageBoxResult.Primary)
            {
                AsTestMode = true;
                StatusMessage = "Kaydedilmedi: test modu açık bırakıldı.";
                return;
            }
        }

        var tiers = LongUseTiers.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => double.TryParse(x.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : -1)
            .Where(v => v > 0).ToList();

        _settings.Update(s =>
        {
            s.General.Theme = SelectedTheme.Value;
            s.General.StartWithWindows = StartWithWindows;
            var e = s.Ergonomics;
            e.Enabled = ErgoEnabled;
            e.EyeEnabled = EyeEnabled; e.EyeIntervalMinutes = (int)EyeInterval;
            e.PostureEnabled = PostureEnabled; e.PostureIntervalMinutes = (int)PostureInterval;
            e.BreakEnabled = BreakEnabled; e.BreakIntervalMinutes = (int)BreakInterval; e.BreakDurationMinutes = (int)BreakDuration;
            e.WaterEnabled = WaterEnabled; e.WaterIntervalMinutes = (int)WaterInterval;
            e.BreakIdleThresholdMinutes = (int)IdleThreshold;
            e.SnoozeMinutes = (int)Snooze;
            e.LongUseEnabled = LongUseEnabled;
            if (tiers.Count > 0) e.LongUseTiersHours = tiers;
            e.NightEnabled = NightEnabled;
            if (TimeOnly.TryParse(NightStart, out var ns)) e.NightStart = ns;
            if (TimeOnly.TryParse(NightEnd, out var ne)) e.NightEnd = ne;
            e.RespectDoNotDisturb = RespectDnd;

            var a = s.AutoShutdown;
            a.Enabled = AsEnabled;
            a.TestMode = AsTestMode;
            a.Action = SelectedAction.Value;
            a.IdleMinutes = (int)AsIdle;
            a.ScheduleEnabled = AsScheduleEnabled;
            if (TimeOnly.TryParse(AsWindowStart, out var ws)) a.WindowStart = ws;
            if (TimeOnly.TryParse(AsWindowEnd, out var we)) a.WindowEnd = we;
            a.WindowIdleMinutes = (int)AsWindowIdle;
            a.OnlyDuringWindow = AsOnlyDuringWindow;
            a.CountdownSeconds = (int)AsCountdown;
            a.SnoozeMinutes = (int)AsSnooze;
            a.CpuMaxPercent = AsCpuMax;
            a.DiskMaxMBps = AsDiskMax;
            a.NetMaxKBps = AsNetMax;
            a.GpuMaxPercent = AsGpuMax;
            a.BlockOnAudio = AsBlockAudio;
            a.BlockOnFullscreen = AsBlockFullscreen;
            a.BlockOnPowerRequests = AsBlockPowerRequests;
            a.BlockOnWindowsUpdate = AsBlockUpdate;
            a.ExceptionApps = AsExceptionApps.Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).ToList();
        });
        Load(_settings.Current); // normalleştirilmiş değerleri göster
        StatusMessage = $"Ayarlar kaydedildi ({DateTime.Now:HH:mm:ss}).";
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        var defaults = new AppSettings().Normalize();
        // Gelişmiş sensör durumu sistemdeki görevle bağlantılı olduğu için burada değiştirilmez.
        defaults.General.AdvancedSensors = _settings.Current.General.AdvancedSensors;
        defaults.AutoShutdown.PausedUntil = _settings.Current.AutoShutdown.PausedUntil;
        Load(defaults);
        AdvancedEnabled = _settings.Current.General.AdvancedSensors;
        StatusMessage = "Varsayılan değerler yüklendi. Uygulamak için Kaydet'e basın.";
    }

    [RelayCommand]
    private async Task ToggleAdvancedAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var enable = !_settings.Current.General.AdvancedSensors;
            if (enable)
            {
                var confirm = await new WpfUiMessageBox
                {
                    Title = "Gelişmiş sensörler",
                    Content = AdvancedSensorsService.Explanation,
                    PrimaryButtonText = "Devam et (yönetici onayı istenecek)",
                    CloseButtonText = "Vazgeç",
                    MaxWidth = 560,
                }.ShowDialogAsync();
                if (confirm != WpfUiMessageBoxResult.Primary) return;

                var (ok, message) = await _advanced.EnableAsync();
                StatusMessage = message;
                if (ok)
                {
                    var restart = await new WpfUiMessageBox
                    {
                        Title = "Yeniden başlatma",
                        Content = "Sensörlerin okunabilmesi için uygulamanın yönetici olarak yeniden başlaması gerekiyor. Şimdi yeniden başlatılsın mı?",
                        PrimaryButtonText = "Şimdi yeniden başlat",
                        CloseButtonText = "Sonra",
                    }.ShowDialogAsync();
                    if (restart == WpfUiMessageBoxResult.Primary) App.RestartElevated();
                }
            }
            else
            {
                var (ok, message) = await _advanced.DisableAsync();
                StatusMessage = message;
            }
        }
        finally
        {
            AdvancedEnabled = _settings.Current.General.AdvancedSensors;
            UpdateAdvancedStatus();
            IsBusy = false;
        }
    }

    private void UpdateAdvancedStatus()
    {
        var elevated = Elevation.IsElevated;
        var pawn = _advanced.IsPawnIoInstalled;
        AdvancedStatus = (AdvancedEnabled, elevated, pawn) switch
        {
            (true, true, true) => "Etkin: uygulama yönetici olarak çalışıyor, PawnIO sürücüsü kurulu.",
            (true, true, false) => "Yönetici modu etkin, ancak CPU sıcaklığı için PawnIO sürücüsü kurulu değil. README'deki 'Gelişmiş sensörler' bölümüne bakın.",
            (true, false, _) => "Açık, ancak bu oturumda uygulama yönetici olarak çalışmıyor. Uygulamayı yeniden başlatın.",
            (false, true, _) => "Kapalı. (Uygulama şu an yönetici olarak çalışıyor; bir sonraki açılışta normal izinle başlayacak.)",
            _ => "Kapalı: uygulama yönetici izni olmadan çalışıyor.",
        };
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true }); }
        catch { /* yoksay */ }
    }
}
