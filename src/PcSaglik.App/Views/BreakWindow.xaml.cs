using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.Views;

/// <summary>Mola penceresi: geri sayım ve her 10 saniyede bir değişen esneme adımları.</summary>
public partial class BreakWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DateTime _end;
    private readonly TimeSpan _duration;
    private bool _finished;

    /// <summary>Mola süre dolmadan kullanıcı tarafından bitirildi.</summary>
    public bool EndedEarly { get; private set; }

    public BreakWindow(TimeSpan duration)
    {
        InitializeComponent();
        ScreenFit.KeepInside(this);
        _duration = duration;
        _end = DateTime.Now + duration;
        Disclaimer.Text = ReminderContent.MedicalDisclaimer;
        _timer.Tick += (_, _) => Update();
        Loaded += (_, _) =>
        {
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
            Update();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
    }

    private void Update()
    {
        var left = _end - DateTime.Now;
        if (left <= TimeSpan.Zero)
        {
            if (_finished) return;
            _finished = true;
            Countdown.Text = "00:00";
            Progress.Value = 1;
            Header.Text = L.T("Mola tamamlandı");
            Step.Text = L.T("Harika! Dinlenmiş gözler ve gevşemiş kaslarla devam edebilirsin.");
            EndButton.Content = L.T("Kapat");
            // 15 sn sonra kendiliğinden kapan.
            var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            close.Tick += (_, _) => { close.Stop(); Close(); };
            close.Start();
            return;
        }
        Countdown.Text = $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
        Progress.Value = 1 - left.TotalSeconds / _duration.TotalSeconds;
        var elapsed = _duration - left;
        var steps = ReminderContent.StretchGuide;
        Step.Text = steps[(int)(elapsed.TotalSeconds / 10) % steps.Count];
    }

    private void OnEnd(object sender, RoutedEventArgs e)
    {
        EndedEarly = !_finished;
        Close();
    }
}
