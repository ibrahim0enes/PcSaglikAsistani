using PcSaglik.Core.Localization;

namespace PcSaglik.Core.Jobs;

public enum JobAppKind { Ai, Render, Download, Build, Script }

/// <summary>Uzun süren işleri yapan bilinen uygulamalar ve işlem ağacında "iş kökü"nü bulma kuralları.</summary>
public static class JobApps
{
    private static readonly Dictionary<string, (string Name, JobAppKind Kind)> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        // Yapay zeka ajanları ve yerel modeller
        ["claude"] = ("Claude Code", JobAppKind.Ai),
        ["codex"] = ("Codex CLI", JobAppKind.Ai),
        ["gemini"] = ("Gemini CLI", JobAppKind.Ai),
        ["aider"] = ("Aider", JobAppKind.Ai),
        ["ollama"] = ("Ollama", JobAppKind.Ai),
        ["ollama_llama_server"] = (L.N("Ollama model sunucusu"), JobAppKind.Ai),
        ["llama-server"] = (L.N("llama.cpp sunucusu"), JobAppKind.Ai),
        ["llama-cli"] = ("llama.cpp", JobAppKind.Ai),
        ["koboldcpp"] = ("KoboldCpp", JobAppKind.Ai),
        ["LM Studio"] = ("LM Studio", JobAppKind.Ai),
        ["lms"] = ("LM Studio CLI", JobAppKind.Ai),
        ["jan"] = ("Jan", JobAppKind.Ai),
        // Render ve kodlama
        ["blender"] = ("Blender", JobAppKind.Render),
        ["ffmpeg"] = ("FFmpeg", JobAppKind.Render),
        ["HandBrake"] = ("HandBrake", JobAppKind.Render),
        ["HandBrakeCLI"] = ("HandBrake", JobAppKind.Render),
        ["Resolve"] = ("DaVinci Resolve", JobAppKind.Render),
        ["Adobe Premiere Pro"] = ("Adobe Premiere Pro", JobAppKind.Render),
        ["Adobe Media Encoder"] = ("Adobe Media Encoder", JobAppKind.Render),
        ["AfterFX"] = ("Adobe After Effects", JobAppKind.Render),
        ["3dsmax"] = ("3ds Max", JobAppKind.Render),
        ["Cinema 4D"] = ("Cinema 4D", JobAppKind.Render),
        // İndirme
        ["steam"] = ("Steam", JobAppKind.Download),
        ["EpicGamesLauncher"] = ("Epic Games", JobAppKind.Download),
        ["Battle.net"] = ("Battle.net", JobAppKind.Download),
        ["qbittorrent"] = ("qBittorrent", JobAppKind.Download),
        ["IDMan"] = ("Internet Download Manager", JobAppKind.Download),
        ["EADesktop"] = ("EA app", JobAppKind.Download),
        ["upc"] = ("Ubisoft Connect", JobAppKind.Download),
        // Derleme
        ["dotnet"] = (".NET", JobAppKind.Build),
        ["MSBuild"] = ("MSBuild", JobAppKind.Build),
        ["cargo"] = ("Rust (cargo)", JobAppKind.Build),
        ["UnrealEditor"] = ("Unreal Editor", JobAppKind.Build),
        ["UnrealBuildTool"] = ("Unreal Build Tool", JobAppKind.Build),
        ["Unity"] = ("Unity", JobAppKind.Build),
        ["gradle"] = ("Gradle", JobAppKind.Build),
        // Betikler
        ["python"] = ("Python", JobAppKind.Script),
        ["pythonw"] = ("Python", JobAppKind.Script),
        ["node"] = ("Node.js", JobAppKind.Script),
        ["java"] = ("Java", JobAppKind.Script),
        ["javaw"] = ("Java", JobAppKind.Script),
        ["Rscript"] = ("R", JobAppKind.Script),
    };

    /// <summary>
    /// Kabuklar: iş kökü sayılmaz, ama zincirde içlerinden geçilir (ör. Claude Code'un açtığı bash, Claude Code'a aittir).
    /// </summary>
    private static readonly HashSet<string> Shells = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd", "powershell", "pwsh", "bash", "sh", "zsh", "fish", "wsl", "wslhost", "nu",
    };

    /// <summary>
    /// Terminaller, düzenleyiciler, Gezgin ve sistem işlemleri: zincirde yukarı çıkma burada durur (ör. Terminal → pwsh →
    /// claude → bash → dotnet zincirinde kök "claude"dur; böylece ajanın başlattığı tüm alt işler aynı işe sayılır).
    /// </summary>
    private static readonly HashSet<string> Boundaries = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "WindowsTerminal", "OpenConsole", "conhost", "mintty", "Code", "Cursor", "devenv", "rider64", "idea64",
        "pycharm64", "services", "svchost", "wininit", "winlogon", "userinit", "sihost", "taskhostw", "RuntimeBroker",
        "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost", "System", "Idle", "smss", "csrss",
    };

    public static (string Name, JobAppKind Kind)? Describe(string processName) =>
        Known.TryGetValue(processName, out var v) ? (L.Maybe(v.Name), v.Kind) : null;

    public static bool IsKnown(string processName) => Known.ContainsKey(processName);

    /// <summary>Kendisi bir iş kökü olamayan işlem (kabuk, terminal, Gezgin, sistem).</summary>
    public static bool IsContainer(string processName) => Shells.Contains(processName) || Boundaries.Contains(processName);

    /// <summary>
    /// Asla iş sayılmayan işlem (terminal, düzenleyici, Gezgin, sistem). Kabuklar buna dahil değildir: doğrudan kabukta çalışan
    /// bir betik (ör. pwsh döngüsü) kendisi iş yapıyorsa listelenebilir.
    /// </summary>
    public static bool IsBoundary(string processName) => Boundaries.Contains(processName);

    public static string KindName(JobAppKind k) => k switch
    {
        JobAppKind.Ai => L.T("Yapay zeka"),
        JobAppKind.Render => L.T("Render / video"),
        JobAppKind.Download => L.T("İndirme"),
        JobAppKind.Build => L.T("Derleme"),
        _ => L.T("Betik"),
    };

    /// <summary>
    /// Bir işlemin iş kökünü bulur: ebeveyn zincirinde terminal/Gezgin/sistem işlemine kadar yukarı çıkılır; aradaki
    /// kabuk olmayan en üstteki işlem köktür. Hiç yoksa işlemin kendisi.
    /// </summary>
    /// <param name="parentOf">İşlem kimliği → ebeveyn kimliği (bilinmiyorsa null).</param>
    /// <param name="nameOf">İşlem kimliği → uzantısız exe adı (bilinmiyorsa null).</param>
    public static int FindRoot(int pid, Func<int, int?> parentOf, Func<int, string?> nameOf)
    {
        var root = pid;
        var current = pid;
        var seen = new HashSet<int> { pid };
        for (var depth = 0; depth < 32; depth++)
        {
            if (parentOf(current) is not { } parent || parent <= 4 || !seen.Add(parent)) break;
            var parentName = nameOf(parent);
            if (parentName is null || Boundaries.Contains(parentName)) break;
            current = parent;
            if (!Shells.Contains(parentName)) root = parent;
        }
        return root;
    }
}
