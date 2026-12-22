using PcSaglik.Core.Localization;

using System.Diagnostics;
using System.Management;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using PcSaglik.Core.Analysis;
using PcSaglik.Platform.SystemIntegration;

namespace PcSaglik.Platform.Analysis;

/// <summary>
/// Yavaş değişen sistem bilgilerini okur: disk sağlığı, pil, başlangıç uygulamaları, Windows Update, sürücüler.
/// Tüm okumalar salt okunurdur ve yönetici izni gerektirmez. Her yöntem kendi hatasını yakalar; hiçbiri istisna fırlatmaz.
/// Arka plan iş parçacığında çağrılmalıdır (bazıları 1–2 sn sürebilir).
/// </summary>
public sealed class SystemFactsCollector(ILogger<SystemFactsCollector> log)
{
    public (IReadOnlyList<PhysicalDiskInfo>? Disks, string? Error) ReadDisks()
    {
        try
        {
            var reliability = ReadReliability();
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, Size FROM MSFT_PhysicalDisk");
            var list = new List<PhysicalDiskInfo>();
            foreach (ManagementObject o in searcher.Get())
            {
                using (o)
                {
                    var id = o["DeviceId"]?.ToString() ?? "";
                    reliability.TryGetValue(id, out var rel);
                    list.Add(new PhysicalDiskInfo(
                        (o["FriendlyName"]?.ToString() ?? "Disk").Trim(),
                        Convert.ToInt32(o["MediaType"] ?? 0) switch { 3 => DiskMediaKind.Hdd, 4 => DiskMediaKind.Ssd, _ => DiskMediaKind.Unknown },
                        BusName(Convert.ToInt32(o["BusType"] ?? 0)),
                        Convert.ToInt32(o["HealthStatus"] ?? 5) switch { 0 => DiskHealth.Healthy, 1 => DiskHealth.Warning, 2 => DiskHealth.Unhealthy, _ => DiskHealth.Unknown },
                        Convert.ToInt64(o["Size"] ?? 0L),
                        rel.Wear, rel.Temp, rel.Hours));
                }
            }
            return (list, list.Count == 0 ? L.T("Fiziksel disk bulunamadı") : null);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Disk sağlığı okunamadı");
            return (null, L.T("Disk sağlığı okunamadı (Windows depolama hizmeti yanıt vermedi)"));
        }
    }

