using System.Diagnostics;
using static PcSaglik.Platform.Power.PowerNative;
using PcSaglik.Core.Localization;

namespace PcSaglik.Platform.Power;

/// <summary>Kaydedilmemiş belgesi olabilecek açık bir uygulama.</summary>
/// <param name="HasUnsavedMarker">Pencere başlığında "kaydedilmedi" işareti (* veya ●) görüldü.</param>
public sealed record OpenDocumentApp(string Name, bool HasUnsavedMarker);

/// <summary>
/// Kapatma öncesi uyarı için: belge düzenleyen uygulamaları ve başlığında kaydedilmemiş işareti olan pencereleri bulur.
/// Gizlilik: pencere başlıkları yalnızca bellekte, işaret aramak için okunur; hiçbir yere yazılmaz.
/// </summary>
public static class OpenDocumentsDetector
{
    /// <summary>İşlem adı → görünen ad. Otomatik kaydetmeyen veya belge düzenleyen yaygın uygulamalar.</summary>
    private static readonly Dictionary<string, string> KnownEditors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WINWORD"] = "Word", ["EXCEL"] = "Excel", ["POWERPNT"] = "PowerPoint", ["VISIO"] = "Visio",
        ["notepad"] = L.N("Not Defteri"), ["notepad++"] = "Notepad++", ["mspaint"] = "Paint",
        ["Code"] = "Visual Studio Code", ["devenv"] = "Visual Studio", ["rider64"] = "Rider",
        ["idea64"] = "IntelliJ IDEA", ["pycharm64"] = "PyCharm", ["sublime_text"] = "Sublime Text",
        ["Photoshop"] = "Photoshop", ["Illustrator"] = "Illustrator", ["AfterFX"] = "After Effects",
        ["Adobe Premiere Pro"] = "Premiere Pro", ["InDesign"] = "InDesign", ["Acrobat"] = "Acrobat",
        ["blender"] = "Blender", ["soffice.bin"] = "LibreOffice", ["krita"] = "Krita",
        ["UnrealEditor"] = "Unreal Editor", ["Unity"] = "Unity", ["Resolve"] = "DaVinci Resolve",
        ["acad"] = "AutoCAD", ["SketchUp"] = "SketchUp", ["Audacity"] = "Audacity",
    };

    public static IReadOnlyList<OpenDocumentApp> Find()
    {
        var byPid = new Dictionary<uint, bool>(); // pid → kaydedilmemiş işareti var mı
        EnumWindows((hwnd, _) =>
        {
            try
            {
                if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return true;
                var len = GetWindowTextLength(hwnd);
                if (len <= 0) return true;
                var buf = new char[Math.Min(len + 1, 512)];
                var n = GetWindowText(hwnd, buf, buf.Length);
                var title = new string(buf, 0, Math.Max(0, n));
                GetWindowThreadProcessId(hwnd, out var pid);
                var marker = title.StartsWith('*') || title.Contains('●') || title.EndsWith('*') || title.Contains(" *");
                byPid[pid] = (byPid.TryGetValue(pid, out var m) && m) || marker;
            }
            catch { /* tek pencere hatası atlanır */ }
            return true;
        }, IntPtr.Zero);

        var result = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, marker) in byPid)
        {
            string name;
            try
            {
                using var p = Process.GetProcessById((int)pid);
                name = p.ProcessName;
            }
            catch { continue; }

            string? display = KnownEditors.TryGetValue(name, out var d) ? L.Maybe(d)
                : name.StartsWith("gimp", StringComparison.OrdinalIgnoreCase) ? "GIMP"
                : marker && !IsShell(name) ? name
                : null;
            if (display is null) continue;
            result[display] = (result.TryGetValue(display, out var m) && m) || marker;
        }

        return result.Select(kv => new OpenDocumentApp(kv.Key, kv.Value))
            .OrderByDescending(a => a.HasUnsavedMarker).ThenBy(a => a.Name)
            .ToList();
    }

    private static bool IsShell(string name) => name is "explorer" or "ApplicationFrameHost" or "TextInputHost" or "PcSaglikAsistani";
}
