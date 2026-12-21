using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PcSaglik.Core.Ergonomics;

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
                new("Molaya başla", ReminderOutcome.Done, true, "break"),
                new("10 dk ertele", ReminderOutcome.Snoozed, false, ""),
                new("Atla", ReminderOutcome.Skipped, false, ""),
            ],
            ReminderKind.Night =>
            [
                new("Gece ışığını aç", ReminderOutcome.Done, true, "nightlight"),
                new("Ertele", ReminderOutcome.Snoozed, false, ""),
                new("Kapat", ReminderOutcome.Skipped, false, ""),
            ],
            _ =>
            [
                new(request.Kind == ReminderKind.Water ? "İçtim" : "Yaptım", ReminderOutcome.Done, true, ""),
                new("Ertele", ReminderOutcome.Snoozed, false, ""),
                new("Atla", ReminderOutcome.Skipped, false, ""),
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

    [RelayCommand]
    private void Choose(PopupButton button)
    {
        Selected = button;
        CloseRequested?.Invoke();
    }
}
