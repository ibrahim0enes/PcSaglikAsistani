using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PcSaglik.Core.Layout;

namespace PcSaglik.App.Views;

/// <summary>
/// Pencerelerin ekrandan taşmasını önler. Çalışma alanı, pencerenin bulunduğu ekranın o anki ölçeğiyle hesaplanır.
/// İçeriğe göre uzayan pencereler ilk çizimden sonra da büyüyebildiği için konum her boyut değişiminde yeniden denetlenir.
/// </summary>
public static class ScreenFit
{
#if DEBUG
    /// <summary>Yalnızca denemeler için: küçük ekranı taklit eder.</summary>
    public static Rect? WorkAreaOverride { get; set; }
#endif

    /// <summary>Sağ alt köşeye sabitlenen bildirim: büyüdükçe yukarı doğru uzar, çalışma alanından yüksek olamaz.</summary>
    public static void AnchorBottomRight(Window w)
    {
        void Place()
        {
            var wa = WorkArea(w);
            w.MaxHeight = wa.Height;
            w.Left = WindowBounds.KeepInside(wa.Right - w.ActualWidth, w.ActualWidth, wa.Left, wa.Right);
            w.Top = WindowBounds.KeepInside(wa.Bottom - w.ActualHeight, w.ActualHeight, wa.Top, wa.Bottom);
        }
        w.SourceInitialized += (_, _) => w.MaxHeight = WorkArea(w).Height;
        w.Loaded += (_, _) => Place();
        w.SizeChanged += (_, _) => Place();
        w.DpiChanged += (_, _) => Place();
    }

    /// <summary>İçeriğine göre uzayan, sürüklenebilen pencere: yüksekliği sınırlanır, büyürse ekranın içine geri alınır.</summary>
    public static void KeepInside(Window w)
    {
        void Place()
        {
            var wa = WorkArea(w);
            w.MaxHeight = wa.Height;
            w.Top = WindowBounds.KeepInside(w.Top, w.ActualHeight, wa.Top, wa.Bottom);
            w.Left = WindowBounds.KeepInside(w.Left, w.ActualWidth, wa.Left, wa.Right);
        }
        w.SourceInitialized += (_, _) => w.MaxHeight = WorkArea(w).Height;
        // Loaded anında CenterScreen konumu henüz belli değildir (Top = NaN); ilk düzeltme pencere çizilince yapılır.
        w.ContentRendered += (_, _) => Place();
        w.SizeChanged += (_, e) => { if (e.HeightChanged && !double.IsNaN(w.Top)) Place(); };
    }

    /// <summary>Boyutlandırılabilen pencere: açılırken çalışma alanına sığacak kadar küçültülür ve ortalanır.</summary>
    public static void ShrinkToFit(Window w)
    {
        w.SourceInitialized += (_, _) =>
        {
            var wa = WorkArea(w);
            if (w.Height <= wa.Height && w.Width <= wa.Width) return;
            w.MinHeight = WindowBounds.Fit(w.MinHeight, wa.Height);
            w.MinWidth = WindowBounds.Fit(w.MinWidth, wa.Width);
            w.Height = WindowBounds.Fit(w.Height, wa.Height);
            w.Width = WindowBounds.Fit(w.Width, wa.Width);
            w.Top = WindowBounds.Center(w.Height, wa.Top, wa.Bottom);
            w.Left = WindowBounds.Center(w.Width, wa.Left, wa.Right);
        };
    }

    private static Rect WorkArea(Window w)
    {
#if DEBUG
        if (WorkAreaOverride is { } test) return test;
#endif
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info))
            return SystemParameters.WorkArea;
        var dpi = VisualTreeHelper.GetDpi(w);
        return new Rect(
            new Point(info.rcWork.Left / dpi.DpiScaleX, info.rcWork.Top / dpi.DpiScaleY),
            new Point(info.rcWork.Right / dpi.DpiScaleX, info.rcWork.Bottom / dpi.DpiScaleY));
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
