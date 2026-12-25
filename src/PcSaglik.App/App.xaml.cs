using System.Runtime;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PcSaglik.App.Services;
using PcSaglik.App.Startup;
using PcSaglik.App.ViewModels;
using PcSaglik.App.Views;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Power;
using PcSaglik.Data;
using PcSaglik.Platform.Activity;
using PcSaglik.Platform.Analysis;
using PcSaglik.Platform.Metrics;
using PcSaglik.Platform.Power;
using PcSaglik.Platform.Sensors;
using PcSaglik.Platform.SystemIntegration;
using PcSaglik.Platform.Usage;
using Serilog;
using Wpf.Ui.Controls;
using PcSaglik.Core.Localization;

namespace PcSaglik.App;

/// <summary>
/// Uygulama giriş noktası ve bileşim kökü.
///
/// Başlatma akışı:
/// 1. Yardımcı modlar (--setup-elevated / --remove-elevated): yalnızca zamanlanmış görevi oluştur/sil ve çık.
/// 2. Uygulama zaten çalışıyorsa penceresini öne getir ve çık. Değilse ve gelişmiş sensörler açıkken bu işlem yönetici
///    değilse: yönetici görevini çalıştır ve çık (UAC sorusu çıkmaz).
/// 3. Tek örnek denetimi.
/// 4. Servisleri kur, izlemeyi başlat, tepsi simgesini oluştur; elle açıldıysa pencereyi göster.
/// </summary>
public partial class App : Application
{
    private static ServiceProvider? _services;
    private static Microsoft.Extensions.Logging.ILogger _log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
    private MainWindow? _mainWindow;
    private bool _ownsInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = CommandLine.Parse(e.Args);
        // Store sürümü: oturum açılışında StartupTask argümansız başlatır; pencere açmadan tepside başla.
        if (Packaging.WasStartedByStartupTask()) args = args with { Autostart = true };
        ConfigureLogging();
        HookGlobalExceptionHandlers();
        Log.Information("Başlatılıyor. Sürüm {Version}, yönetici: {Elevated}, paket: {Packaged}, argümanlar: {Args}",
            typeof(App).Assembly.GetName().Version, Elevation.IsElevated, Packaging.IsPackaged, string.Join(' ', e.Args));

        // 1) Yardımcı modlar
        if (args.Exit)
        {
            var signalled = SingleInstance.SignalExit();
            var closed = !SingleInstance.IsRunning(TimeSpan.FromSeconds(signalled ? 10 : 0)); // sinyal gitmediyse (yönetici örneği) hâlâ çalışıyor olabilir
            Log.Information("Kapanma isteği: sinyal {Signalled}, kapandı {Closed}", signalled, closed);
            Shutdown(closed ? 0 : 1);
            return;
        }
        if (args.Uninstall)
        {
            Shutdown(UninstallCleanup());
            return;
        }
        if (args.SetupElevatedForUser is { } user)
        {
            var ok = ElevatedTask.Register(AppPaths.ExePath, user, out var output);
            Log.Information("Yönetici görevi oluşturma: {Ok} {Output}", ok, output);
            Shutdown(ok ? 0 : 1);
            return;
        }
        if (args.RemoveElevated)
        {
            var ok = ElevatedTask.Delete(out var output) || !ElevatedTask.Exists();
            Log.Information("Yönetici görevi silme: {Ok} {Output}", ok, output);
            Shutdown(ok ? 0 : 1);
            return;
        }

        var services = BuildServices();
        _services = services;
        _log = services.GetRequiredService<ILoggerFactory>().CreateLogger("App");
        var settings = services.GetRequiredService<SettingsService>();

