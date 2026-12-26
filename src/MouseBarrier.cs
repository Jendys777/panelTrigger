using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SnowblindMusic
{
    public class MouseBarrier : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_MOUSEMOVE = 0x0200;
        private const uint LLMHF_INJECTED = 0x00000001;

        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12; // Alt

        private delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        private readonly LowLevelMouseProc _proc;
        private IntPtr _hookId = IntPtr.Zero;

        private volatile bool _enabled;
        private volatile bool _tempUnlocked;
        private RECT _snowRect;
        private int _unlockMode; // 0=Alt, 1=Ctrl, 2=Shift, 3=AltCtrl

        public bool TempUnlocked
        {
            get { return _tempUnlocked; }
            set { _tempUnlocked = value; }
        }

        public MouseBarrier()
        {
            _proc = new LowLevelMouseProc(HookCallback);
        }

        public void Configure(AppConfig config, MonitorEntry snowblind, MonitorEntry fallback)
        {
            bool active = config != null && config.EnableMouseBarrier &&
                          snowblind != null && fallback != null &&
                          snowblind.Handle != fallback.Handle;

            _snowRect = snowblind != null ? snowblind.Bounds : new RECT();

            string key = config != null ? (config.MouseUnlockKey ?? "Alt") : "Alt";
            if (key == "Ctrl") _unlockMode = 1;
            else if (key == "Shift") _unlockMode = 2;
            else if (key == "AltCtrl") _unlockMode = 3;
            else _unlockMode = 0;

            _enabled = active;
            if (active)
            {
                InstallHook();
            }
            else
            {
                UninstallHook();
            }
        }

        public bool IsUnlockKeyHeld()
        {
            if (_tempUnlocked) return true;
            switch (_unlockMode)
            {
                case 1: return (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                case 2: return (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
                case 3: return ((GetAsyncKeyState(VK_MENU) & 0x8000) != 0) && ((GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0);
                default: return (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
            }
        }

        public bool IsCursorOnSnowblind()
        {
            POINT cur;
            if (!GetCursorPos(out cur)) return false;
            return _snowRect.Contains(cur.X, cur.Y);
        }

        private void InstallHook()
        {
            if (_hookId != IntPtr.Zero) return;
            using (Process curProc = Process.GetCurrentProcess())
            using (ProcessModule curMod = curProc.MainModule)
            {
                _hookId = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(curMod.ModuleName), 0);
            }
        }

        private void UninstallHook()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _enabled && wParam == (IntPtr)WM_MOUSEMOVE)
            {
                MSLLHOOKSTRUCT info = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));

                // Skip injected moves (including our own SetCursorPos clamp)
                if ((info.flags & LLMHF_INJECTED) == 0)
                {
                    RECT sr = _snowRect;
                    int nx = info.pt.X;
                    int ny = info.pt.Y;

                    if (sr.Contains(nx, ny))
                    {
                        POINT cur;
                        if (GetCursorPos(out cur))
                        {
                            // If already inside Snowblind, always allow movement (so user can click & leave freely!)
                            if (!sr.Contains(cur.X, cur.Y) && !IsUnlockKeyHeld())
                            {
                                // Smooth edge-glide clamping: clamp only the axis crossing into Snowblind
                                int cx = nx;
                                int cy = ny;

                                if (cur.X < sr.Left && nx >= sr.Left) cx = sr.Left - 1;
                                else if (cur.X >= sr.Right && nx < sr.Right) cx = sr.Right;
                                else if (cur.Y < sr.Top && ny >= sr.Top) cy = sr.Top - 1;
                                else if (cur.Y >= sr.Bottom && ny < sr.Bottom) cy = sr.Bottom;
                                else
                                {
                                    cx = cur.X;
                                    cy = cur.Y;
                                }

                                if (cx != cur.X || cy != cur.Y)
                                {
                                    SetCursorPos(cx, cy);
                                }
                                return (IntPtr)1;
                            }
                        }
                    }
                }
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        public void Dispose()
        {
            UninstallHook();
        }
    }
}
