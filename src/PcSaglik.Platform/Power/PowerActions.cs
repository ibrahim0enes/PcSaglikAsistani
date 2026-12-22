using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using PcSaglik.Core.Settings;
using static PcSaglik.Platform.Power.PowerNative;
using PcSaglik.Core.Localization;

namespace PcSaglik.Platform.Power;

/// <summary>Bu bilgisayarın desteklediği güç durumları.</summary>
public sealed record PowerCapabilities(bool S3Sleep, bool Hibernate, bool ModernStandby)
{
    public static readonly PowerCapabilities Unknown = new(true, true, false);
}

/// <summary>
/// Güç işlemlerini uygular. KESİNLİKLE zorla kapatma yapılmaz:
/// - Kapat: ExitWindowsEx(EWX_SHUTDOWN | EWX_POWEROFF) — EWX_FORCE yok. Kaydedilmemiş belgesi olan uygulamalar Windows'un
///   "Bu uygulama kapanmayı engelliyor" ekranını gösterir ve kapanma durur.
/// - Uyku / Hazırda Beklet: açık uygulamalar ve belgeler olduğu gibi korunur (veri kaybı olmaz).
/// - Modern Bekleme (S0) kullanan bilgisayarlarda klasik uyku (S3) yoktur; ekran kapatılarak Windows'un kendi bekleme
///   moduna geçmesi sağlanır.
/// </summary>
public sealed class PowerActions(ILogger<PowerActions> log)
{
    private PowerCapabilities? _caps;

    public PowerCapabilities Capabilities => _caps ??= ReadCapabilities();

    /// <summary>İşlem bu bilgisayarda kullanılabilir mi? Değilse Türkçe nedeni.</summary>
    public (bool Available, string? Note) Availability(PowerAction action)
    {
        var c = Capabilities;
        return action switch
        {
            PowerAction.Sleep when c.S3Sleep => (true, null),
            PowerAction.Sleep when c.ModernStandby => (true,
                L.T("Bu bilgisayar Modern Bekleme kullanıyor: uyku, ekran kapatılarak Windows'un bekleme moduna geçmesiyle yapılır.")),
            PowerAction.Sleep => (false, L.T("Bu bilgisayarda uyku modu desteklenmiyor.")),
            PowerAction.Hibernate when c.Hibernate => (true, null),
            PowerAction.Hibernate => (false,
                L.T("Hazırda bekletme bu bilgisayarda kapalı. Windows ayarlarından (yönetici: powercfg /hibernate on) açılabilir; uygulama sistem ayarını değiştirmez.")),
            _ => (true, L.T("Kapatma zorlanmaz: kaydedilmemiş belgesi olan uygulamalar kapanmayı durdurabilir.")),
        };
    }

    /// <summary>İşlemi uygular. Başarılıysa (true, açıklama), değilse (false, hata).</summary>
    public (bool Ok, string Message) Execute(PowerAction action)
    {
        try
        {
            var (available, note) = Availability(action);
            if (!available) return (false, note ?? L.T("İşlem desteklenmiyor"));
            EnableShutdownPrivilege();

            switch (action)
            {
                case PowerAction.Shutdown:
                    if (!ExitWindowsEx(EWX_SHUTDOWN | EWX_POWEROFF, SHTDN_REASON_FLAG_PLANNED))
                        return (false, L.T("Kapatma başlatılamadı: ") + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                    return (true, L.T("Kapatma başlatıldı (zorlamasız)"));

                case PowerAction.Hibernate:
                    // SetSuspendState bilgisayar uyanana kadar döner; çağıran iş parçacığı arka planda olmalıdır.
                    if (!SetSuspendState(hibernate: true, force: false, wakeupEventsDisabled: false))
                        return (false, L.T("Hazırda bekletme başarısız: ") + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                    return (true, L.T("Hazırda bekletildi"));

                default:
                    if (Capabilities.S3Sleep)
                    {
                        if (!SetSuspendState(hibernate: false, force: false, wakeupEventsDisabled: false))
                            return (false, L.T("Uyku başarısız: ") + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                        return (true, L.T("Uyku moduna geçildi"));
                    }
                    // Modern Bekleme: ekranı kapat; Windows bekleme moduna geçer.
                    if (!PostMessage(HWND_BROADCAST, WM_SYSCOMMAND, SC_MONITORPOWER, MONITOR_OFF))
                        return (false, L.T("Ekran kapatılamadı: ") + new Win32Exception(Marshal.GetLastWin32Error()).Message);
                    return (true, L.T("Ekran kapatıldı; Modern Bekleme'ye geçiliyor"));
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Güç işlemi uygulanamadı: {Action}", action);
            return (false, ex.Message);
        }
    }

    private static void EnableShutdownPrivilege()
    {
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token)) return;
        try
        {
            if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out var luid)) return;
            var tp = new TOKEN_PRIVILEGES { Count = 1, Luid = luid, Attributes = SE_PRIVILEGE_ENABLED };
            AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally { CloseHandle(token); }
    }

    private PowerCapabilities ReadCapabilities()
    {
        // SYSTEM_POWER_CAPABILITIES: yalnızca ilk alanlar okunur (BOOLEAN = 1 bayt).
        const int SystemS3 = 5, SystemS4 = 6, HiberFilePresent = 8, AoAc = 20;
        var buf = Marshal.AllocHGlobal(256);
        try
        {
            for (var i = 0; i < 256; i++) Marshal.WriteByte(buf, i, 0);
            if (!GetPwrCapabilities(buf)) return PowerCapabilities.Unknown;
            var caps = new PowerCapabilities(
                S3Sleep: Marshal.ReadByte(buf, SystemS3) != 0,
                Hibernate: Marshal.ReadByte(buf, SystemS4) != 0 && Marshal.ReadByte(buf, HiberFilePresent) != 0,
                ModernStandby: Marshal.ReadByte(buf, AoAc) != 0);
            log.LogInformation("Güç özellikleri: {Caps}", caps);
            return caps;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Güç özellikleri okunamadı");
            return PowerCapabilities.Unknown;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}
