using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.Core.Ergonomics;
using PcSaglik.Core.Localization;

namespace PcSaglik.App.ViewModels;

public sealed record PopupButton(string Label, ReminderOutcome Outcome, bool IsPrimary, string Action);

/// <summary>Uygulama içi hatırlatma penceresinin içeriği.</summary>
public sealed partial class ReminderPopupViewModel : ObservableObject
{
    public ReminderPopupViewModel(ReminderRequest request, ReminderText text)
    {
        Request = request;
        Title = text.Title;
        Message = text.Message;
        Tips = text.Tips;
        Consequences = text.Consequences;
        StretchSteps = text.ShowStretchGuide ? ReminderContent.StretchGuide : [];
        ShowDisclaimer = text.Consequences.Count > 0 || text.ShowStretchGuide;
        Buttons = request.Kind switch
        {
            ReminderKind.Break or ReminderKind.LongUse =>
            [
                new(L.T("Molaya başla"), ReminderOutcome.Done, true, "break"),
                new(L.T("10 dk ertele"), ReminderOutcome.Snoozed, false, ""),
                new(L.T("Atla"), ReminderOutcome.Skipped, false, ""),
            ],
            ReminderKind.Night =>
            [
                new(L.T("Gece ışığını aç"), ReminderOutcome.Done, true, "nightlight"),
                new(L.T("Ertele"), ReminderOutcome.Snoozed, false, ""),
                new(L.T("Kapat"), ReminderOutcome.Skipped, false, ""),
            ],
            _ =>
            [
                new(request.Kind == ReminderKind.Water ? L.T("İçtim") : L.T("Yaptım"), ReminderOutcome.Done, true, ""),
                new(L.T("Ertele"), ReminderOutcome.Snoozed, false, ""),
                new(L.T("Atla"), ReminderOutcome.Skipped, false, ""),
            ],
        };
    }

    public ReminderRequest Request { get; }
    public string Title { get; }
    public string Message { get; }
    public IReadOnlyList<string> Tips { get; }
    public IReadOnlyList<string> Consequences { get; }
    public IReadOnlyList<string> StretchSteps { get; }
    public bool HasConsequences => Consequences.Count > 0;
    public bool HasStretch => StretchSteps.Count > 0;
    public bool ShowDisclaimer { get; }
    public string Disclaimer => ReminderContent.MedicalDisclaimer;
    public IReadOnlyList<PopupButton> Buttons { get; }
    public bool IsRich => HasConsequences || HasStretch;

    /// <summary>Kullanıcının seçtiği düğme (pencere kapanınca okunur). null → yanıt verilmedi.</summary>
    public PopupButton? Selected { get; private set; }

    public event Action? CloseRequested;

    /// <summary>X düğmesi ve Esc: "Atla" ile aynı.</summary>
    [RelayCommand]
    private void Dismiss() => Choose(Buttons.First(b => b.Outcome == ReminderOutcome.Skipped));

    [RelayCommand]
    private void Choose(PopupButton button)
    {
        Selected = button;
        CloseRequested?.Invoke();
    }
}
