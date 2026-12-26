using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SnowblindMusic
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }

        public bool Contains(int x, int y)
        {
            return x >= Left && x < Right && y >= Top && y < Bottom;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    public class MonitorEntry
    {
        public IntPtr Handle { get; set; }
        public int Index { get; set; }
        public string DeviceName { get; set; }
        public bool IsPrimary { get; set; }
        public RECT Bounds { get; set; }
        public RECT WorkArea { get; set; }
        public double DpiScale { get; set; }

        public string DisplayLabel
        {
            get
            {
                return string.Format("Monitor {0} ({1}x{2}){3}",
                    Index,
                    Bounds.Width,
                    Bounds.Height,
                    IsPrimary ? (" [" + Loc.T("app.primary_tag") + "]") : "");
            }
        }

        public override string ToString()
        {
            return DisplayLabel;
        }
    }

    public static class MonitorHelper
    {
        private const int MONITORINFOF_PRIMARY = 1;
        private const int MDT_EFFECTIVE_DPI = 0;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        public const uint MONITOR_DEFAULTTONEAREST = 2;

        public static List<MonitorEntry> GetMonitors()
        {
            List<MonitorEntry> list = new List<MonitorEntry>();
            int index = 1;

            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data)
            {
                MONITORINFOEX mi = new MONITORINFOEX();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFOEX));
                if (GetMonitorInfo(hMon, ref mi))
                {
                    double scale = 1.0;
                    try
                    {
                        uint dpiX, dpiY;
                        if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out dpiX, out dpiY) == 0 && dpiX > 0)
                        {
                            scale = dpiX / 96.0;
                        }
                    }
                    catch
                    {
                        scale = 1.0;
                    }

                    MonitorEntry entry = new MonitorEntry();
                    entry.Handle = hMon;
                    entry.Index = index++;
                    entry.DeviceName = mi.szDevice ?? "";
                    entry.IsPrimary = (mi.dwFlags & MONITORINFOF_PRIMARY) != 0;
                    entry.Bounds = mi.rcMonitor;
                    entry.WorkArea = mi.rcWork;
                    entry.DpiScale = scale;
                    list.Add(entry);
                }
                return true;
            }, IntPtr.Zero);

            return list;
        }

        public static MonitorEntry ResolveSnowblindMonitor(AppConfig config)
        {
            List<MonitorEntry> monitors = GetMonitors();
            if (monitors.Count == 0) return null;

            if (config != null && !string.IsNullOrEmpty(config.SnowblindMonitorDevice))
            {
                foreach (MonitorEntry m in monitors)
                {
                    if (string.Equals(m.DeviceName, config.SnowblindMonitorDevice, StringComparison.OrdinalIgnoreCase))
                    {
                        return m;
                    }
                }
            }

            // Default to first secondary monitor if present
            foreach (MonitorEntry m in monitors)
            {
                if (!m.IsPrimary) return m;
            }
            return monitors[0];
        }

        public static MonitorEntry ResolveFallbackMonitor(AppConfig config, MonitorEntry snowblind)
        {
            List<MonitorEntry> monitors = GetMonitors();
            if (monitors.Count == 0) return null;

            if (config != null && !string.IsNullOrEmpty(config.FallbackMonitorDevice))
            {
                foreach (MonitorEntry m in monitors)
                {
                    if (string.Equals(m.DeviceName, config.FallbackMonitorDevice, StringComparison.OrdinalIgnoreCase))
                    {
                        if (snowblind == null || m.Handle != snowblind.Handle)
                        {
                            return m;
                        }
                    }
                }
            }

            // Prefer primary if not Snowblind
            foreach (MonitorEntry m in monitors)
            {
                if (m.IsPrimary && (snowblind == null || m.Handle != snowblind.Handle))
                {
                    return m;
                }
            }

            // Otherwise any monitor that isn't Snowblind
            foreach (MonitorEntry m in monitors)
            {
                if (snowblind == null || m.Handle != snowblind.Handle)
                {
                    return m;
                }
            }

            return monitors[0];
        }
    }
}
