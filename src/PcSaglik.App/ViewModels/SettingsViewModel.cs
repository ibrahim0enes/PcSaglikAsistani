using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.App.Startup;
using PcSaglik.Core.Settings;
using PcSaglik.Platform.SystemIntegration;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace PcSaglik.App.ViewModels;

public sealed record ThemeOption(AppTheme Value, string Name);

/// <summary>Ayarlar (Aşama 1): genel, gelişmiş sensörler ve sağlıklı kullanım. Eşikler Aşama 4'te düzenlenebilir olacak.</summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly SettingsService _settings;
    private readonly AdvancedSensorsService _advanced;

    public SettingsViewModel(SettingsService settings, AdvancedSensorsService advanced)
    {
        _settings = settings;
        _advanced = advanced;
        Load(settings.Current);
        UpdateAdvancedStatus();
    }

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
    }

    [RelayCommand]
    private void Save()
    {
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
