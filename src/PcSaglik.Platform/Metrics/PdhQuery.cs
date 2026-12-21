using System.Runtime.InteropServices;
using static PcSaglik.Platform.Native.NativeMethods;

namespace PcSaglik.Platform.Metrics;

/// <summary>
/// Windows performans sayaçları (PDH) için ince sarmalayıcı. Sayaç eklenemezse (ör. sayaç devre dışı) ilgili değer null döner.
/// Oran sayaçları iki örnek gerektirdiğinden ilk turda null dönmesi normaldir.
/// </summary>
internal sealed class PdhQuery : IDisposable
{
    private IntPtr _query;
    private readonly Dictionary<string, IntPtr> _counters = new();

    public PdhQuery()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) _query = IntPtr.Zero;
    }

    public bool TryAdd(string key, string englishPath)
    {
        if (_query == IntPtr.Zero) return false;
        if (PdhAddEnglishCounter(_query, englishPath, IntPtr.Zero, out var c) != 0) return false;
        _counters[key] = c;
        return true;
    }

    public void Collect()
    {
        if (_query != IntPtr.Zero) PdhCollectQueryData(_query);
    }

    public double? Get(string key)
    {
        if (!_counters.TryGetValue(key, out var c)) return null;
        if (PdhGetFormattedCounterValue(c, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, out _, out var v) != 0 || v.CStatus > 1) return null;
        return v.doubleValue;
    }

    /// <summary>Joker karakterli sayacın tüm örneklerini döndürür (ad, değer).</summary>
    public List<(string Name, double Value)>? GetArray(string key)
    {
        if (!_counters.TryGetValue(key, out var c)) return null;
        uint size = 0;
        var status = PdhGetFormattedCounterArray(c, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out _, IntPtr.Zero);
        if (status != PDH_MORE_DATA || size == 0) return status == 0 ? [] : null;

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            status = PdhGetFormattedCounterArray(c, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref size, out var count, buffer);
            if (status != 0) return null;
            var list = new List<(string, double)>((int)count);
            var itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(buffer + i * itemSize);
                if (item.FmtValue.CStatus > 1) continue;
                list.Add((Marshal.PtrToStringUni(item.szName) ?? "", item.FmtValue.doubleValue));
            }
            return list;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}
