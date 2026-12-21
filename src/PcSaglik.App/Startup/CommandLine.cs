namespace PcSaglik.App.Startup;

/// <summary>Komut satırı bayrakları.</summary>
public sealed record CommandLine
{
    /// <summary>Windows açılışında (HKCU Run) başlatıldı: pencere açılmaz.</summary>
    public bool Autostart { get; init; }
    /// <summary>Yönetici zamanlanmış görevi tarafından başlatıldı.</summary>
    public bool ElevatedTask { get; init; }
    /// <summary>Yardımcı mod: yönetici görevini bu kullanıcı için oluştur ve çık.</summary>
    public string? SetupElevatedForUser { get; init; }
    /// <summary>Yardımcı mod: yönetici görevini sil ve çık.</summary>
    public bool RemoveElevated { get; init; }
    /// <summary>Windows bildirimine tıklanarak başlatıldı.</summary>
    public bool ToastActivated { get; init; }
    /// <summary>Kurulum/güncelleme: çalışan örneğe temiz kapanma sinyali gönder ve çık.</summary>
    public bool Exit { get; init; }
    /// <summary>Kaldırma: Windows ile başlama kaydını, bildirim kaydını ve (varsa) yönetici görevini temizle.</summary>
    public bool Uninstall { get; init; }

    public static CommandLine Parse(string[] args)
    {
        var cl = new CommandLine();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--autostart": cl = cl with { Autostart = true }; break;
                case "--elevated-task": cl = cl with { ElevatedTask = true }; break;
                case "--remove-elevated": cl = cl with { RemoveElevated = true }; break;
                case "-toastactivated": cl = cl with { ToastActivated = true }; break;
                case "--exit": cl = cl with { Exit = true }; break;
                case "--uninstall": cl = cl with { Uninstall = true }; break;
                case "--setup-elevated" when i + 1 < args.Length: cl = cl with { SetupElevatedForUser = args[++i] }; break;
            }
        }
        return cl;
    }
}
