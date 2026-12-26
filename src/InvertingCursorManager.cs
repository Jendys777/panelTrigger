using System;
using System.Runtime.InteropServices;

namespace SnowblindMusic
{
    /// <summary>
    /// Creates native Win32 hardware monochrome XOR (inverting) cursors where the highlight ring
    /// is part of the actual mouse cursor itself (0 ms lag, 0% CPU) and every pixel dynamically
    /// inverts the exact color underneath it (black on white glass, white on dark cards/splatters).
    /// Activates ONLY while the mouse is inside the Snowblind monitor and restores normal Windows
    /// cursors immediately upon leaving or exiting.
    /// </summary>
    public class InvertingCursorManager : IDisposable
    {
        private const uint OCR_NORMAL = 32512;
        private const uint OCR_IBEAM = 32513;
        private const uint OCR_HAND = 32649;
        private const uint SPI_SETCURSORS = 0x0057;

        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint cPlanes, uint cBitsPerPel, byte[] lpvBits);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        private static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

        [DllImport("user32.dll")]
        private static extern IntPtr CopyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        private static extern bool SetSystemCursor(IntPtr hcur, uint id);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

        private IntPtr _normalCursor = IntPtr.Zero;
        private IntPtr _handCursor = IntPtr.Zero;
        private bool _applied = false;
        private bool _enabled = false;
        private string _style = "";
        private int _size = 0;

        public bool IsApplied { get { return _applied; } }

        public InvertingCursorManager()
        {
            AppDomain.CurrentDomain.ProcessExit += delegate { RestoreSystemCursors(); };
        }

        public void Configure(bool enabled, string style, double size)
        {
            _enabled = enabled;
            string normStyle = string.IsNullOrEmpty(style) ? "ContrastRing" : style;
            int normSize = Math.Max(32, Math.Min(96, ((int)Math.Round(size / 2.0)) * 2));

            if (!_enabled)
            {
                RestoreSystemCursors();
                return;
            }

            if (normStyle != _style || normSize != _size || _normalCursor == IntPtr.Zero)
            {
                _style = normStyle;
                _size = normSize;
                RebuildCursors();
                if (_applied)
                {
                    ApplyCursorsNow();
                }
            }
        }

        public void UpdatePresence(bool cursorOnSnowblind)
        {
            if (!_enabled || _normalCursor == IntPtr.Zero)
            {
                if (_applied) RestoreSystemCursors();
                return;
            }

            if (cursorOnSnowblind && !_applied)
            {
                ApplyCursorsNow();
            }
            else if (!cursorOnSnowblind && _applied)
            {
                RestoreSystemCursors();
            }
        }

        private void ApplyCursorsNow()
        {
            if (_normalCursor == IntPtr.Zero) return;
            try
            {
                IntPtr c1 = CopyIcon(_normalCursor);
                if (c1 != IntPtr.Zero) SetSystemCursor(c1, OCR_NORMAL);

                IntPtr c2 = CopyIcon(_handCursor != IntPtr.Zero ? _handCursor : _normalCursor);
                if (c2 != IntPtr.Zero) SetSystemCursor(c2, OCR_HAND);

                IntPtr c3 = CopyIcon(_normalCursor);
                if (c3 != IntPtr.Zero) SetSystemCursor(c3, OCR_IBEAM);

                _applied = true;
            }
            catch { }
        }

