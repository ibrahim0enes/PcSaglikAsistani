using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.Core.Jobs;
using PcSaglik.Core.Models;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;
using PcSaglik.Platform.Jobs;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.ViewModels;

/// <summary>"İş bitince uyut" listesindeki aday uygulama.</summary>
public sealed class JobCandidate(BusyProcess p)
{
    private static CultureInfo Tr => L.Culture;

    public BusyProcess Process { get; } = p;
    public string Title { get; } = p.Description;
    public string Subtitle { get; } =
        $"{p.Name}.exe" + (p.Kind is { } k ? " • " + JobApps.KindName(k) : "") + (p.ProcessCount > 1 ? L.F($" • {p.ProcessCount} işlem") : "");
    public string Activity { get; } =
        L.F($"İşlemci %{p.CpuCorePercent.ToString("0", Tr)} (tek çekirdek) • dosya/ağ {Format.Rate(p.IoBytesPerSec)}") +
        (p.GpuPercent >= 1 ? L.F($" • ekran kartı %{p.GpuPercent.ToString("0", Tr)}") : "");
    public bool IsAi { get; } = p.Kind == JobAppKind.Ai;
}

/// <summary>"İş bitince uyut" başlatma penceresi.</summary>
public sealed partial class JobWatchViewModel : ObservableObject
{
    private readonly JobWatchService _service;

    public JobWatchViewModel(JobWatchService service)
    {
        _service = service;
        Actions = Enum.GetValues<PowerAction>().Select(a =>
        {
            var (ok, note) = service.Power.Availability(a);
            return new PowerActionOption(a, ok ? PowerText.ActionName(a) : PowerText.ActionName(a) + L.T(" (kullanılamıyor)"), ok, note);
        }).ToList();
        SelectedAction = Actions.FirstOrDefault(a => a.Value == service.Settings.Action && a.Available)
                         ?? Actions.First(a => a.Value == PowerAction.Sleep);
        _ = RefreshAsync();
    }

    /// <summary>Pencereyi kapat (true: izleme başladı).</summary>
    public event Action<bool>? CloseRequested;

    public ObservableCollection<JobCandidate> Candidates { get; } = [];
    public IReadOnlyList<PowerActionOption> Actions { get; }

    [ObservableProperty] public partial JobCandidate? Selected { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; }
    [ObservableProperty] public partial bool HasNoCandidates { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Explanation))] public partial bool ModeProcess { get; set; } = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Explanation))] public partial bool ModeFolder { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Explanation))] public partial bool ModeSystem { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Explanation))] public partial bool FinishOnExit { get; set; }
    [ObservableProperty] public partial string FolderPath { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Explanation))] public partial PowerActionOption SelectedAction { get; set; }
    [ObservableProperty] public partial bool Simulated { get; set; }

    /// <summary>Seçilen ayarların düz yazı özeti.</summary>
    public string Explanation
    {
        get
        {
            var quiet = _service.Settings.QuietMinutes;
            var when = ModeFolder ? L.F($"klasöre {quiet} dk boyunca hiçbir dosya yazılmayınca")
                : ModeSystem ? L.F($"bilgisayar {quiet} dk boyunca sakin kalınca (indirme, kopyalama, işlemci ve ekran kartı)")
                : FinishOnExit ? L.T("uygulama ve başlattığı tüm alt işlemler kapanınca")
                : L.F($"uygulama ve alt işlemleri {quiet} dk boyunca işlemci, dosya/ağ ve ekran kartı kullanmayınca");
            var action = L.InSentence(PowerText.ActionName(SelectedAction.Value));
            return L.F($"İş sürerken bilgisayar uyumaz (ekran kapanabilir). İş, {when} bitmiş sayılır. Sonra {_service.Settings.CountdownSeconds} sn'lik " +
                   $"iptal edilebilir bir uyarı gösterilir ve {action} uygulanır. O sırada bilgisayarı kullanıyorsan uyarı {_service.Settings.PresentCountdownMinutes} dk sürer; tek tıkla iptal edebilirsin.");
        }
    }

    /// <summary>Ayarlar pencere açıkken değişmiş olabilir: özeti yeniden hesaplat.</summary>
    public void RefreshExplanation() => OnPropertyChanged(nameof(Explanation));

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading) return;
        IsLoading = true;
        Error = null;
        var keep = Selected?.Process.RootPid;
        try
        {
            var list = await _service.FindCandidatesAsync();
            Candidates.Clear();
            foreach (var p in list) Candidates.Add(new JobCandidate(p));
            Selected = Candidates.FirstOrDefault(c => c.Process.RootPid == keep) ?? Candidates.FirstOrDefault();
            HasNoCandidates = Candidates.Count == 0;
        }
        catch (Exception ex)
        {
            Error = L.T("Uygulamalar okunamadı: ") + ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void BrowseFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = L.T("İşin çıktı dosyalarını yazdığı klasörü seçin") };
        if (Directory.Exists(FolderPath)) dlg.InitialDirectory = FolderPath;
        if (dlg.ShowDialog() == true) FolderPath = dlg.FolderName;
    }

    [RelayCommand]
    private void Start()
    {
        Error = null;
        if (!SelectedAction.Available)
        {
            Error = SelectedAction.Note ?? L.T("Bu işlem bu bilgisayarda kullanılamıyor.");
            return;
        }
        JobTarget target;
        if (ModeFolder)
        {
            if (!Directory.Exists(FolderPath)) { Error = L.T("Önce izlenecek klasörü seçin."); return; }
            var folderName = Path.GetFileName(FolderPath.TrimEnd('\\'));
            target = new JobTarget(JobFinishMode.FolderQuiet, L.T("Klasör: ") + (folderName.Length > 0 ? folderName : FolderPath),
                FolderPath: FolderPath);
        }
        else if (ModeSystem)
        {
            target = new JobTarget(JobFinishMode.SystemQuiet, L.T("Tüm sistem"));
        }
        else
        {
            if (Selected is not { } c) { Error = L.T("Listeden izlenecek uygulamayı seçin."); return; }
            target = new JobTarget(FinishOnExit ? JobFinishMode.ProcessExit : JobFinishMode.ProcessQuiet,
                c.Title.Equals(c.Process.Name, StringComparison.OrdinalIgnoreCase) ? c.Title : $"{c.Title} ({c.Process.Name})",
                c.Process.RootPid);
        }

        if (_service.StartJob(new JobRequest(target, SelectedAction.Value, Simulated)) is { } error)
        {
            Error = error;
            return;
        }
        CloseRequested?.Invoke(true);
    }

    [RelayCommand] private void Cancel() => CloseRequested?.Invoke(false);
}
