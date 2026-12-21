using PcSaglik.Core.Settings;

namespace PcSaglik.Core.Usage;

/// <summary>Ön plandaki uygulama. Kimlik: küçük harfli exe adı (uzantısız). Pencere başlığı bilerek alınmaz.</summary>
public sealed record ForegroundApp(string Id, string DisplayName);

/// <summary>
/// Uygulama → kategori çözümleme. Öncelik: kullanıcının eşleştirmesi → yerleşik öneri → oyun ipucu → "Diğer".
/// Yerleşik öneriler yalnızca başlangıç noktasıdır; kullanıcı Raporlar ekranından her uygulamayı değiştirebilir.
/// </summary>
public static class AppCategoryCatalog
{
    /// <summary>Kendi kullanımımızı bu kimlikle kaydederiz.</summary>
    public const string SelfId = "pcsaglikasistani";
    /// <summary>Başlat menüsü, arama, bildirim merkezi gibi Windows kabuğu öğeleri tek kimlikte toplanır.</summary>
    public const string ShellId = "windows-kabuk";

    private static readonly Dictionary<string, string> Defaults = Build();

    /// <summary>Tarayıcılar: site bazında takip yapılmaz (gizlilik), bu nedenle "Diğer"de kalır.</summary>
    public static readonly IReadOnlySet<string> Browsers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "vivaldi", "iexplore", "arc", "zen", "librewolf", "waterfox" };

    private static Dictionary<string, string> Build()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string category, params string[] apps) { foreach (var a in apps) d[a] = category; }

        Add("productive",
            "code", "code - insiders", "cursor", "devenv", "rider64", "idea64", "pycharm64", "clion64", "webstorm64", "goland64",
            "phpstorm64", "datagrip64", "studio64", "fleet", "zed", "sublime_text", "notepad++", "notepad", "windowsterminal",
            "wt", "cmd", "powershell", "pwsh", "wsl", "unrealeditor", "unity", "unity hub", "blender", "godot", "winword",
            "excel", "powerpnt", "onenote", "msaccess", "mspub", "visio", "winproj", "soffice.bin", "scalc", "swriter",
            "obsidian", "notion", "logseq", "figma", "photoshop", "illustrator", "indesign", "afterfx", "adobe premiere pro",
            "lightroom", "resolve", "acrobat", "acrord32", "sumatrapdf", "matlab", "rstudio", "gitkraken", "githubdesktop",
            "postman", "insomnia", "docker desktop", "dbeaver", "ssms", "mysqlworkbench", "claude", "chatgpt", "anki",
            "xmind", "drawio", "inkscape", "gimp", "krita", "audacity", "obs64", "reaper", "fl64", "ableton live 12 suite");
        Add("fun",
            "steam", "steamwebhelper", "epicgameslauncher", "battle.net", "riotclientservices", "leagueclient",
            "league of legends", "valorant", "spotify", "vlc", "mpc-hc64", "mpc-be64", "potplayermini64", "wmplayer",
            "netflix", "primevideo", "disneyplus", "itunes", "applemusicapp", "xboxpcapp", "gamebar", "minecraft",
            "minecraftlauncher", "robloxplayerbeta", "eadesktop", "origin", "upc", "ubisoftconnect", "galaxyclient",
            "playnite.desktopapp", "twitch", "kodi", "plex", "stremio", "deezer", "tidal", "youtube music desktop app");
        Add("communication",
            "discord", "teams", "ms-teams", "slack", "zoom", "skype", "whatsapp", "whatsapp.root", "telegram", "signal",
            "outlook", "olk", "thunderbird", "mailspring", "hxoutlook", "ciscocollabhost", "webex", "element", "viber",
            "messenger", "lync", "googlechat");
        return d;
    }

    /// <summary>Yerleşik öneri (kategori kimliği) veya null.</summary>
    public static string? DefaultCategory(string appId) => Defaults.TryGetValue(appId, out var c) ? c : null;

    /// <summary>Uygulamanın kategorisi. <paramref name="isGame"/>: tam ekran Direct3D oyun olarak görüldü.</summary>
    public static string Resolve(string appId, UsageSettings s, bool isGame = false)
    {
        if (s.AppCategories.TryGetValue(appId, out var user) && s.Categories.Any(c => c.Id == user)) return user;
        var def = DefaultCategory(appId);
        if (def is not null && s.Categories.Any(c => c.Id == def)) return def;
        if (isGame && s.Categories.Any(c => c.Id == "fun")) return "fun";
        return UsageSettings.OtherId;
    }

    /// <summary>Kullanıcı mı seçti, yoksa öneri mi? (Arayüzde "öneri" etiketi için.)</summary>
    public static bool IsUserAssigned(string appId, UsageSettings s) => s.AppCategories.ContainsKey(appId);
}
