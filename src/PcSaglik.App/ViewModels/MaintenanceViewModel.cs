using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.App.Services;
using PcSaglik.Core.Analysis;
using PcSaglik.Core.Models;
using PcSaglik.Platform.Analysis;
using WpfUiMessageBox = Wpf.Ui.Controls.MessageBox;
using WpfUiMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.ViewModels;

/// <summary>Bir öneri kartının görünümü.</summary>
public sealed record RecommendationCard(Recommendation Item)
{
    public string Title => Item.Title;
    public string What => Item.What;
    public string Why => Item.Why;
    public string How => Item.How;
    public string RiskText => Item.RiskText;
    public StatusLevel Level => Item.Level;
    public string PriorityText => Item.Priority switch
    {
        RecommendationPriority.Critical => L.T("Öncelik: Acil"),
        RecommendationPriority.High => L.T("Öncelik: Yüksek"),
        RecommendationPriority.Medium => L.T("Öncelik: Orta"),
        RecommendationPriority.Low => L.T("Öncelik: Düşük"),
        _ => L.T("Bilgi"),
    };
    public string RiskBadge => Item.Risk switch
    {
        ActionRisk.None => L.T("Risk: Yok"),
        ActionRisk.Low => L.T("Risk: Düşük"),
        ActionRisk.Medium => L.T("Risk: Orta"),
        _ => L.T("Risk: Yüksek"),
    };
    public StatusLevel RiskLevel => Item.Risk switch
    {
        ActionRisk.None or ActionRisk.Low => StatusLevel.Good,
        ActionRisk.Medium => StatusLevel.Warning,
        _ => StatusLevel.Critical,
    };
    public bool HasAction => Item.Action != MaintenanceActionKind.None && Item.ActionLabel is not null;
    public bool IsSafeAction => Item.Action is MaintenanceActionKind.CleanTemp or MaintenanceActionKind.EmptyRecycleBin;
}

public sealed record MaintenanceEventRow(string Time, string Text);

/// <summary>
/// Bakım ekranı: öncelik sırasına göre öneriler (Ne? Neden? Nasıl? Risk) ve onaylı tek tık işlemler.
/// Kayıt defteri veya sistem dosyalarına dokunan hiçbir işlem yoktur.
/// </summary>
public sealed partial class MaintenanceViewModel : PageViewModel
{
    private readonly SystemAnalysisService _analysis;
    private readonly SettingsService _settings;
    private readonly ToastNotifier _toast;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer;

    public MaintenanceViewModel(SystemAnalysisService analysis, SettingsService settings, ToastNotifier toast)
    {
        _analysis = analysis;
        _settings = settings;
        _toast = toast;
        _analysis.Changed += OnChanged;
        // Disk doluluğu ve çalışma süresi canlı ölçümden gelir: dakikada bir yenile.
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        Refresh();
        if (_analysis.LastScan is null && !_analysis.IsScanning) _ = _analysis.ScanAsync(force: false);
    }

