using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace SnowblindMusic
{
    public class WindowBlocker : IDisposable
    {
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
        private const uint EVENT_OBJECT_SHOW = 0x8002;
        private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const long WS_CHILD = 0x40000000L;
        private const long WS_EX_TOOLWINDOW = 0x00000080L;

        private const int SW_RESTORE = 9;
        private const int SW_SHOWMAXIMIZED = 3;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_ASYNCWINDOWPOS = 0x4000;
        private const int DWMWA_CLOAKED = 14;

        private delegate void WinEventDelegate(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPLACEMENT
        {
            public int length;
            public int flags;
            public int showCmd;
            public POINT ptMinPosition;
            public POINT ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        private static readonly HashSet<string> SystemClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "NotifyIconOverflowWindow",
            "TopLevelWindowForOverflowXamlIsland",
            "Windows.UI.Core.CoreWindow",
            "TaskListThumbnailWnd",
            "DV2ControlHost",
            "MsgrIMEWindowClass",
            "SysShadow",
            "tooltips_class32",
            "ForegroundStaging",
            "ApplicationManager_DesktopShellWindow",
            "EdgeUiInputTopWndClass",
            "MultitaskingViewFrame",
            "TaskSwitcherWnd",
            "XamlExplorerHostIslandWindow",
            "Xaml_WindowedPopupClass",
            "Windows.UI.Input.InputSite.WindowClass",
            "IME",
            "MSCTFIME UI"
        };

        private readonly uint _ownPid;
        private readonly WinEventDelegate _hookProc;
        private IntPtr _hookShow;
        private IntPtr _hookMove;
        private IntPtr _hookFg;
        private DispatcherTimer _sweepTimer;

        private AppConfig _config;
        private MonitorEntry _snowblind;
        private MonitorEntry _fallback;
        private HashSet<string> _whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<IntPtr, DateTime> _cooldown = new Dictionary<IntPtr, DateTime>();

        public int BlockedCount { get; private set; }
        public List<BlockedWindowEvent> RecentBlocked { get; private set; }
        public event Action<BlockedWindowEvent> WindowBlocked;

        public WindowBlocker()
        {
            _ownPid = (uint)Process.GetCurrentProcess().Id;
            _hookProc = new WinEventDelegate(OnWinEvent);
            RecentBlocked = new List<BlockedWindowEvent>();
        }

        public void Configure(AppConfig config, MonitorEntry snowblind, MonitorEntry fallback)
        {
            _config = config;
            _snowblind = snowblind;
            _fallback = fallback;

            HashSet<string> wl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            wl.Add("wallpaper32");
            wl.Add("wallpaper64");
            wl.Add("ui32");
            wl.Add("SearchHost");
            wl.Add("StartMenuExperienceHost");
            wl.Add("ShellExperienceHost");
            wl.Add("LockApp");
            wl.Add("TextInputHost");

            if (config != null && config.WhitelistedProcesses != null)
            {
                foreach (string name in config.WhitelistedProcesses)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        string cleaned = name.Trim();
                        if (cleaned.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            cleaned = cleaned.Substring(0, cleaned.Length - 4);
                        }
                        wl.Add(cleaned);
                    }
                }
            }
            _whitelist = wl;

            bool shouldRun = config != null && config.EnableWindowBlocker &&
                             snowblind != null && fallback != null &&
                             snowblind.Handle != fallback.Handle;

            if (shouldRun)
            {
                StartHooks();
                SweepAllWindows();
            }
            else
            {
                StopHooks();
            }
        }

        private void StartHooks()
        {
            if (_hookShow == IntPtr.Zero)
            {
                _hookShow = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, _hookProc, 0, 0,
                    WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            }
            if (_hookMove == IntPtr.Zero)
            {
                _hookMove = SetWinEventHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _hookProc, 0, 0,
                    WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            }
            if (_hookFg == IntPtr.Zero)
            {
                _hookFg = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _hookProc, 0, 0,
                    WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            }
            if (_sweepTimer == null)
            {
                _sweepTimer = new DispatcherTimer();
                _sweepTimer.Interval = TimeSpan.FromMilliseconds(450);
                _sweepTimer.Tick += delegate { SweepAllWindows(); };
                _sweepTimer.Start();
            }
        }

        private void StopHooks()
        {
            if (_hookShow != IntPtr.Zero) { UnhookWinEvent(_hookShow); _hookShow = IntPtr.Zero; }
            if (_hookMove != IntPtr.Zero) { UnhookWinEvent(_hookMove); _hookMove = IntPtr.Zero; }
            if (_hookFg != IntPtr.Zero) { UnhookWinEvent(_hookFg); _hookFg = IntPtr.Zero; }
            if (_sweepTimer != null)
            {
                _sweepTimer.Stop();
                _sweepTimer = null;
            }
        }

        private void OnWinEvent(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (hwnd == IntPtr.Zero || idObject != 0) return;
            CheckAndRelocate(hwnd);
        }

        public void SweepAllWindows()
        {
            if (_config == null || !_config.EnableWindowBlocker || _snowblind == null || _fallback == null) return;
            if (_snowblind.Handle == _fallback.Handle) return;
            // Never yank a window out of the user's hand while left mouse button is dragging!
            if ((GetAsyncKeyState(0x01) & 0x8000) != 0) return;

            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                CheckAndRelocate(hwnd);
                return true;
            }, IntPtr.Zero);
        }

        private void CheckAndRelocate(IntPtr hwnd)
        {
            if (_snowblind == null || _fallback == null || _snowblind.Handle == _fallback.Handle) return;
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == _ownPid) return;

            // Check styles: skip child windows and floating tool windows
            long style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
            if ((style & WS_CHILD) != 0) return;

            long exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
            if ((exStyle & WS_EX_TOOLWINDOW) != 0) return;

            // Skip cloaked UWP background windows
            int cloaked = 0;
            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                return;
            }

            RECT rc;
            if (!GetWindowRect(hwnd, out rc)) return;
            if (rc.Width < 40 || rc.Height < 30) return;

            IntPtr hMon = MonitorHelper.MonitorFromWindow(hwnd, MonitorHelper.MONITOR_DEFAULTTONEAREST);
            if (hMon != _snowblind.Handle) return;

            // Cooldown per hwnd to avoid thrashing
            DateTime now = DateTime.UtcNow;
            DateTime last;
            if (_cooldown.TryGetValue(hwnd, out last) && (now - last).TotalMilliseconds < 350)
            {
                return;
            }

            StringBuilder clsSb = new StringBuilder(128);
            GetClassName(hwnd, clsSb, clsSb.Capacity);
            string className = clsSb.ToString();
            if (SystemClasses.Contains(className)) return;

            string procName = "";
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    procName = p.ProcessName;
                }
            }
            catch
            {
                return;
            }

            if (_whitelist.Contains(procName)) return;

            // Allow Windows Explorer file manager windows to be blocked (CabinetWClass), while keeping desktop/shell excluded
            if (string.Equals(procName, "explorer", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _cooldown[hwnd] = now;

            // Move window onto fallback monitor
            RelocateWindow(hwnd, rc, procName);
        }

        private void RelocateWindow(IntPtr hwnd, RECT rc, string procName)
        {
            WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
            wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
            bool hasWp = GetWindowPlacement(hwnd, ref wp);
            bool wasMaximized = hasWp && wp.showCmd == SW_SHOWMAXIMIZED;

            RECT target = _fallback.WorkArea;
            int w = Math.Min(rc.Width, target.Width);
            int h = Math.Min(rc.Height, target.Height);
            int x = target.Left + Math.Max(0, (target.Width - w) / 2);
            int y = target.Top + Math.Max(0, (target.Height - h) / 2);

            if (wasMaximized)
            {
                ShowWindow(hwnd, SW_RESTORE);
                int nw = Math.Min(Math.Max(600, wp.rcNormalPosition.Width), target.Width);
                int nh = Math.Min(Math.Max(400, wp.rcNormalPosition.Height), target.Height);
                int nx = target.Left + Math.Max(0, (target.Width - nw) / 2);
                int ny = target.Top + Math.Max(0, (target.Height - nh) / 2);
                SetWindowPos(hwnd, IntPtr.Zero, nx, ny, nw, nh, SWP_NOZORDER | SWP_NOACTIVATE);
                ShowWindow(hwnd, SW_SHOWMAXIMIZED);
            }
            else
            {
                SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS);
            }

            StringBuilder titleSb = new StringBuilder(128);
            GetWindowText(hwnd, titleSb, titleSb.Capacity);

            BlockedWindowEvent ev = new BlockedWindowEvent();
            ev.Timestamp = DateTime.Now;
            ev.ProcessName = procName;
            ev.WindowTitle = titleSb.ToString();

            BlockedCount++;
            RecentBlocked.Insert(0, ev);
            if (RecentBlocked.Count > 25) RecentBlocked.RemoveAt(RecentBlocked.Count - 1);

            if (WindowBlocked != null) WindowBlocked(ev);
        }

        public void Dispose()
        {
            StopHooks();
        }
    }
}
