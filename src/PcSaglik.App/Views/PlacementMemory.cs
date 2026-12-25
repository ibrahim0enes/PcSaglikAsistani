using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using PcSaglik.Core.Layout;

namespace PcSaglik.App.Views;

/// <summary>
/// Pencerenin boyutunu ve yerini kapanırken saklar, açılırken geri getirir. Fiziksel pikselle çalışır; farklı ölçekli
/// ekranlarda da aynı yere döner. Kayıtlı yer artık görünmüyorsa pencere en yakın ekranın içine alınır.
/// </summary>
public static class PlacementMemory
{
    public static void Attach(Window w, Func<string?> load, Action<string> save)
    {
        var saved = SavedPlacement.Parse(load());
        if (saved is not null)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.SourceInitialized += (_, _) => Restore(w, saved);
        }
        w.Closing += (_, e) =>
        {
            if (!e.Cancel && Read(w) is { } p) save(p.ToString());
        };
    }

    private static void Restore(Window w, SavedPlacement saved)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        var rect = new RECT { Left = saved.Left, Top = saved.Top, Right = saved.Left + saved.Width, Bottom = saved.Top + saved.Height };
        if (Monitor(MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST)) is not { } m) return;
        var p = saved.FitInto(m.rcWork.Left, m.rcWork.Top, m.rcWork.Right, m.rcWork.Bottom);
        for (var i = 0; i < 2; i++)
        {
            SetWindowPos(hwnd, IntPtr.Zero, p.Left, p.Top, p.Width, p.Height, SWP_NOZORDER | SWP_NOACTIVATE);
            // Farklı ölçekli bir ekrana geçişte Windows, küçük kayıtta ise en az boyut sınırı pencereyi istenenden büyük yapabilir:
            // gerçek boyuta göre yeniden yerleştir.
            if (GetWindowRect(hwnd, out var r) && (r.Right - r.Left > p.Width || r.Bottom - r.Top > p.Height))
                p = (saved with { Width = Math.Max(p.Width, r.Right - r.Left), Height = Math.Max(p.Height, r.Bottom - r.Top) })
                    .FitInto(m.rcWork.Left, m.rcWork.Top, m.rcWork.Right, m.rcWork.Bottom);
        }
        if (p.Maximized) w.WindowState = WindowState.Maximized;
    }

    private static SavedPlacement? Read(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        var wp = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (hwnd == IntPtr.Zero || !GetWindowPlacement(hwnd, ref wp)) return null;
        if (Monitor(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)) is not { } m) return null;
        // rcNormalPosition çalışma alanına göredir; görev çubuğu üstte veya soldaysa ekran koordinatından farklıdır.
        var (dx, dy) = (m.rcWork.Left - m.rcMonitor.Left, m.rcWork.Top - m.rcMonitor.Top);
        var r = wp.rcNormalPosition;
        return new SavedPlacement(r.Left + dx, r.Top + dy, r.Right - r.Left, r.Bottom - r.Top, w.WindowState == WindowState.Maximized);
    }

    private static MONITORINFO? Monitor(IntPtr handle)
    {
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        return handle != IntPtr.Zero && GetMonitorInfo(handle, ref info) ? info : null;
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT ptMin, ptMax; public RECT rcNormalPosition; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
