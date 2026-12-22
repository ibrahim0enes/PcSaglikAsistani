namespace PcSaglik.App.Startup;

/// <summary>Tüm yerel dosyaların konumu. Hiçbir veri internete gönderilmez.</summary>
public static class AppPaths
{
    /// <summary>
    /// Kurulum/taşınabilir sürümde %LOCALAPPDATA%\PcSaglikAsistani; Microsoft Store sürümünde paketin kendi klasörü
    /// (Windows, uygulama kaldırılınca bu klasörü siler).
    /// </summary>
    public static readonly string DataDir = DevDataDir ?? (Packaging.IsPackaged
        ? Packaging.PackageDataDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PcSaglikAsistani"));

    /// <summary>
    /// Yalnızca DEBUG: test araçları, kurulu uygulamanın verisine dokunmamak için PCSAGLIK_DATA_DIR ile ayrı klasör verir.
    /// </summary>
    private static string? DevDataDir =>
#if DEBUG
        Environment.GetEnvironmentVariable("PCSAGLIK_DATA_DIR") is { Length: > 0 } dir ? Path.GetFullPath(dir) : null;
#else
        null;
#endif

    public static string LogsDir => Path.Combine(DataDir, "logs");
    public static string DatabasePath => Path.Combine(DataDir, "data.db");
    public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    /// <summary>Kullanıcı uygulamayı elle açtığında, yönetici görevine "pencereyi göster" demek için bırakılan işaret.</summary>
    public static string ManualLaunchFlag => Path.Combine(DataDir, "manual-launch.flag");

    public static string ExePath => Environment.ProcessPath ?? throw new InvalidOperationException("İşlem yolu alınamadı");
}