    [ObservableProperty] public partial IReadOnlyList<RecommendationCard> Cards { get; set; } = [];
    [ObservableProperty] public partial bool HasNoCards { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial bool IsScanning { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string StatusMessage { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<MaintenanceEventRow> Events { get; set; } = [];
    [ObservableProperty] public partial bool HasEvents { get; set; }

    private void OnChanged() => _dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        IsScanning = _analysis.IsScanning;
        var recs = _analysis.GetRecommendations();
        Cards = recs.Select(r => new RecommendationCard(r)).ToList();
        HasNoCards = Cards.Count == 0 && _analysis.LastScan is not null;
        Summary = IsScanning ? L.T("Sistem taranıyor…") :
            _analysis.LastScan is { } at
                ? (recs.Count == 0 ? L.T("Şu an önerilecek bakım yok.") : L.F($"{recs.Count} öneri, önceliğe göre sıralı.")) + L.F($" Son tarama: {at:dd.MM HH:mm}")
                : L.T("Henüz taranmadı.");
        Events = _analysis.RecentEvents(8).Select(e => new MaintenanceEventRow(e.At.ToString(L.T("dd.MM HH:mm")),
            (e.Action switch
            {
                MaintenanceActionKind.CleanTemp => L.F($"Geçici dosyalar: {e.Items:N0} dosya, {Format.Bytes(e.Bytes)} açıldı"),
                MaintenanceActionKind.EmptyRecycleBin => L.F($"Geri Dönüşüm Kutusu: {e.Items:N0} öğe, {Format.Bytes(e.Bytes)} açıldı"),
                _ => e.Action.ToString(),
            }) + (string.IsNullOrEmpty(e.Detail) ? "" : $" ({e.Detail})"))).ToList();
        HasEvents = Events.Count > 0;
    }

    [RelayCommand]
    private Task Scan()
    {
        StatusMessage = "";
        return _analysis.ScanAsync(force: true);
    }

    [RelayCommand]
    private async Task RunAction(RecommendationCard? card)
    {
        if (card is null || IsBusy) return;
        var r = card.Item;
        switch (r.Action)
        {
            case MaintenanceActionKind.OpenSettings:
                OpenSettingsPage(r.ActionTarget);
                break;
            case MaintenanceActionKind.CleanTemp:
                await CleanTempAsync();
                break;
            case MaintenanceActionKind.EmptyRecycleBin:
                await EmptyRecycleBinAsync();
                break;
        }
    }

    private void OpenSettingsPage(string? uri)
    {
        // Yalnızca Windows Ayarlar sayfaları açılır; hiçbir ayar değiştirilmez.
        if (uri is null || !uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase)) return;
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch (Exception ex) { StatusMessage = L.T("Ayarlar açılamadı: ") + ex.Message; }
    }

    private async Task CleanTempAsync()
    {
        var c = _analysis.Facts.Cleanup;
        var days = _settings.Current.Maintenance.TempMinAgeDays;
        var confirm = await new WpfUiMessageBox
        {
            Title = L.T("Geçici dosyaları temizle"),
            Content = (c is null
                          ? L.F($"Geçici klasörünüzdeki (%TEMP%) {days} günden eski dosyalar silinecek.")
                          : L.F($"Geçici klasörünüzdeki (%TEMP%) {days} günden eski {c.TempFiles:N0} dosya (yaklaşık {Format.Bytes(c.TempBytes)}) silinecek.")) +
                      "\n\n" + L.T(
                      "• Şu an kullanımda olan dosyalar atlanır.\n" +
                      "• Windows klasörlerine, programlara ve belgelerinize dokunulmaz.\n" +
                      "• Silinen dosyalar Geri Dönüşüm Kutusu'na gitmez.\n\nDevam edilsin mi?"),
            PrimaryButtonText = L.T("Temizle"),
            CloseButtonText = L.T("Vazgeç"),
            MaxWidth = 560,
        }.ShowDialogAsync();
        if (confirm != WpfUiMessageBoxResult.Primary) return;

        IsBusy = true;
        StatusMessage = L.T("Geçici dosyalar temizleniyor…");
        try
        {
            var res = await _analysis.CleanTempAsync();
            StatusMessage = res.Error ?? L.F($"{res.DeletedFiles:N0} dosya silindi, {Format.Bytes(res.FreedBytes)} yer açıldı.") +
                (res.SkippedFiles > 0 ? L.F($" {res.SkippedFiles:N0} dosya kullanımda veya korumalı olduğu için atlandı.") : "");
            _toast.ShowInfo(L.T("Geçici dosyalar temizlendi"), StatusMessage);
        }
        finally { IsBusy = false; }
    }

    private async Task EmptyRecycleBinAsync()
    {
        var c = _analysis.Facts.Cleanup;
        var confirm = await new WpfUiMessageBox
        {
            Title = L.T("Geri Dönüşüm Kutusu'nu boşalt"),
            Content = (c is null
                              ? L.T("Geri Dönüşüm Kutusu'ndaki tüm öğeler KALICI OLARAK silinecek.")
                              : L.F($"Geri Dönüşüm Kutusu'ndaki {c.RecycleBinItems:N0} öğe ({Format.Bytes(c.RecycleBinBytes)}) KALICI OLARAK silinecek.")) +
                      " " + L.T("Bu işlem geri alınamaz.\n\nEmin değilseniz önce Geri Dönüşüm Kutusu'nu açıp içine bakın."),
            PrimaryButtonText = L.T("Kalıcı olarak boşalt"),
            SecondaryButtonText = L.T("Önce içine bak"),
            CloseButtonText = L.T("Vazgeç"),
            MaxWidth = 560,
        }.ShowDialogAsync();
        if (confirm == WpfUiMessageBoxResult.Secondary)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); }
            catch (Exception ex) { StatusMessage = L.T("Geri Dönüşüm Kutusu açılamadı: ") + ex.Message; }
            return;
        }
        if (confirm != WpfUiMessageBoxResult.Primary) return;

        IsBusy = true;
        StatusMessage = L.T("Geri Dönüşüm Kutusu boşaltılıyor…");
        try
        {
            var res = await _analysis.EmptyRecycleBinAsync();
            StatusMessage = res.Error ?? L.F($"Geri Dönüşüm Kutusu boşaltıldı: {res.DeletedFiles:N0} öğe, {Format.Bytes(res.FreedBytes)} yer açıldı.");
            _toast.ShowInfo(L.T("Geri Dönüşüm Kutusu boşaltıldı"), StatusMessage);
        }
        finally { IsBusy = false; }
    }

    public override void Dispose()
    {
        _analysis.Changed -= OnChanged;
        _timer.Stop();
    }
}
