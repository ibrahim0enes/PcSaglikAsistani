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
using PcSaglik.Core.Localization;

namespace PcSaglik.App.ViewModels;

public sealed record ThemeOption(AppTheme Value, string Name);
public sealed record LanguageOption(string Code, string Name);
public sealed record PowerActionOption(PowerAction Value, string Name, bool Available, string? Note);

/// <summary>"Son olaylar" listesindeki bir satır.</summary>
public sealed record PowerEventRow(string Time, string Event, string Detail, bool Test, Core.Models.StatusLevel Level);

/// <summary>
/// Ayarlar: genel, gelişmiş sensörler, sağlıklı kullanım, otomatik kapatma, kullanım raporları (kategoriler, hedef/sınırlar,
/// haftalık özet), durum eşikleri, bakım önerisi eşikleri ve izleme. Tüm eşik ve süreler buradan değiştirilebilir.
/// </summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly SettingsService _settings;
    private readonly AdvancedSensorsService _advanced;
    private readonly AutoShutdownService _autoShutdown;
    private readonly UsageService _usage;
    private readonly System.Windows.Threading.DispatcherTimer _statusTimer;

    public SettingsViewModel(SettingsService settings, AdvancedSensorsService advanced, AutoShutdownService autoShutdown, UsageService usage)
    {
        _usage = usage;
        _settings = settings;
        _advanced = advanced;
        _autoShutdown = autoShutdown;
        PowerActions = Enum.GetValues<PowerAction>().Select(a =>
        {
            var (ok, note) = autoShutdown.Power.Availability(a);
            return new PowerActionOption(a, ok ? PowerText.ActionName(a) : PowerText.ActionName(a) + L.T(" (kullanılamıyor)"), ok, note);
        }).ToList();
        Load(settings.Current);
        UpdateAdvancedStatus();
        _ = RefreshStartupCaptionAsync();
        RefreshAutoShutdownLive();
        // Canlı durum satırı ve olay listesi için hafif zamanlayıcı (yalnızca bu sayfa açıkken).
        _statusTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _statusTimer.Tick += (_, _) => RefreshAutoShutdownLive();
        _statusTimer.Start();
    }

    public override void Dispose() => _statusTimer.Stop();

    public IReadOnlyList<ThemeOption> Themes { get; } =
        [new(AppTheme.System, L.T("Sistem ayarını kullan")), new(AppTheme.Light, L.T("Açık")), new(AppTheme.Dark, L.T("Koyu"))];

    /// <summary>Diller kendi adlarıyla listelenir; böylece yanlış dil seçilse bile geri dönülebilir.</summary>
    public IReadOnlyList<LanguageOption> LanguageOptions { get; } =
        [new(L.Auto, L.T("Windows dilini kullan")), .. L.Languages.Select(l => new LanguageOption(l.Code, l.NativeName))];

    /// <summary>Gece saatleri için yarım saatlik seçenekler.</summary>
    public IReadOnlyList<string> TimeOptions { get; } =
        Enumerable.Range(0, 48).Select(i => new TimeOnly(i / 2, i % 2 * 30).ToString("HH:mm")).ToList();

    public string AdvancedExplanation => AdvancedSensorsService.Explanation;
    /// <summary>Microsoft Store sürümünde gelişmiş sensörler (yönetici görevi) kullanılamaz.</summary>
    public bool AdvancedAvailable => !Packaging.IsPackaged;

    private static string DefaultStartupCaption => L.T("Oturum açıldığında sistem tepsisinde sessizce başlar");
    [ObservableProperty] public partial string StartupCaption { get; set; } = DefaultStartupCaption;

    private async Task RefreshStartupCaptionAsync()
    {
        var note = await Packaging.GetStartupNoteAsync();
        StartupCaption = note ?? DefaultStartupCaption;
    }
    public string DataFolder => AppPaths.DataDir;

    [ObservableProperty] public partial ThemeOption SelectedTheme { get; set; } = null!;
    [ObservableProperty] public partial LanguageOption SelectedLanguage { get; set; } = null!;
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

    // ---- Kritik uyarılar ----
    [ObservableProperty] public partial bool AlOverheat { get; set; }
    [ObservableProperty] public partial bool AlDiskHealth { get; set; }
    [ObservableProperty] public partial bool AlDiskFull { get; set; }

    // ---- Hakkında ----
    public string VersionText => L.F($"Sürüm {AppVersion}");
    private static string AppVersion => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "?";
    /// <summary>Microsoft Store sürümünü Store günceller; GitHub sayfası orada yanıltıcı olur.</summary>
    public bool CanCheckVersion => !Packaging.IsPackaged;

    [RelayCommand]
    private void CheckVersion() => OpenWeb(WebLink.Releases);

    private void OpenWeb(string url)
    {
        if (!WebLink.Open(url)) StatusMessage = L.F($"Tarayıcı açılamadı. Adres: {url}");
    }

    // ---- PawnIO rehberi ----
    /// <summary>Gelişmiş sensörler açık ama işlemci sıcaklığını okuyacak sürücü yok: kurulum adımları gösterilir.</summary>
    [ObservableProperty] public partial bool ShowPawnIoGuide { get; set; }

    [RelayCommand]
    private void OpenPawnIo() => OpenWeb(WebLink.PawnIo);

    [RelayCommand]
    private async Task RecheckPawnIoAsync()
    {
        UpdateAdvancedStatus();
        if (!_advanced.IsPawnIoInstalled)
        {
            StatusMessage = L.T("PawnIO henüz kurulu görünmüyor. Kurulumu tamamladıktan sonra yeniden dene.");
            return;
        }
        StatusMessage = L.T("PawnIO bulundu. İşlemci sıcaklığı uygulama yeniden başlayınca okunur.");
        var restart = await new WpfUiMessageBox
        {
            Title = L.T("Yeniden başlatma"),
            Content = L.T("PawnIO bulundu. İşlemci sıcaklığının okunması için uygulama yeniden başlatılsın mı?"),
            PrimaryButtonText = L.T("Şimdi yeniden başlat"),
            CloseButtonText = L.T("Sonra"),
        }.ShowDialogAsync();
        if (restart == WpfUiMessageBoxResult.Primary) App.RestartElevated();
    }

    // ---- Ayar yedeği ----
    private static string BackupFilter => L.T("Ayar yedeği") + " (*.json)|*.json";

    [RelayCommand]
    private void ExportSettings()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = FormattableString.Invariant($"pc-saglik-ayarlar-{DateTime.Now:yyyy-MM-dd}.json"),
            Filter = BackupFilter,
            DefaultExt = ".json",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, SettingsBackup.Create(_settings.Current, AppVersion, DateTime.Now));
            StatusMessage = L.F($"Kayıtlı ayarlar yedeklendi: {dialog.FileName}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = L.T("Dosya yazılamadı: ") + ex.Message;
        }
    }

    [RelayCommand]
    private async Task ImportSettingsAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = BackupFilter };
        if (dialog.ShowDialog() != true) return;
        BackupResult backup;
        try
        {
            backup = new FileInfo(dialog.FileName).Length > SettingsBackup.MaxFileBytes
                ? new(null, L.T("Bu dosya bir PC Sağlık Asistanı ayar yedeği değil."))
                : SettingsBackup.Read(await File.ReadAllTextAsync(dialog.FileName), _settings.Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = L.T("Dosya okunamadı: ") + ex.Message;
            return;
        }
        if (backup.Settings is not { } restored)
        {
            StatusMessage = backup.Error;
            return;
        }

        var confirm = await new WpfUiMessageBox
        {
            Title = L.T("Ayarlar geri yüklensin mi?"),
            Content = L.F($"{backup.CreatedAt:dd.MM.yyyy HH:mm} tarihli yedekteki ayarlar şimdiki ayarlarının yerine geçecek. Kullanım geçmişin ve gelişmiş sensör ayarın değişmez.") +
                      (backup.ShutdownSetToTest ? "\n\n" + L.T("Güvenlik için otomatik kapatma test modunda açılacak; gerçek modu istersen kendin açarsın.") : ""),
            PrimaryButtonText = L.T("Geri yükle"),
            CloseButtonText = L.T("Vazgeç"),
            MaxWidth = 560,
        }.ShowDialogAsync();
        if (confirm != WpfUiMessageBoxResult.Primary) return;
        try { _settings.Replace(restored); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = L.T("Geri yüklenemedi, ayarların değişmedi: ") + ex.Message;
            return;
        }
        Load(_settings.Current);
        StatusMessage = L.T("Ayarlar yedekten geri yüklendi.");
    }

    // ---- Kullanım raporları ----
    public IReadOnlyList<DayOption> Days => DayOption.All;
    public IReadOnlyList<string> Hours { get; } = Enumerable.Range(0, 24).Select(h => $"{h:00}:00").ToList();
    [ObservableProperty] public partial bool UsTracking { get; set; }
    [ObservableProperty] public partial bool UsLimitNotify { get; set; }
    [ObservableProperty] public partial bool UsGoalNotify { get; set; }
    [ObservableProperty] public partial bool UsWeekly { get; set; }
    [ObservableProperty] public partial DayOption UsWeeklyDay { get; set; } = DayOption.All[0];
    [ObservableProperty] public partial string UsWeeklyHour { get; set; } = "10:00";
    [ObservableProperty] public partial System.Collections.ObjectModel.ObservableCollection<CategoryEditViewModel> Categories { get; set; } = [];
    [ObservableProperty] public partial System.Collections.ObjectModel.ObservableCollection<NumberSetting> UsageRows { get; set; } = [];

    // ---- Eşikler, bakım, izleme ----
    [ObservableProperty] public partial System.Collections.ObjectModel.ObservableCollection<NumberSetting> ThresholdRows { get; set; } = [];
    [ObservableProperty] public partial System.Collections.ObjectModel.ObservableCollection<NumberSetting> MaintenanceRows { get; set; } = [];
    [ObservableProperty] public partial System.Collections.ObjectModel.ObservableCollection<NumberSetting> MonitoringRows { get; set; } = [];
    [ObservableProperty] public partial System.Collections.ObjectModel.ObservableCollection<NumberSetting> JobRows { get; set; } = [];
    [ObservableProperty] public partial bool JwMorningSummary { get; set; }

    [RelayCommand]
    private void AddCategory()
    {
        if (Categories.Count >= 12) { StatusMessage = L.T("En fazla 12 kategori tanımlanabilir."); return; }
        var used = Categories.Select(c => c.Color.Hex).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var color = UsageSettings.Palette.FirstOrDefault(h => !used.Contains(h)) ?? UsageSettings.Palette[0];
        var cat = new UsageCategory { Id = "c" + Guid.NewGuid().ToString("N")[..8], Name = L.T("Yeni kategori"), Color = color };
        // "Diğer" her zaman sonda kalır.
        Categories.Insert(Math.Max(0, Categories.Count - 1), new CategoryEditViewModel(cat, RemoveCategory));
    }

    private void RemoveCategory(CategoryEditViewModel c)
    {
        if (!c.CanRemove) return;
        Categories.Remove(c);
        StatusMessage = L.F($"'{c.Name}' kaldırılacak; bu kategorideki uygulamalar 'Diğer'e geçer. Uygulamak için Kaydet'e basın.");
    }

    [RelayCommand]
    private async Task DeleteUsageHistoryAsync()
    {
        var confirm = await new WpfUiMessageBox
        {
            Title = L.T("Uygulama kullanım geçmişi silinsin mi?"),
            Content = L.T("Hangi uygulamada ne kadar zaman geçirdiğine dair tüm kayıtlar kalıcı olarak silinir. Ekran süresi toplamları, " +
                      "molalar, ölçümler ve ayarların (kategori eşleştirmeleri dahil) korunur. Bu işlem geri alınamaz."),
            PrimaryButtonText = L.T("Kalıcı olarak sil"),
            CloseButtonText = L.T("Vazgeç"),
            MaxWidth = 560,
        }.ShowDialogAsync();
        if (confirm != WpfUiMessageBoxResult.Primary) return;
        _usage.DeleteHistory();
        StatusMessage = L.T("Uygulama kullanım geçmişi silindi.");
    }

    private void Load(AppSettings s)
    {
        SelectedTheme = Themes.First(t => t.Value == s.General.Theme);
        SelectedLanguage = LanguageOptions.FirstOrDefault(l => l.Code == s.General.Language) ?? LanguageOptions[0];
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

        var u = s.Usage;
        UsTracking = u.TrackingEnabled;
        UsLimitNotify = u.LimitNotifications;
        UsGoalNotify = u.GoalNotifications;
        UsWeekly = u.WeeklySummaryEnabled;
        UsWeeklyDay = DayOption.All.First(d => d.Value == u.WeeklySummaryDay);
        UsWeeklyHour = $"{u.WeeklySummaryHour:00}:00";
        Categories = new(u.Categories.Select(c => new CategoryEditViewModel(c, RemoveCategory)));
        UsageRows = SettingRowFactory.Usage(u);
        ThresholdRows = SettingRowFactory.Thresholds(s.Thresholds);
        MaintenanceRows = SettingRowFactory.Maintenance(s.Maintenance);
        MonitoringRows = SettingRowFactory.Monitoring(s.Monitoring);
        JobRows = SettingRowFactory.JobWatch(s.JobWatch);
        JwMorningSummary = s.JobWatch.MorningSummary;
        AlOverheat = s.Alerts.Overheat;
        AlDiskHealth = s.Alerts.DiskHealth;
        AlDiskFull = s.Alerts.DiskFull;
    }

    private void RefreshAutoShutdownLive()
    {
        var st = _autoShutdown.Status;
        AsLiveStatus = _settings.Current.AutoShutdown.Enabled ? st.Text : L.T("Kapalı");
        AsLiveBlockers = st.Blockers.Count > 1 ? st.Blockers : [];
        var rows = _autoShutdown.RecentEvents(12).Select(ev => new PowerEventRow(
            ev.At.ToString(ev.At.Date == DateTime.Today ? "HH:mm:ss" : L.T("dd.MM HH:mm")),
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
            ? L.T("Deneme başladı: uyarı penceresi açıldı. Hiçbir şey gerçekten kapatılmayacak.")
            : L.T("Zaten bir geri sayım sürüyor.");
        RefreshAutoShutdownLive();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var cur = _settings.Current.AutoShutdown;
        if (AsEnabled && !SelectedAction.Available)
        {
            StatusMessage = L.F($"Kaydedilmedi: {SelectedAction.Note}");
            return;
        }
        // Test modundan gerçek moda geçiş açık onay ister.
        var goingLive = AsEnabled && !AsTestMode && (!cur.Enabled || cur.TestMode || cur.Action != SelectedAction.Value);
        if (goingLive)
        {
            var confirm = await new WpfUiMessageBox
            {
                Title = L.T("Otomatik kapatma gerçek modda"),
                Content = L.F($"Test modu kapatılıyor. Koşullar sağlandığında ({(int)AsIdle} dk boşta, sistem sakin, engel yok) " +
                          $"{(int)AsCountdown} sn'lik uyarıdan sonra bilgisayara gerçekten '{PowerText.ActionName(SelectedAction.Value)}' uygulanacak.\n\n" +
                          $"İşlem asla zorlanmaz; uyarı penceresinden iptal edebilir veya erteleyebilirsiniz. Devam edilsin mi?"),
                PrimaryButtonText = L.T("Evet, gerçek modda çalışsın"),
                CloseButtonText = L.T("Vazgeç"),
                MaxWidth = 560,
            }.ShowDialogAsync();
            if (confirm != WpfUiMessageBoxResult.Primary)
            {
                AsTestMode = true;
                StatusMessage = L.T("Kaydedilmedi: test modu açık bırakıldı.");
                return;
            }
        }

        var tiers = LongUseTiers.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(x => double.TryParse(x.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : -1)
            .Where(v => v > 0).ToList();

        _settings.Update(s =>
        {
            s.General.Theme = SelectedTheme.Value;
            s.General.Language = SelectedLanguage.Code;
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

            var u = s.Usage;
            u.TrackingEnabled = UsTracking;
            u.LimitNotifications = UsLimitNotify;
            u.GoalNotifications = UsGoalNotify;
            u.WeeklySummaryEnabled = UsWeekly;
            u.WeeklySummaryDay = UsWeeklyDay.Value;
            if (int.TryParse(UsWeeklyHour.Split(':')[0], out var hour)) u.WeeklySummaryHour = hour;
            u.Categories = Categories.Select(c => c.ToModel()).ToList();
            SettingRowFactory.Apply(UsageRows, u);
            SettingRowFactory.Apply(ThresholdRows, s.Thresholds);
            SettingRowFactory.Apply(MaintenanceRows, s.Maintenance);
            SettingRowFactory.Apply(MonitoringRows, s.Monitoring);
            SettingRowFactory.Apply(JobRows, s.JobWatch);
            s.JobWatch.MorningSummary = JwMorningSummary;
            s.Alerts.Overheat = AlOverheat;
            s.Alerts.DiskHealth = AlDiskHealth;
            s.Alerts.DiskFull = AlDiskFull;
        });
        Load(_settings.Current); // normalleştirilmiş değerleri göster
        StatusMessage = L.F($"Ayarlar kaydedildi ({DateTime.Now:HH:mm:ss}).");
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        var defaults = new AppSettings().Normalize();
        // Gelişmiş sensör durumu sistemdeki görevle bağlantılı olduğu için burada değiştirilmez.
        defaults.General.AdvancedSensors = _settings.Current.General.AdvancedSensors;
        defaults.AutoShutdown.PausedUntil = _settings.Current.AutoShutdown.PausedUntil;
        // Uygulama → kategori eşleştirmeleri kullanıcının emeğidir; varsayılanlara dönüşte korunur.
        defaults.Usage.AppCategories = new(_settings.Current.Usage.AppCategories);
        Load(defaults);
        AdvancedEnabled = _settings.Current.General.AdvancedSensors;
        StatusMessage = L.T("Varsayılan değerler yüklendi. Uygulamak için Kaydet'e basın.");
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
                    Title = L.T("Gelişmiş sensörler"),
                    Content = AdvancedSensorsService.Explanation,
                    PrimaryButtonText = L.T("Devam et (yönetici onayı istenecek)"),
                    CloseButtonText = L.T("Vazgeç"),
                    MaxWidth = 560,
                }.ShowDialogAsync();
                if (confirm != WpfUiMessageBoxResult.Primary) return;

                var (ok, message) = await _advanced.EnableAsync();
                StatusMessage = message;
                if (ok)
                {
                    var restart = await new WpfUiMessageBox
                    {
                        Title = L.T("Yeniden başlatma"),
                        Content = L.T("Sensörlerin okunabilmesi için uygulamanın yönetici olarak yeniden başlaması gerekiyor. Şimdi yeniden başlatılsın mı?"),
                        PrimaryButtonText = L.T("Şimdi yeniden başlat"),
                        CloseButtonText = L.T("Sonra"),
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
        if (!AdvancedAvailable)
        {
            AdvancedStatus = L.T("Microsoft Store sürümünde kullanılamaz: Store uygulamaları oturum açılışında yönetici olarak " +
                             "başlatılamaz. Bu özellik için projenin GitHub sayfasındaki kurulum sürümünü kullanabilirsiniz.");
            return;
        }
        var elevated = Elevation.IsElevated;
        var pawn = _advanced.IsPawnIoInstalled;
        ShowPawnIoGuide = AdvancedEnabled && !pawn;
        AdvancedStatus = (AdvancedEnabled, elevated, pawn) switch
        {
            (true, true, true) => L.T("Etkin: uygulama yönetici olarak çalışıyor, PawnIO sürücüsü kurulu."),
            (true, true, false) => L.T("Yönetici modu etkin, ancak CPU sıcaklığı için PawnIO sürücüsü kurulu değil. Kurulum adımları aşağıda."),
            (true, false, _) => L.T("Açık, ancak bu oturumda uygulama yönetici olarak çalışmıyor. Uygulamayı yeniden başlatın."),
            (false, true, _) => L.T("Kapalı. (Uygulama şu an yönetici olarak çalışıyor; bir sonraki açılışta normal izinle başlayacak.)"),
            _ => L.T("Kapalı: uygulama yönetici izni olmadan çalışıyor."),
        };
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDir}\"") { UseShellExecute = true }); }
        catch { /* yoksay */ }
    }
}