        // Dil: ilk metin üretilmeden önce seçilir. Her pencere açılırken yazı yönü ve yazı dili seçili dile göre ayarlanır.
        ApplyLanguage(settings.Current);
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => Localization.LocalizedWindow.Apply((Window)sender)));

        // Kullanıcı kısayola bastı ve uygulama zaten tepside: penceresini göster. Bu denetim yönetici görevinden ÖNCE yapılır;
        // görev zaten çalışıyorken yeniden başlatmak "başarılı" döner ama hiçbir pencere açmaz.
        var openedByUser = !args.Autostart && !args.ToastActivated && !args.ElevatedTask;
        if (openedByUser && SingleInstance.SignalExisting())
        {
            _log.LogInformation("Uygulama zaten çalışıyor; penceresi öne getirildi");
            Shutdown();
            return;
        }

        // 2) Gelişmiş sensörler: yönetici örneğine yönlendir
        if (settings.Current.General.AdvancedSensors && !Packaging.IsPackaged && !Elevation.IsElevated && !args.ElevatedTask)
        {
            if (args.Autostart)
            {
                // Açılışı zamanlanmış görev üstleniyor; eski Run kaydı kalmışsa sessizce çık.
                Shutdown();
                return;
            }
            if (ElevatedTask.Exists() && LaunchElevatedInstance())
            {
                Shutdown();
                return;
            }
            _log.LogWarning("Gelişmiş sensörler açık ancak yönetici görevi bulunamadı/çalıştırılamadı; normal modda devam ediliyor");
        }

        var startHidden = args.Autostart || args.ToastActivated;
        if (args.ElevatedTask)
        {
            var manual = ConsumeManualLaunchFlag();
            if (!manual && !settings.Current.General.StartWithWindows)
            {
                // Oturum açılışında tetiklendi ama kullanıcı "Windows ile başlat"ı kapatmış.
                Shutdown();
                return;
            }
            startHidden = !manual;
        }

        // 3) Tek örnek (yönetici görevi, önceki örneğin kapanmasını birkaç saniye bekler)
        if (!SingleInstance.TryAcquire(args.ElevatedTask ? TimeSpan.FromSeconds(10) : TimeSpan.Zero))
        {
            if (!startHidden && !SingleInstance.SignalExisting(TimeSpan.FromSeconds(5)))
                System.Windows.MessageBox.Show(L.T("PC Sağlık Asistanı zaten çalışıyor. Açmak için sistem tepsisindeki simgeye tıklayın."),
                    L.T("PC Sağlık Asistanı"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            Shutdown();
            return;
        }
        _ownsInstance = true;
        // Açılış sürerken (sensörler birkaç saniye alabilir) basılan kısayol da duyulsun; pencere açılış bitince gösterilir.
        SingleInstance.ListenForShowRequests(() => Dispatcher.BeginInvoke(() => ShowMainWindow()));

        // 4) Servisler
        // Tepside beklerken yazılım çizimi: donanım çizimi, hibrit dizüstülerde hem Intel hem NVIDIA Direct3D sürücülerini
        // yükler ve ~150 MB ek bellek tüketir. Ana pencere açılınca akıcılık için donanım çizimine geçilir (ShowMainWindow).
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        services.GetRequiredService<ThemeService>().Apply(settings.Current.General.Theme);
        settings.Changed += s => Dispatcher.BeginInvoke(() => OnSettingsChanged(s));
        SyncAutoStart(settings.Current);

        var monitor = services.GetRequiredService<MonitoringService>();
        var reminders = services.GetRequiredService<ReminderCoordinator>();
        reminders.OpenMainWindowRequested += ShowMainWindow;
        reminders.Start(Dispatcher);
        services.GetRequiredService<AutoShutdownService>().Start(Dispatcher);
        services.GetRequiredService<HealthAlertService>().Start(Dispatcher);
        monitor.Start();
        services.GetRequiredService<SystemAnalysisService>().Start();
        services.GetRequiredService<UsageService>().Start(Dispatcher);
        services.GetRequiredService<JobWatchService>().Start(Dispatcher);
        // Windows kapanırken/oturum kapanırken: verileri yaz ve temiz çık (kapanmayı engellemeyiz).
        SessionEnding += (_, _) => { _log.LogInformation("Windows oturumu sonlanıyor"); StopServices(); };

        services.GetRequiredService<TrayService>().Create(() => ShowMainWindow(), reminders.StartBreak, ShowJobWatchWindow, ExitApplication);
        SingleInstance.ListenForExitRequests(() => Dispatcher.BeginInvoke(() =>
        {
            _log.LogInformation("Kurulum/kaldırma isteğiyle kapanıyor");
            Shutdown();
        }));

        if (!startHidden) ShowMainWindow();
        _log.LogInformation("Hazır (pencere {State})", startHidden ? "gizli" : "açık");
    }

    private static ServiceProvider BuildServices()
    {
        var sc = new ServiceCollection();
        sc.AddLogging(b => b.ClearProviders().AddSerilog(dispose: false).SetMinimumLevel(LogLevel.Debug));
        sc.AddSingleton(sp => new SettingsService(AppPaths.SettingsPath, sp.GetRequiredService<ILogger<SettingsService>>()));
        sc.AddSingleton<ThemeService>();
        sc.AddSingleton<SystemMetricsProvider>();
        sc.AddSingleton<ISystemMetricsProvider>(sp => sp.GetRequiredService<SystemMetricsProvider>());
        sc.AddSingleton<ISensorProvider, LhmSensorProvider>();
        sc.AddSingleton<IActivityProvider, ActivityProvider>();
        sc.AddSingleton<IClock>(SystemClock.Instance);
        sc.AddSingleton(sp => new ErgonomicsEngine(sp.GetRequiredService<SettingsService>().Current.Ergonomics, sp.GetRequiredService<IClock>()));
        sc.AddSingleton(sp =>
        {
            // Veritabanı açılamazsa uygulama veri kaydetmeden çalışmaya devam eder.
            try
            {
                var db = new Database(AppPaths.DatabasePath, sp.GetRequiredService<ILogger<Database>>());
                db.Initialize();
                return new HistoryHolder(new HistoryRepository(db));
            }
            catch (Exception ex)
            {
                sp.GetRequiredService<ILoggerFactory>().CreateLogger("App").LogError(ex, "Veritabanı açılamadı; geçmiş kaydedilmeyecek");
                return new HistoryHolder(null);
            }
        });
        sc.AddSingleton(sp => new MonitoringService(
            sp.GetRequiredService<ISystemMetricsProvider>(), sp.GetRequiredService<ISensorProvider>(),
            sp.GetRequiredService<IActivityProvider>(), sp.GetRequiredService<ErgonomicsEngine>(),
            sp.GetRequiredService<HistoryHolder>().Repository, sp.GetRequiredService<SettingsService>(),
            sp.GetRequiredService<ILogger<MonitoringService>>()));
        sc.AddSingleton<ToastNotifier>();
        sc.AddSingleton(sp => new ReminderCoordinator(
            sp.GetRequiredService<MonitoringService>(), sp.GetRequiredService<ErgonomicsEngine>(),
            sp.GetRequiredService<HistoryHolder>().Repository, sp.GetRequiredService<ToastNotifier>(),
            sp.GetRequiredService<SettingsService>(), sp.GetRequiredService<ILogger<ReminderCoordinator>>()));
        sc.AddSingleton(sp => new AutoShutdownEngine(sp.GetRequiredService<SettingsService>().Current.AutoShutdown, sp.GetRequiredService<IClock>()));
        sc.AddSingleton<IdleBlockerDetector>();
        sc.AddSingleton<PowerActions>();
        sc.AddSingleton(sp => new AutoShutdownService(
            sp.GetRequiredService<MonitoringService>(), sp.GetRequiredService<AutoShutdownEngine>(),
            sp.GetRequiredService<IdleBlockerDetector>(), sp.GetRequiredService<PowerActions>(),
            sp.GetRequiredService<HistoryHolder>().Repository, sp.GetRequiredService<SettingsService>(),
            sp.GetRequiredService<ToastNotifier>(), sp.GetRequiredService<ILogger<AutoShutdownService>>()));
        sc.AddSingleton<SystemFactsCollector>();
        sc.AddSingleton<CleanupService>();
        sc.AddSingleton(sp => new SystemAnalysisService(
            sp.GetRequiredService<SystemFactsCollector>(), sp.GetRequiredService<CleanupService>(),
            sp.GetRequiredService<HistoryHolder>().Repository, sp.GetRequiredService<MonitoringService>(),
            sp.GetRequiredService<SettingsService>(), sp.GetRequiredService<ILogger<SystemAnalysisService>>()));
        sc.AddSingleton<IForegroundAppProvider, ForegroundAppProvider>();
        sc.AddSingleton(sp => new UsageService(
            sp.GetRequiredService<MonitoringService>(), sp.GetRequiredService<IForegroundAppProvider>(),
            sp.GetRequiredService<HistoryHolder>().Repository, sp.GetRequiredService<SettingsService>(),
            sp.GetRequiredService<ToastNotifier>(), sp.GetRequiredService<ILogger<UsageService>>()));
        sc.AddSingleton(sp => new JobWatchService(
            sp.GetRequiredService<MonitoringService>(), sp.GetRequiredService<SystemMetricsProvider>(),
            sp.GetRequiredService<PowerActions>(), sp.GetRequiredService<HistoryHolder>().Repository,
            sp.GetRequiredService<SettingsService>(), sp.GetRequiredService<ToastNotifier>(),
            sp.GetRequiredService<ILogger<JobWatchService>>()));
        sc.AddSingleton(sp => new HealthAlertService(
            sp.GetRequiredService<MonitoringService>(), sp.GetRequiredService<ReminderCoordinator>(),
            sp.GetRequiredService<HistoryHolder>().Repository, sp.GetRequiredService<SettingsService>(),
            sp.GetRequiredService<ILogger<HealthAlertService>>()));
        sc.AddSingleton<TrayService>();
        sc.AddSingleton<AdvancedSensorsService>();
        return sc.BuildServiceProvider();
    }

    /// <summary>Veritabanı isteğe bağlı olduğundan (açılamayabilir) null taşıyabilen kap.</summary>
    private sealed record HistoryHolder(HistoryRepository? Repository);

    private IReadOnlyList<NavItem> CreateNavItems()
    {
        var sp = _services!;
        var monitor = sp.GetRequiredService<MonitoringService>();
        var engine = sp.GetRequiredService<ErgonomicsEngine>();
        var reminders = sp.GetRequiredService<ReminderCoordinator>();
        var settings = sp.GetRequiredService<SettingsService>();
        var history = sp.GetRequiredService<HistoryHolder>().Repository;
        var autoShutdown = sp.GetRequiredService<AutoShutdownService>();
        var analysis = sp.GetRequiredService<SystemAnalysisService>();
        var metrics = sp.GetRequiredService<SystemMetricsProvider>();
        var usage = sp.GetRequiredService<UsageService>();
        return
        [
            new("overview", L.T("Genel Bakış"), SymbolRegular.Home24, nav => new OverviewViewModel(monitor, engine, reminders, settings, autoShutdown, analysis,
                sp.GetRequiredService<JobWatchService>(), ShowJobWatchWindow, nav)),
            new("health", L.T("Sistem Sağlığı"), SymbolRegular.DesktopPulse24, nav => new SystemHealthViewModel(monitor, settings, analysis, history, () => metrics.GpuByPid, nav)),
            new("ergonomics", L.T("Kullanım & Sağlık"), SymbolRegular.PersonHeart24, nav => new ErgonomicsViewModel(monitor, engine, reminders, history, settings, nav)),
            new("maintenance", L.T("Bakım"), SymbolRegular.Wrench24, _ => new MaintenanceViewModel(analysis, settings, sp.GetRequiredService<ToastNotifier>())),
            new("reports", L.T("Raporlar"), SymbolRegular.DataPie24, nav => new ReportsViewModel(usage, settings, nav)),
            new("settings", L.T("Ayarlar"), SymbolRegular.Settings24, _ => new SettingsViewModel(settings, sp.GetRequiredService<AdvancedSensorsService>(), autoShutdown, usage)),
        ];
    }

    /// <summary>Ana pencereyi açar; <paramref name="page"/> verilirse o sayfaya gider (ör. bildirimden "reports").</summary>
    public void ShowMainWindow(string? page = null)
    {
        if (_services is null) return;
        if (_mainWindow is null)
        {
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default;
            var vm = new MainViewModel(CreateNavItems());
            _mainWindow = new MainWindow(vm);
            PlacementMemory.Attach(_mainWindow, LoadPlacement, SavePlacement);
            _mainWindow.Closed += (_, _) =>
            {
                vm.Dispose();
                _mainWindow = null;
                _services?.GetService<MonitoringService>()?.SetUiVisible(false);
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
                // Pencere kapandığında arayüz belleğini geri ver: arka planda düşük bellek hedefi.
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
                TrimMemoryWhenHidden();
            };
            _services.GetRequiredService<MonitoringService>().SetUiVisible(true);
            _mainWindow.Show();
        }
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        _mainWindow.Topmost = true;  // öne getirme hilesi
        _mainWindow.Topmost = false;
        _mainWindow.Focus();
        if (page is not null && _mainWindow.DataContext is MainViewModel main) main.Navigate(page);
    }

    /// <summary>
    /// Ekran kartı sürücüleri bir kez yüklendikten sonra uygulama kapanana dek bellekte kalır. Pencere kapandıktan kısa süre sonra
    /// (çizim kaynakları bırakılınca) kullanılmayan bu sayfalar fiziksel bellekten çıkarılır; diğer uygulamalara yer açılır.
    /// </summary>
    private async void TrimMemoryWhenHidden()
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        if (_mainWindow is not null) return; // bu arada yeniden açıldı
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        SetProcessWorkingSetSize(self.Handle, -1, -1);
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);

    private const string PlacementKey = "main_window_placement";

    private static string? LoadPlacement()
    {
        try { return _services?.GetService<HistoryHolder>()?.Repository?.GetState(PlacementKey); }
        catch (Exception ex) { _log.LogWarning(ex, "Pencere yeri okunamadı"); return null; }
    }

    private static void SavePlacement(string value)
    {
        try { _services?.GetService<HistoryHolder>()?.Repository?.SetState(PlacementKey, value); }
        catch (Exception ex) { _log.LogWarning(ex, "Pencere yeri kaydedilemedi"); }
    }

    private JobWatchWindow? _jobWindow;

    /// <summary>"İş bitince uyut" başlatma penceresi (tek örnek).</summary>
    public void ShowJobWatchWindow()
    {
        if (_services is null) return;
        if (_jobWindow is null)
        {
            _jobWindow = new JobWatchWindow(new JobWatchViewModel(_services.GetRequiredService<JobWatchService>()));
            _jobWindow.Closed += (_, _) => _jobWindow = null;
            _jobWindow.Show();
        }
        if (_jobWindow.WindowState == WindowState.Minimized) _jobWindow.WindowState = WindowState.Normal;
        _jobWindow.Activate();
    }

    private void OnSettingsChanged(Core.Settings.AppSettings s)
    {
        _services?.GetRequiredService<ThemeService>().Apply(s.General.Theme);
        SyncAutoStart(s);
        if (ApplyLanguage(s)) RefreshLanguage();
    }

    private static bool _languageApplied;

    /// <summary>Ayardaki dili uygular; dil değiştiyse true.</summary>
    private static bool ApplyLanguage(Core.Settings.AppSettings s)
    {
        var code = L.Resolve(s.General.Language);
        if (code == L.Language.Code && _languageApplied) return false;
        L.Set(code);
        _languageApplied = true;
        _log.LogInformation("Arayüz dili: {Code} (ayar: {Setting})", code, s.General.Language);
        return true;
    }

    /// <summary>
    /// Dil değişince: açık pencereler yeni dilde yeniden oluşturulur, tepsi menüsü yenilenir. Uygulama yeniden başlatılmaz;
    /// süren iş izleme, mola sayaçları ve ölçümler kesilmez.
    /// </summary>
    private void RefreshLanguage()
    {
        if (_services is null) return;
        _services.GetRequiredService<TrayService>().RefreshLanguage();
        _jobWindow?.Close();
        if (_mainWindow is { } old)
        {
            var (left, top, width, height, state) = (old.Left, old.Top, old.Width, old.Height, old.WindowState);
            old.Close();
            ShowMainWindow("settings");
            if (_mainWindow is { } w)
            {
                if (state == WindowState.Normal) (w.Left, w.Top, w.Width, w.Height) = (left, top, width, height);
                else w.WindowState = state;
            }
        }
        // Son taramanın hata/durum metinleri eski dilde üretilmişti.
        var analysis = _services.GetRequiredService<SystemAnalysisService>();
        if (analysis.LastScan is not null) _ = analysis.ScanAsync(force: false);
    }

    /// <summary>
    /// Normal modda Windows ile başlama HKCU Run kaydıyla, gelişmiş modda zamanlanmış görevle, Microsoft Store sürümünde
    /// paketin StartupTask'ıyla yapılır.
    /// </summary>
    private static void SyncAutoStart(Core.Settings.AppSettings s)
    {
        if (Packaging.IsPackaged)
        {
            _ = SyncStartupTaskAsync(s.General.StartWithWindows);
            return;
        }
#if DEBUG
        // Geliştirme derlemesi Windows açılışına bin\Debug yolunu yazmasın. Release/kurulum sürümünde etkindir.
        _log.LogDebug("DEBUG derlemesi: Windows ile başlatma kaydı atlandı (istenen: {Value})", s.General.StartWithWindows);
#else
        try { AutoStart.Set(s.General.StartWithWindows && !s.General.AdvancedSensors, AppPaths.ExePath); }
        catch (Exception ex) { _log.LogWarning(ex, "Otomatik başlatma kaydı güncellenemedi"); }
#endif
    }

    private static async Task SyncStartupTaskAsync(bool enabled)
    {
        try
        {
            var note = await Packaging.SetStartupTaskAsync(enabled);
            if (note is not null) _log.LogInformation("Windows ile başlatma: {Note}", note);
        }
        catch (Exception ex) { _log.LogWarning(ex, "Başlangıç görevi güncellenemedi"); }
    }

    /// <summary>Gelişmiş sensörler açıldıktan veya sürücü kurulduktan sonra: bu örneği kapatıp yönetici örneğini başlatır.</summary>
    public static void RestartElevated()
    {
        var app = (App)Current;
        app.StopServices();
        // Yönetici örneği zaten görevin kendisi olabilir; görev çalışırken yeniden başlatılamaz ("başarılı" döner ama hiçbir şey açılmaz).
        // O durumda izin zaten var: yeni örnek doğrudan başlatılır ve bu örneğin kapanmasını bekler.
        if (!(Elevation.IsElevated ? LaunchSelf() : LaunchElevatedInstance()))
        {
            System.Windows.MessageBox.Show(L.T("Yönetici olarak yeniden başlatılamadı. Uygulamayı kapatıp yeniden açmayı deneyin."),
                L.T("PC Sağlık Asistanı"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
        app.Shutdown();
    }

    private static bool LaunchSelf()
    {
        try
        {
            File.WriteAllText(AppPaths.ManualLaunchFlag, DateTime.UtcNow.ToString("O"));
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPaths.ExePath, ElevatedTask.Argument) { UseShellExecute = false });
            return p is not null;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Uygulama yeniden başlatılamadı");
            return false;
        }
    }

    /// <summary>Kullanıcının elle açtığını işaretleyip yönetici görevini çalıştırır.</summary>
    private static bool LaunchElevatedInstance()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(AppPaths.ManualLaunchFlag, DateTime.UtcNow.ToString("O"));
            var ok = ElevatedTask.Run(out var output);
            _log.LogInformation("Yönetici örneği başlatma: {Ok} {Output}", ok, output);
            return ok;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Yönetici örneği başlatılamadı");
            return false;
        }
    }

    /// <summary>Son 60 sn içinde bırakılmış "elle açıldı" işaretini okur ve siler.</summary>
    private static bool ConsumeManualLaunchFlag()
    {
        try
        {
            if (!File.Exists(AppPaths.ManualLaunchFlag)) return false;
            var fresh = DateTime.UtcNow - File.GetLastWriteTimeUtc(AppPaths.ManualLaunchFlag) < TimeSpan.FromSeconds(60);
            File.Delete(AppPaths.ManualLaunchFlag);
            return fresh;
        }
        catch { return false; }
    }

    /// <summary>
    /// Kaldırıcı tarafından çağrılır: çalışan örneği kapatır, Windows ile başlama kaydını ve bildirim kaydını siler.
    /// Gelişmiş sensörler açıldıysa yönetici görevi de silinir; bu yalnızca o durumda yönetici onayı ister.
    /// Kullanıcı verilerini kaldırıcı ayrıca sorar.
    /// </summary>
    private static int UninstallCleanup()
    {
        var code = 0;
        try
        {
            if (SingleInstance.SignalExit()) SingleInstance.IsRunning(TimeSpan.FromSeconds(10));
            AutoStart.Set(false, AppPaths.ExePath);
            ToastNotifier.Uninstall();
            if (ElevatedTask.Exists())
            {
                // Görev yönetici olarak oluşturulduğu için silmek de yönetici izni ister.
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPaths.ExePath, "--remove-elevated")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                });
                p?.WaitForExit(60_000);
                if (ElevatedTask.Exists()) code = 2;
            }
            Log.Information("Kaldırma temizliği tamamlandı (kod {Code})", code);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Warning(ex, "Kaldırma: yönetici görevi silinemedi (onay verilmedi)");
            code = 2;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Kaldırma temizliği başarısız");
            code = 1;
        }
        return code;
    }

    private void ExitApplication()
    {
        _log.LogInformation("Kullanıcı çıkış yaptı");
        Shutdown();
    }

    private bool _stopped;

    private void StopServices()
    {
        if (_stopped || _services is null) return;
        _stopped = true;
        try
        {
            _mainWindow?.Close();
            _services.GetService<TrayService>()?.Dispose();
            _services.GetService<AutoShutdownService>()?.Dispose();
            _services.GetService<SystemAnalysisService>()?.Dispose();
            _services.GetService<UsageService>()?.Dispose();
            _services.GetService<HealthAlertService>()?.Dispose();
            _jobWindow?.Close();
            _services.GetService<JobWatchService>()?.Dispose();
            var monitor = _services.GetService<MonitoringService>();
            monitor?.Stop();
            monitor?.Dispose();
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Kapanış sırasında hata");
        }
        if (_ownsInstance)
        {
            SingleInstance.Release();
            _ownsInstance = false;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        StopServices();
        Log.Information("Kapandı (çıkış kodu {Code})", e.ApplicationExitCode);
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    private static void ConfigureLogging()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(Path.Combine(AppPaths.LogsDir, "pcsaglik-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                fileSizeLimitBytes: 5 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }

    /// <summary>Beklenmeyen hatalar günlüğe yazılır; arayüz hataları uygulamayı kapatmaz.</summary>
    private void HookGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            Log.Error(e.Exception, "Arayüzde beklenmeyen hata");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Log.Fatal(e.ExceptionObject as Exception, "Yakalanmamış hata (sonlanıyor: {Terminating})", e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Log.Error(e.Exception, "Gözlemlenmemiş görev hatası");
            e.SetObserved();
        };
    }
}
