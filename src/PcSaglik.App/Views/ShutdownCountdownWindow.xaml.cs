using System.Media;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcSaglik.Core.Power;
using PcSaglik.Core.Settings;
using PcSaglik.Platform.Power;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Views;

public enum CountdownResult { Cancel, Snooze, ExecuteNow, Expired, Closed }

/// <summary>
/// Otomatik kapatma öncesi büyük uyarı penceresi: geri sayım, neden açıklaması, açık belge uyarısı ve
/// [İptal] [Ertele] [Şimdi uygula] düğmeleri. Sonuç <see cref="Completed"/> ile yalnızca bir kez bildirilir.
/// </summary>
public partial class ShutdownCountdownWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly CountdownInfo _info;
    private bool _completed;

    public event Action<CountdownResult>? Completed;

    public ShutdownCountdownWindow(CountdownInfo info, IReadOnlyList<OpenDocumentApp> docs, int snoozeMinutes, bool activate = true)
    {
        InitializeComponent();
        ScreenFit.KeepInside(this);
        ShowActivated = activate; // kullanıcı yazı yazıyor olabilir: false ise odak çalınmaz, pencere yine en üstte görünür
        _info = info;
        Header.Text = PowerText.WillHappen(info.Action);
        Reason.Text = info.Reason;
        SnoozeButton.Content = L.F($"{snoozeMinutes} dk ertele");
        NowButton.Content = info.Simulated ? L.T("Şimdi uygula (test)") : L.F($"Şimdi {L.InSentence(PowerText.ActionName(info.Action))}");
        if (info.Simulated)
        {
            TestBadge.Visibility = Visibility.Visible;
            TestNote.Visibility = Visibility.Visible;
        }

        if (docs.Count > 0)
        {
            DocsPanel.Visibility = Visibility.Visible;
            DocsList.Text = string.Join(", ", docs.Select(d => d.HasUnsavedMarker ? L.F($"{d.Name} (kaydedilmemiş değişiklik görünüyor)") : d.Name));
            DocsAdvice.Text = info.Action == PowerAction.Shutdown
                ? L.T("Kapatma zorlanmaz: kaydedilmemiş belgesi olan uygulamalar kapanmayı durdurur ve Windows kaydetmenizi ister. Yine de önce kaydetmeniz önerilir.")
                : L.T("Uyku ve hazırda bekletmede açık belgeler korunur; yine de önce kaydetmeniz önerilir (ör. pil biterse).");
        }

        _timer.Tick += (_, _) => Update();
        Loaded += (_, _) =>
        {
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
            try { SystemSounds.Exclamation.Play(); } catch { /* ses yoksa sorun değil */ }
            Update();
            _timer.Start();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            Finish(CountdownResult.Closed);
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
    }

    private void Update()
    {
        var total = (_info.Deadline - _info.StartedAt).TotalSeconds;
        var left = _info.Deadline - DateTime.Now;
        if (left <= TimeSpan.Zero)
        {
            Countdown.Text = "0";
            CountdownUnit.Text = L.T("saniye");
            Progress.Value = 1;
            Finish(CountdownResult.Expired);
            Close();
            return;
        }
        var seconds = (int)Math.Ceiling(left.TotalSeconds);
        Countdown.Text = seconds > 120 ? $"{seconds / 60}:{seconds % 60:00}" : seconds.ToString();
        CountdownUnit.Text = seconds > 120 ? L.T("dakika") : L.T("saniye");
        Progress.Value = total <= 0 ? 1 : 1 - left.TotalSeconds / total;
    }

    private void OnCancel(object sender, RoutedEventArgs e) { Finish(CountdownResult.Cancel); Close(); }
    private void OnSnooze(object sender, RoutedEventArgs e) { Finish(CountdownResult.Snooze); Close(); }
    private void OnNow(object sender, RoutedEventArgs e) { Finish(CountdownResult.ExecuteNow); Close(); }

    /// <summary>İşlem başka yoldan uygulandı/iptal edildi: sonuç bildirmeden kapat.</summary>
    public void CloseSilently()
    {
        _completed = true;
        Close();
    }

    private void Finish(CountdownResult result)
    {
        if (_completed) return;
        _completed = true;
        Completed?.Invoke(result);
    }
}