    /// <summary>Aşınma, sıcaklık, çalışma saati: Windows bunları yalnızca yöneticiye verir. Yetki yoksa boş döner.</summary>
    private Dictionary<string, (double? Wear, double? Temp, long? Hours)> ReadReliability()
    {
        var result = new Dictionary<string, (double?, double?, long?)>();
        if (!Elevation.IsElevated) return result;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, Wear, Temperature, PowerOnHours FROM MSFT_StorageReliabilityCounter");
            foreach (ManagementObject o in searcher.Get())
            {
                using (o)
                {
                    double? wear = o["Wear"] is { } w ? Convert.ToDouble(w) : null;
                    double? temp = o["Temperature"] is { } t && Convert.ToDouble(t) > 0 ? Convert.ToDouble(t) : null;
                    long? hours = o["PowerOnHours"] is { } h ? Convert.ToInt64(h) : null;
                    result[o["DeviceId"]?.ToString() ?? ""] = (wear, temp, hours);
                }
            }
        }
        catch (Exception ex) { log.LogDebug(ex, "Disk güvenilirlik sayaçları okunamadı"); }
        return result;
    }

    private static string BusName(int bus) => bus switch
    {
        7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC", 17 => "NVMe", 3 => "ATA", _ => "",
    };

    public (BatteryInfo? Battery, bool HasBattery, string? Error) ReadBattery()
    {
        int? charge = null;
        bool? onAc = null;
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT EstimatedChargeRemaining, BatteryStatus FROM Win32_Battery");
            var any = false;
            foreach (ManagementObject o in searcher.Get())
            {
                using (o)
                {
                    any = true;
                    if (o["EstimatedChargeRemaining"] is { } c) charge = Convert.ToInt32(c);
                    if (o["BatteryStatus"] is { } st) onAc = Convert.ToInt32(st) == 2;
                }
            }
            if (!any) return (null, false, null);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Win32_Battery okunamadı");
            return (null, false, null);
        }

        // Tasarım/tam şarj kapasitesini Windows'un kendi pil raporundan oku (yönetici gerektirmez, ~1 sn).
        var file = Path.Combine(Path.GetTempPath(), $"pcsaglik-battery-{Environment.ProcessId}.xml");
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), $"/batteryreport /xml /output \"{file}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = Process.Start(psi)!)
            {
                p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(20_000)) { try { p.Kill(); } catch { } return (null, true, L.T("Pil raporu zaman aşımına uğradı")); }
            }
            if (!File.Exists(file)) return (null, true, L.T("Pil raporu oluşturulamadı"));
            var doc = XDocument.Load(file);
            var bat = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Battery");
            if (bat is null) return (null, true, L.T("Pil raporunda pil bulunamadı"));
            long Val(string n) => long.TryParse(bat.Elements().FirstOrDefault(e => e.Name.LocalName == n)?.Value, out var v) ? v : 0;
            var cycles = (int)Val("CycleCount");
            return (new BatteryInfo(Val("DesignCapacity"), Val("FullChargeCapacity"), cycles > 0 ? cycles : null, charge, onAc), true, null);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Pil raporu okunamadı");
            return (null, true, L.T("Pil kapasitesi okunamadı"));
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    /// <summary>Windows ile başlayan uygulamalar (Görev Yöneticisi → Başlangıç ile aynı kaynaklar). Yalnızca okunur.</summary>
    public IReadOnlyList<StartupItem>? ReadStartup()
    {
        try
        {
            var list = new List<StartupItem>();
            ReadRun(Registry.CurrentUser, RunPath, Registry.CurrentUser, "Run", L.T("Kullanıcı"), list);
            ReadRun(Registry.LocalMachine, RunPath, Registry.LocalMachine, "Run", L.T("Tüm kullanıcılar"), list);
            ReadRun(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Registry.LocalMachine, "Run32", L.T("Tüm kullanıcılar (32 bit)"), list);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, L.T("Başlangıç klasörü"), list);
            ReadFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine, L.T("Başlangıç klasörü (tüm kullanıcılar)"), list);
            return list.Where(i => !i.Name.Equals(AutoStart.ValueName, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Başlangıç uygulamaları okunamadı");
            return null;
        }
    }

    private static void ReadRun(RegistryKey hive, string path, RegistryKey approvedHive, string approvedName, string location, List<StartupItem> list)
    {
        using var key = hive.OpenSubKey(path);
        if (key is null) return;
        using var approved = approvedHive.OpenSubKey(ApprovedPath + approvedName);
        foreach (var name in key.GetValueNames())
        {
            if (string.IsNullOrWhiteSpace(name) || key.GetValue(name) is not string cmd || string.IsNullOrWhiteSpace(cmd)) continue;
            list.Add(new StartupItem(name, cmd, location, IsApproved(approved, name)));
        }
    }

    private static void ReadFolder(string folder, RegistryKey approvedHive, string location, List<StartupItem> list)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        using var approved = approvedHive.OpenSubKey(ApprovedPath + "StartupFolder");
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var fileName = Path.GetFileName(file);
            if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(new StartupItem(Path.GetFileNameWithoutExtension(file), file, location, IsApproved(approved, fileName)));
        }
    }

    /// <summary>Görev Yöneticisi'nde "Devre dışı" yapılan öğelerin ilk baytı tektir (03). Kayıt yoksa etkindir.</summary>
    private static bool IsApproved(RegistryKey? approved, string name) =>
        approved?.GetValue(name) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0;

    public UpdateInfo ReadUpdates()
    {
        var reboot = false;
        try
        {
            using var k1 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var k2 = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            reboot = k1 is not null || k2 is not null;
        }
        catch (Exception ex) { log.LogDebug(ex, "Yeniden başlatma bayrağı okunamadı"); }

        object? session = null;
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session");
            if (type is null) return new UpdateInfo(null, null, reboot, L.T("Windows Update bileşeni bulunamadı"));
            session = Activator.CreateInstance(type);
            dynamic s = session!;
            dynamic searcher = s.CreateUpdateSearcher();
            int total = searcher.GetTotalHistoryCount();
            if (total <= 0) return new UpdateInfo(null, null, reboot);
            dynamic history = searcher.QueryHistory(0, Math.Min(total, 200));
            DateTime? last = null;
            string? lastTitle = null;
            foreach (dynamic e in history)
            {
                int op = e.Operation;          // 1 = kurulum
                int rc = e.ResultCode;         // 2 = başarılı, 3 = hatalarla başarılı
                if (op != 1 || (rc != 2 && rc != 3)) continue;
                string title = e.Title ?? "";
                if (!IsWindowsUpdate(title)) continue;
                DateTime date = e.Date;
                date = DateTime.SpecifyKind(date, DateTimeKind.Utc).ToLocalTime();
                if (last is null || date > last) { last = date; lastTitle = title; }
            }
            return new UpdateInfo(last, lastTitle, reboot);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Windows Update geçmişi okunamadı");
            return new UpdateInfo(null, null, reboot, L.T("Windows Update geçmişi okunamadı"));
        }
        finally
        {
            if (session is not null && System.Runtime.InteropServices.Marshal.IsComObject(session))
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(session);
        }
    }

    /// <summary>
    /// "Windows güncel mi?" sorusu için yalnızca KB numaralı Windows güncellemeleri sayılır. Her gün gelen Defender tanım
    /// güncellemeleri ve Mağaza uygulaması güncellemeleri sayılmaz; aksi hâlde aylardır güncellenmemiş bir sistem güncel görünür.
    /// </summary>
    public static bool IsWindowsUpdate(string title) =>
        title.Contains("KB", StringComparison.Ordinal) &&
        !title.Contains("KB2267602", StringComparison.OrdinalIgnoreCase) &&
        !title.Contains("KB4052623", StringComparison.OrdinalIgnoreCase) &&
        !title.Contains("Defender", StringComparison.OrdinalIgnoreCase) &&
        !title.Contains("Security Intelligence", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<DriverInfo>? ReadGpuDrivers()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController");
            var list = new List<DriverInfo>();
            foreach (ManagementObject o in searcher.Get())
            {
                using (o)
                {
                    DateTime? date = null;
                    if (o["DriverDate"] is string d && d.Length >= 8)
                    {
                        try { date = ManagementDateTimeConverter.ToDateTime(d); } catch { }
                    }
                    list.Add(new DriverInfo(o["Name"]?.ToString() ?? L.T("Ekran kartı"), o["DriverVersion"]?.ToString() ?? "", date));
                }
            }
            return list;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Ekran kartı sürücüleri okunamadı");
            return null;
        }
    }
}
