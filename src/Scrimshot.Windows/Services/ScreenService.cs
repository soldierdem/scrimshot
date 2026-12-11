using System.Runtime.InteropServices;
using System.Windows;
using Scrimshot.Core.Native;
using Scrimshot.Models;

namespace Scrimshot.Services;

/// <summary>Monitörleri ve sanal masaüstü sınırlarını fiziksel piksel cinsinden sağlar (Per-Monitor V2).</summary>
public static class ScreenService
{
    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        NativeMethods.MonitorEnumProc callback = (IntPtr hMonitor, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
        {
            var info = new NativeMethods.MONITORINFOEX { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>() };
            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                var scale = 1.0;
                if (NativeMethods.GetDpiForMonitor(hMonitor, NativeMethods.MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0 && dpiX > 0)
                {
                    scale = dpiX / 96.0;
                }

                list.Add(new MonitorInfo(
                    info.szDevice ?? string.Empty,
                    ToPixelRect(info.rcMonitor),
                    ToPixelRect(info.rcWork),
                    scale,
                    (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0));
            }

            return true;
        };

        NativeMethods.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        GC.KeepAlive(callback);

        if (list.Count == 0)
        {
            // Çok nadir: monitör listelenemezse birincil ekran metriklerine düş.
            var w = NativeMethods.GetSystemMetrics(0);
            var h = NativeMethods.GetSystemMetrics(1);
            var r = new PixelRect(0, 0, Math.Max(1, w), Math.Max(1, h));
            list.Add(new MonitorInfo("PRIMARY", r, r, 1.0, true));
        }

        return list;
    }

    /// <summary>Tüm monitörlerin birleşimi (negatif koordinatlar dahil).</summary>
    public static PixelRect GetVirtualBounds(IReadOnlyList<MonitorInfo> monitors)
    {
        var l = monitors.Min(m => m.Bounds.Left);
        var t = monitors.Min(m => m.Bounds.Top);
        var r = monitors.Max(m => m.Bounds.Right);
        var b = monitors.Max(m => m.Bounds.Bottom);
        return new PixelRect(l, t, r - l, b - t);
    }

    /// <summary>İmlecin fiziksel ekran koordinatları.</summary>
    public static Point GetCursorPosition()
    {
        NativeMethods.GetCursorPos(out var p);
        return new Point(p.X, p.Y);
    }

    /// <summary>Verilen fiziksel noktayı içeren (veya en yakın) monitör.</summary>
    public static MonitorInfo GetMonitorAt(Point point)
    {
        var monitors = GetMonitors();
        foreach (var m in monitors)
        {
            if (m.Bounds.Contains(point))
            {
                return m;
            }
        }

        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    private static PixelRect ToPixelRect(NativeMethods.RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
}
