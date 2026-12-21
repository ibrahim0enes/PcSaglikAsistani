using System.Runtime.InteropServices;

namespace PcSaglik.Platform.Power;

/// <summary>
/// Ses çalıyor mu? Etkin tüm çıkış aygıtlarının (hoparlör, kulaklık) anlık ses seviyesi (peak meter) okunur.
/// Gizlilik: ses içeriği okunmaz veya kaydedilmez; yalnızca 0–1 arası seviye değeri alınır.
/// </summary>
public sealed class AudioActivity : IDisposable
{
    /// <summary>Bu seviyenin üstü "ses var" sayılır (sessiz akışlar 0 verir).</summary>
    private const float Threshold = 0.001f;

    private IMMDeviceEnumerator? _enumerator;
    private bool _failed;

    /// <summary>Şu an herhangi bir çıkış aygıtında ses var mı? Okunamazsa null.</summary>
    public bool? IsPlaying()
    {
        if (_failed) return null;
        try
        {
            _enumerator ??= (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            Marshal.ThrowExceptionForHR(_enumerator.EnumAudioEndpoints(EDataFlow.Render, DEVICE_STATE_ACTIVE, out var devices));
            try
            {
                Marshal.ThrowExceptionForHR(devices.GetCount(out var count));
                for (uint i = 0; i < count; i++)
                {
                    if (devices.Item(i, out var device) != 0) continue;
                    object? meterObj = null;
                    try
                    {
                        var iid = typeof(IAudioMeterInformation).GUID;
                        if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out meterObj) != 0) continue;
                        if (((IAudioMeterInformation)meterObj).GetPeakValue(out var peak) == 0 && peak > Threshold) return true;
                    }
                    finally
                    {
                        if (meterObj is not null) Marshal.ReleaseComObject(meterObj);
                        Marshal.ReleaseComObject(device);
                    }
                }
            }
            finally
            {
                Marshal.ReleaseComObject(devices);
            }
            return false;
        }
        catch
        {
            // Ses hizmeti yok/kapalı: bir daha deneme, "bilinmiyor" döndür.
            _failed = true;
            return null;
        }
    }

    public void Dispose()
    {
        if (_enumerator is not null) Marshal.ReleaseComObject(_enumerator);
        _enumerator = null;
    }

    private const uint DEVICE_STATE_ACTIVE = 1;
    private const int CLSCTX_ALL = 23;

    private enum EDataFlow { Render = 0, Capture = 1, All = 2 }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }
}
