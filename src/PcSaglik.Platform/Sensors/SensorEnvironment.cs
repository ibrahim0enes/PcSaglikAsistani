namespace PcSaglik.Platform.Sensors;

public static class SensorEnvironment
{
    /// <summary>LibreHardwareMonitor'ın CPU sensörleri için kullandığı PawnIO sürücüsü kurulu mu?</summary>
    public static bool IsPawnIoInstalled
    {
        get
        {
            try { return LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled; }
            catch { return false; }
        }
    }
}
