using System.Diagnostics;
using System.Security;
using System.Text;

namespace PcSaglik.Platform.SystemIntegration;

/// <summary>
/// "Gelişmiş sensörler" için zamanlanmış görev. Görev, oturum açılışında uygulamayı en yüksek yetkiyle başlatır;
/// böylece her açılışta UAC sorusu çıkmaz. Görevi oluşturmak/silmek yönetici izni ister (tek seferlik UAC).
/// Görevi çalıştırmak (/Run) izin gerektirmez.
/// </summary>
public static class ElevatedTask
{
    public const string TaskName = @"PcSaglikAsistani\GelismisSensorler";
    public const string Argument = "--elevated-task";

    public static bool Exists() => RunSchtasks($"/Query /TN \"{TaskName}\"", out _) == 0;

    /// <summary>Görevi çalıştırır (yükseltilmiş uygulama örneğini başlatır).</summary>
    public static bool Run(out string output) => RunSchtasks($"/Run /TN \"{TaskName}\"", out output) == 0;

    /// <summary>Görevi oluşturur. Yükseltilmiş işlemde çağrılmalıdır.</summary>
    /// <param name="userName">Görevin çalışacağı kullanıcı (yükseltmeyi isteyen normal oturumdaki kullanıcı).</param>
    public static bool Register(string exePath, string userName, out string output)
    {
        var xml = BuildXml(exePath, userName);
        var file = Path.Combine(Path.GetTempPath(), $"pcsaglik-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            return RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F", out output) == 0;
        }
        finally
        {
            try { File.Delete(file); } catch { /* geçici dosya */ }
        }
    }

    /// <summary>Görevi siler. Yükseltilmiş işlemde çağrılmalıdır.</summary>
    public static bool Delete(out string output) => RunSchtasks($"/Delete /TN \"{TaskName}\" /F", out output) == 0;

    private static string BuildXml(string exePath, string userName)
    {
        var u = SecurityElement.Escape(userName);
        var exe = SecurityElement.Escape(exePath);
        var dir = SecurityElement.Escape(Path.GetDirectoryName(exePath) ?? "");
        // ExecutionTimeLimit PT0S: süre sınırı yok (varsayılan 72 saat uygulamayı sonlandırırdı).
        // Pil ile ilgili kısıtlar kapalı: dizüstünde pil modunda da çalışmalı.
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>PC Sağlık Asistanı'nı gelişmiş sensörler (CPU sıcaklığı, fan) için yönetici olarak başlatır.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{u}</UserId>
                  <Delay>PT10S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{u}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{exe}</Command>
                  <Arguments>{Argument}</Arguments>
                  <WorkingDirectory>{dir}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static int RunSchtasks(string args, out string output)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(15000))
        {
            try { p.Kill(); } catch { /* yoksay */ }
            output = "schtasks zaman aşımına uğradı";
            return -1;
        }
        output = (stdout.Result + stderr.Result).Trim();
        return p.ExitCode;
    }
}
