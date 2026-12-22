using PcSaglik.Core.Localization;

using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Toolkit.Uwp.Notifications;
using PcSaglik.Core.Ergonomics;
using Windows.UI.Notifications;

namespace PcSaglik.App.Services;

/// <summary>
/// Windows toast bildirimleri. Düğmeler (Yaptım / Ertele / Atla) arka planda etkinleşir ve <see cref="Responded"/>
/// olayıyla bildirilir. Windows "Odaklanma / Rahatsız etmeyin" açıksa bildirimler Windows tarafından sessize alınır.
/// </summary>
public sealed class ToastNotifier(ILogger<ToastNotifier> log)
{
    /// <summary>Kullanıcı bir düğmeye bastı veya bildirimi kapattı (arka plan iş parçacığı).</summary>
    public event Action<ReminderKind, ReminderOutcome, double>? Responded;
    /// <summary>Bildirimin gövdesine veya "aç" düğmesine tıklandı: pencereyi (varsa ilgili sayfayla) aç.</summary>
    public event Action<string?>? OpenRequested;

    public bool IsAvailable { get; private set; }

    public void Initialize()
    {
        try
        {
            ToastNotificationManagerCompat.OnActivated += OnActivated;
            IsAvailable = true;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Windows bildirimleri kullanılamıyor; uygulama içi bildirim kullanılacak");
        }
    }

    private void OnActivated(ToastNotificationActivatedEventArgsCompat e)
    {
        try
        {
            var args = ToastArguments.Parse(e.Argument);
            if (!args.TryGetValue("action", out var action)) return;
            if (action == "open") { OpenRequested?.Invoke(args.TryGetValue("page", out var page) ? page : null); return; }
            if (!args.TryGetValue("kind", out var kindText) || !Enum.TryParse<ReminderKind>(kindText, out var kind)) return;
            var tier = args.TryGetValue("tier", out var t) ? double.Parse(t, CultureInfo.InvariantCulture) : 0;
            var outcome = action switch
            {
                "snooze" => ReminderOutcome.Snoozed,
                "skip" => ReminderOutcome.Skipped,
                _ => ReminderOutcome.Done,
            };
            Responded?.Invoke(kind, outcome, tier);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Bildirim yanıtı işlenemedi");
        }
    }

    public bool Show(ReminderRequest r, ReminderText text)
    {
        if (!IsAvailable) return false;
        try
        {
            var kind = r.Kind.ToString();
            var tier = r.Tier.ToString(CultureInfo.InvariantCulture);
            ToastButton Btn(string label, string action) => new ToastButton()
                .SetContent(label)
                .AddArgument("action", action)
                .AddArgument("kind", kind)
                .AddArgument("tier", tier)
                .SetBackgroundActivation();

            var b = new ToastContentBuilder()
                .AddArgument("action", "open")
                .AddText(text.Title)
                .AddText(text.Message);
            if (text.Tips.Count > 0) b.AddText(text.Tips[0]);

            switch (r.Kind)
            {
                case ReminderKind.Break:
                    b.AddButton(Btn(L.T("Molaya başla"), "break")).AddButton(Btn(L.T("10 dk ertele"), "snooze")).AddButton(Btn(L.T("Atla"), "skip"));
                    break;
                case ReminderKind.Night:
                    b.AddButton(new ToastButton().SetContent(L.T("Gece ışığı ayarları")).SetProtocolActivation(new Uri("ms-settings:nightlight")))
                     .AddButton(Btn(L.T("Ertele"), "snooze"));
                    break;
                case ReminderKind.Water:
                    b.AddButton(Btn(L.T("İçtim"), "done")).AddButton(Btn(L.T("Ertele"), "snooze"));
                    break;
                default:
                    b.AddButton(Btn(L.T("Yaptım"), "done")).AddButton(Btn(L.T("Ertele"), "snooze")).AddButton(Btn(L.T("Atla"), "skip"));
                    break;
            }

            b.Show(toast =>
            {
                toast.ExpirationTime = DateTimeOffset.Now.AddMinutes(15);
                toast.Dismissed += (_, a) =>
                {
                    var outcome = a.Reason == ToastDismissalReason.UserCanceled ? ReminderOutcome.Skipped : ReminderOutcome.Ignored;
                    if (a.Reason != ToastDismissalReason.ApplicationHidden) Responded?.Invoke(r.Kind, outcome, r.Tier);
                };
            });
            return true;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Toast bildirimi gösterilemedi");
            IsAvailable = false;
            return false;
        }
    }

    /// <summary>
    /// Bilgi bildirimi (ör. otomatik kapatma test sonucu, kullanım sınırı). <paramref name="page"/> verilirse tıklanınca
    /// o sayfa açılır ve isteğe bağlı bir "aç" düğmesi eklenir. Gösterilemezse false.
    /// </summary>
    public bool ShowInfo(string title, string message, string? page = null, string? openButton = null)
    {
        if (!IsAvailable) return false;
        try
        {
            var b = new ToastContentBuilder()
                .AddArgument("action", "open")
                .AddText(title)
                .AddText(message);
            if (page is not null) b.AddArgument("page", page);
            if (page is not null && openButton is not null)
                b.AddButton(new ToastButton().SetContent(openButton).AddArgument("action", "open").AddArgument("page", page).SetBackgroundActivation())
                 .AddButton(new ToastButton().SetContent(L.T("Kapat")).SetDismissActivation());
            b.Show(toast => toast.ExpirationTime = DateTimeOffset.Now.AddHours(page is null ? 1 : 12));
            return true;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Bilgi bildirimi gösterilemedi");
            return false;
        }
    }

    /// <summary>Kaldırma sırasında Windows'taki bildirim kaydını temizler.</summary>
    public static void Uninstall()
    {
        try { ToastNotificationManagerCompat.Uninstall(); } catch { /* yoksay */ }
    }
}
