using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Abstractions;
using PcSaglik.Core.Usage;
using PcSaglik.Core.Localization;

namespace PcSaglik.Platform.Usage;

/// <summary>
/// Ön plandaki pencerenin ait olduğu uygulama. Gizlilik: yalnızca işlemin exe adı ve dosya açıklaması (ör. "Google Chrome")
/// okunur; pencere başlığı, açık belge adı veya ziyaret edilen site ASLA okunmaz.
///
/// Maliyet: pencere değişmediyse yalnızca iki ucuz user32 çağrısı. İşlem adı ve açıklaması önbelleğe alınır.
/// Mağaza (UWP) uygulamaları ApplicationFrameHost içinde çalıştığı için asıl işlem alt pencereden bulunur.
/// </summary>
public sealed class ForegroundAppProvider(ILogger<ForegroundAppProvider> log) : IForegroundAppProvider
{
    private const uint ProcessQueryLimitedInformation = 0x1000;

    /// <summary>Ekran kilidi: kullanım sayılmaz.</summary>
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase) { "lockapp", "logonui" };

    /// <summary>Windows kabuğunun parçaları tek kayıtta toplanır.</summary>
    private static readonly HashSet<string> Shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "searchhost", "searchapp", "searchui", "startmenuexperiencehost", "shellexperiencehost", "shellhost",
        "textinputhost", "systemsettings", "applicationframehost",
    };

    private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["explorer"] = L.N("Dosya Gezgini / Masaüstü"),
        [AppCategoryCatalog.ShellId] = L.N("Windows (Başlat, arama, Ayarlar)"),
        [AppCategoryCatalog.SelfId] = L.N("PC Sağlık Asistanı"),
    };

    private readonly Dictionary<string, string> _displayCache = new(StringComparer.OrdinalIgnoreCase);
    private IntPtr _lastHwnd;
    private uint _lastPid;
    private ForegroundApp? _last;
    private bool _errorLogged;

    public ForegroundApp? GetForegroundApp()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0) return null;
            if (hwnd == _lastHwnd && pid == _lastPid) return _last;

            var app = Resolve(hwnd, pid);
            _lastHwnd = hwnd;
            _lastPid = pid;
            _last = app;
            return app;
        }
        catch (Exception ex)
        {
            if (!_errorLogged) { log.LogWarning(ex, "Ön plandaki uygulama okunamadı"); _errorLogged = true; }
            return null;
        }
    }

    private ForegroundApp? Resolve(IntPtr hwnd, uint pid)
    {
        var path = ImagePath(pid);
        if (path is null) return null;
        var id = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();

        if (id == "applicationframehost" && FindHostedApp(hwnd, pid) is { } child && ImagePath(child) is { } childPath)
        {
            path = childPath;
            id = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        }
        if (Ignored.Contains(id)) return null;
        if (Shell.Contains(id)) id = AppCategoryCatalog.ShellId;
        return new ForegroundApp(id, DisplayName(id, path));
    }

    private string DisplayName(string id, string path)
    {
        if (_displayCache.TryGetValue(id, out var cached)) return cached;
        var name = FriendlyNames.GetValueOrDefault(id);
        if (name is null)
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                name = new[] { info.FileDescription, info.ProductName }
                    .Select(x => x?.Trim())
                    .FirstOrDefault(x => !string.IsNullOrEmpty(x) && x.Length <= 60);
            }
            catch { /* erişim yok: exe adı kullanılır */ }
        }
        name ??= Path.GetFileNameWithoutExtension(path);
        _displayCache[id] = name;
        return name;
    }

    private static string? ImagePath(uint pid)
    {
        var h = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            var size = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString(0, size) : null;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>ApplicationFrameHost penceresinin içindeki asıl uygulamanın işlemi.</summary>
    private static uint? FindHostedApp(IntPtr frame, uint framePid)
    {
        uint found = 0;
        EnumChildWindows(frame, (child, _) =>
        {
            GetWindowThreadProcessId(child, out var p);
            if (p != 0 && p != framePid) { found = p; return false; }
            return true;
        }, IntPtr.Zero);
        return found == 0 ? null : found;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
}
