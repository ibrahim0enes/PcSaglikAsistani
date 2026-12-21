# Üçüncü taraf bileşenler / Third-party notices

PC Sağlık Asistanı aşağıdaki açık kaynak bileşenleri kullanır ve kurulum dosyasıyla birlikte dağıtır.
Her bileşen kendi lisansına tabidir; lisans metinleri bağlantılarda ve ilgili NuGet paketlerinin içindedir.

| Bileşen | Sürüm | Lisans | Kaynak |
|---|---|---|---|
| .NET Runtime, WPF, Windows Desktop | 10.0 | MIT | https://github.com/dotnet/runtime · https://github.com/dotnet/wpf |
| Microsoft.Extensions.* (DependencyInjection, Logging, Options, Primitives) | 10.0 | MIT | https://github.com/dotnet/runtime |
| Microsoft.Data.Sqlite | 10.0.16 | MIT | https://github.com/dotnet/efcore |
| Microsoft.Windows.SDK.NET / WinRT.Runtime (CsWinRT) | 10.0.19041 | MIT | https://github.com/microsoft/CsWinRT |
| Microsoft.Toolkit.Uwp.Notifications | 7.1.3 | MIT | https://github.com/CommunityToolkit/WindowsCommunityToolkit |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | https://github.com/CommunityToolkit/dotnet |
| WPF-UI (Wpf.Ui, Wpf.Ui.Abstractions) | 4.3.0 | MIT | https://github.com/lepoco/wpfui |
| H.NotifyIcon, H.NotifyIcon.Wpf, H.GeneratedIcons.System.Drawing | 2.4.1 | MIT | https://github.com/HavenDV/H.NotifyIcon |
| System.Management, System.IO.Ports | 10.0 | MIT | https://github.com/dotnet/runtime |
| Mono.Posix.NETStandard | 1.0.0 | MIT | https://github.com/mono/mono |
| Serilog, Serilog.Sinks.File, Serilog.Extensions.Logging | 4.4 / 8.0 / 10.0 | Apache-2.0 | https://github.com/serilog |
| SQLitePCLRaw (core, bundle_e_sqlite3, provider) | 2.1.14 | Apache-2.0 | https://github.com/ericsink/SQLitePCL.raw |
| SQLite (e_sqlite3) | 3.x | Public domain | https://sqlite.org/copyright.html |
| HidSharp (© 2010-2025 James F. Bellinger) | 2.6.4 | Apache-2.0 | https://www.zer7.com/software/hidsharp |
| LibreHardwareMonitorLib | 0.9.6 | MPL-2.0 | https://github.com/LibreHardwareMonitor/LibreHardwareMonitor |
| BlackSharp.Core, DiskInfoToolkit, RAMSPDToolkit-NDD | 1.0.7 / 1.1.2 / 1.4.2 | MPL-2.0 | https://www.nuget.org/profiles/Blacktempel |

## MPL-2.0 bileşenleri hakkında

LibreHardwareMonitorLib ve bağımlılıkları Mozilla Public License 2.0 ile lisanslıdır. Bu bileşenler
**değiştirilmeden**, ayrı DLL dosyaları olarak dağıtılır; kaynak kodlarına yukarıdaki bağlantılardan ulaşılabilir.
Lisans metni: https://www.mozilla.org/MPL/2.0/

## Apache-2.0 bileşenleri hakkında

Serilog, SQLitePCLRaw ve HidSharp Apache License 2.0 ile lisanslıdır: https://www.apache.org/licenses/LICENSE-2.0

## PawnIO

Gelişmiş sensörler isteğe bağlı olarak PawnIO sürücüsünü kullanır. PawnIO bu uygulamayla **dağıtılmaz**;
kullanıcı isterse kendisi kurar (https://pawnio.eu).
