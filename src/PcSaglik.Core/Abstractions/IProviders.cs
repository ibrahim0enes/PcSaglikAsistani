using PcSaglik.Core.Models;

namespace PcSaglik.Core.Abstractions;

/// <summary>CPU, RAM, disk, ağ ve GPU yükü gibi ucuz işletim sistemi ölçümleri.</summary>
public interface ISystemMetricsProvider : IDisposable
{
    SystemMetrics Sample();
}

/// <summary>Sıcaklık, fan gibi donanım sensörleri. Okunamayan değerler null döner; asla istisna fırlatmaz.</summary>
public interface ISensorProvider : IDisposable
{
    SensorReadings Read();
}

/// <summary>Kullanıcı etkinliği: son girdi zamanı ve rahatsız etmeme durumları. Klavye içeriği ASLA okunmaz.</summary>
public interface IActivityProvider
{
    ActivitySample Sample();
}

/// <summary>Ön plandaki uygulama (yalnızca uygulama adı; pencere başlığı okunmaz). Okunamazsa null.</summary>
public interface IForegroundAppProvider
{
    Usage.ForegroundApp? GetForegroundApp();
}