        public void RestoreSystemCursors()
        {
            if (!_applied) return;
            try
            {
                SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);
            }
            catch { }
            _applied = false;
        }

        private void RebuildCursors()
        {
            DestroyCachedCursors();
            _normalCursor = BuildInvertedCursor(_size, _style, false);
            _handCursor = BuildInvertedCursor(_size, _style, true);
        }

        private void DestroyCachedCursors()
        {
            if (_normalCursor != IntPtr.Zero) { try { DestroyIcon(_normalCursor); } catch { } _normalCursor = IntPtr.Zero; }
            if (_handCursor != IntPtr.Zero) { try { DestroyIcon(_handCursor); } catch { } _handCursor = IntPtr.Zero; }
        }

        /// <summary>
        /// Builds a monochrome AND+XOR hardware cursor where every drawn pixel uses AND=1, XOR=1
        /// (true hardware screen-color inversion!). Hotspot sits cleanly at the center (arrow tip).
        /// </summary>
        public static IntPtr BuildInvertedCursor(int size, string style, bool isHoverHand)
        {
            int stride = ((size + 15) / 16) * 2; // 1bpp WORD-aligned
            int planeBytes = stride * size;
            byte[] bits = new byte[planeBytes * 2];

            // Initialize top half (AND mask) to all 1s = transparent background; bottom half (XOR mask) to 0s
            for (int i = 0; i < planeBytes; i++) bits[i] = 0xFF;

            int cx = size / 2;
            int cy = size / 2;

            Action<int, int> setInvertPixel = delegate(int x, int y)
            {
                if (x < 0 || x >= size || y < 0 || y >= size) return;
                int byteIdx = planeBytes + (y * stride) + (x >> 3);
                byte mask = (byte)(0x80 >> (x & 7));
                bits[byteIdx] |= mask; // AND=1 (already set), XOR=1 => Hardware Pixel Invert!
            };

            if (style == "Crosshair")
            {
                double outerR = (size * 0.36);
                double ringThick = isHoverHand ? 3.2 : 2.2;
                DrawCircle(setInvertPixel, cx, cy, outerR, ringThick, size);

                int gap = Math.Max(4, size / 10);
                int armEnd = (size / 2) - 2;
                int lineHalf = isHoverHand ? 1 : 0;
                for (int d = gap; d <= armEnd; d++)
                {
                    for (int t = -lineHalf; t <= lineHalf; t++)
                    {
                        setInvertPixel(cx + d, cy + t);
                        setInvertPixel(cx - d, cy + t);
                        setInvertPixel(cx + t, cy + d);
                        setInvertPixel(cx + t, cy - d);
                    }
                }
                // Crisp center pixel
                setInvertPixel(cx, cy);
            }
            else if (style == "Spotlight")
            {
                // Bold thick inverting halo ring + clean pointer arrow at center
                double outerR = (size / 2.0) - 2.5;
                double thick = isHoverHand ? Math.Max(5.5, size * 0.14) : Math.Max(4.2, size * 0.11);
                DrawCircle(setInvertPixel, cx, cy, outerR, thick, size);
                DrawPointerArrow(setInvertPixel, cx, cy, Math.Max(11, (int)(size * 0.30)));
            }
            else // ContrastRing (Default: sleek inverting ring glued around the inverting pointer arrow!)
            {
                double outerR = (size / 2.0) - 2.0;
                double thick = isHoverHand ? 3.4 : 2.3;
                DrawCircle(setInvertPixel, cx, cy, outerR, thick, size);

                if (isHoverHand)
                {
                    // Subtle inner confirmation ring when hovering clickable buttons/playlists
                    DrawCircle(setInvertPixel, cx, cy, outerR - 5.0, 1.3, size);
                }

                // Crisp classic pointer arrow starting at exact center hotspot (cx, cy)
                DrawPointerArrow(setInvertPixel, cx, cy, Math.Max(12, (int)(size * 0.32)));
            }

            IntPtr hMask = CreateBitmap(size, size * 2, 1, 1, bits);
            if (hMask == IntPtr.Zero) return IntPtr.Zero;

            ICONINFO ii = new ICONINFO
            {
                fIcon = false,
                xHotspot = cx,
                yHotspot = cy,
                hbmMask = hMask,
                hbmColor = IntPtr.Zero
            };

            IntPtr hCursor = CreateIconIndirect(ref ii);
            DeleteObject(hMask);
            return hCursor;
        }

        private static void DrawCircle(Action<int, int> setPixel, int cx, int cy, double radius, double thickness, int size)
        {
            double rOuter = radius;
            double rInner = Math.Max(1.0, radius - thickness);
            double rOut2 = rOuter * rOuter;
            double rIn2 = rInner * rInner;

            for (int y = 0; y < size; y++)
            {
                double dy = y - cy;
                double dy2 = dy * dy;
                for (int x = 0; x < size; x++)
                {
                    double dx = x - cx;
                    double d2 = dx * dx + dy2;
                    if (d2 <= rOut2 && d2 >= rIn2)
                    {
                        setPixel(x, y);
                    }
                }
            }
        }

        private static void DrawPointerArrow(Action<int, int> setPixel, int tipX, int tipY, int len)
        {
            // Classic sharp arrow polygon starting at (tipX, tipY) pointing down-right
            for (int dy = 0; dy <= len; dy++)
            {
                // Left edge goes straight down (x = 0), right diagonal goes at ~0.72 slope until 70% height
                int maxDx = (dy <= (int)(len * 0.72)) ? (int)Math.Round(dy * 0.72) : (int)Math.Round((len - dy) * 1.15);
                for (int dx = 0; dx <= maxDx; dx++)
                {
                    setPixel(tipX + dx, tipY + dy);
                }
            }
            // Small diagonal tail stem
            int stemStart = (int)(len * 0.68);
            int stemLen = Math.Max(4, len / 3);
            for (int s = 0; s < stemLen; s++)
            {
                int sx = tipX + (int)(len * 0.28) + (int)Math.Round(s * 0.48);
                int sy = tipY + stemStart + s;
                setPixel(sx, sy);
                setPixel(sx + 1, sy);
                setPixel(sx + 2, sy);
            }
        }

        public void Dispose()
        {
            RestoreSystemCursors();
            DestroyCachedCursors();
        }
    }
}
