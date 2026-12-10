using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Optimizer.Infrastructure;

/// <summary>
/// 현재 창이 있는 모니터의 작업 영역을 WPF DIP 단위로 돌려준다.
/// PerMonitorV2 DPI를 고려하며, 창 핸들이 아직 없으면 주 모니터를 사용한다.
/// </summary>
internal static class MonitorLayout
{
    private const uint MonitorDefaultToPrimary = 1;
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo32
    {
        public int Size;
        public Rect32 Monitor;
        public Rect32 Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point32 point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo32 info);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    public static MonitorMetrics Get(Window? window)
    {
        var handle = window is null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
        var monitor = handle != IntPtr.Zero
            ? MonitorFromWindow(handle, MonitorDefaultToNearest)
            : MonitorFromPoint(new Point32 { X = 0, Y = 0 }, MonitorDefaultToPrimary);

        var dpi = handle != IntPtr.Zero ? GetDpiForWindow(handle) : GetDpiForSystem();
        if (dpi == 0)
        {
            dpi = 96;
        }

        var info = new MonitorInfo32 { Size = Marshal.SizeOf<MonitorInfo32>() };
        if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
        {
            var scale = dpi / 96.0;
            return new MonitorMetrics(dpi, ToDip(info.Monitor, scale), ToDip(info.Work, scale));
        }

        var work = SystemParameters.WorkArea;
        return new MonitorMetrics(dpi, work, work);
    }

    private static Rect ToDip(Rect32 rect, double scale) => new(
        rect.Left / scale,
        rect.Top / scale,
        (rect.Right - rect.Left) / scale,
        (rect.Bottom - rect.Top) / scale);
}

internal sealed record MonitorMetrics(uint Dpi, Rect Bounds, Rect WorkArea)
{
    private double Scale => Dpi / 96.0;

    public int PixelWidth => (int)Math.Round(Bounds.Width * Scale);
    public int PixelHeight => (int)Math.Round(Bounds.Height * Scale);
}
