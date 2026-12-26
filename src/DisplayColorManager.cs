using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace SnowblindMusic
{
    /// <summary>
    /// Per-monitor hardware Gamma LUT controller (NVIDIA Control Panel style Brightness / Contrast / Gamma)
    /// plus per-monitor Windows Night Light counter-compensation for transparent Snowblind LCDs.
    /// </summary>
    public class DisplayColorManager : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct RAMP
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Red;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Green;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Blue;
        }

        [DllImport("gdi32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr CreateDC(string lpszDriver, string lpszDevice, string lpszOutput, IntPtr lpInitData);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool GetDeviceGammaRamp(IntPtr hdc, ref RAMP lpRamp);

        [DllImport("gdi32.dll")]
        private static extern bool SetDeviceGammaRamp(IntPtr hdc, ref RAMP lpRamp);

        private string _activeDevice = "";
        private bool _hasSavedOriginal = false;
        private RAMP _originalRamp;
        private AppConfig _config;
        private Timer _nightLightWatcher;
        private bool _lastNightLightState = false;

        public bool IsWindowsNightLightActive { get; private set; }
        public bool LastApplySucceeded { get; private set; }

        public void Configure(AppConfig config, MonitorEntry snowblindMonitor)
        {
            _config = config;
            string newDev = snowblindMonitor != null ? (snowblindMonitor.DeviceName ?? "") : "";

            // If target monitor changed, restore old monitor's original gamma first
            if (!string.IsNullOrEmpty(_activeDevice) &&
                !string.Equals(_activeDevice, newDev, StringComparison.OrdinalIgnoreCase))
            {
                RestoreOriginal();
            }

            _activeDevice = newDev;
            IsWindowsNightLightActive = DetectWindowsNightLight();
            _lastNightLightState = IsWindowsNightLightActive;

            bool needsLut = config != null && (config.EnableDisplayColor || config.EnableAntiNightLight);
            if (needsLut && !string.IsNullOrEmpty(_activeDevice))
            {
                CaptureOriginalIfNeeded(_activeDevice);
                ApplyCurrentRamp();
                StartWatcher();
            }
            else
            {
                StopWatcher();
                RestoreOriginal();
            }
        }

        private void StartWatcher()
        {
            if (_nightLightWatcher == null)
            {
                _nightLightWatcher = new Timer(WatcherTick, null, 2500, 3000);
            }
        }

        private void StopWatcher()
        {
            if (_nightLightWatcher != null)
            {
                _nightLightWatcher.Dispose();
                _nightLightWatcher = null;
            }
        }

        private void WatcherTick(object state)
        {
            try
            {
                bool nl = DetectWindowsNightLight();
                IsWindowsNightLightActive = nl;
                if (nl != _lastNightLightState)
                {
                    _lastNightLightState = nl;
                    ApplyCurrentRamp();
                }
            }
            catch { }
        }

        private void CaptureOriginalIfNeeded(string deviceName)
        {
            if (_hasSavedOriginal || string.IsNullOrEmpty(deviceName)) return;
            IntPtr hdc = CreateDC(null, deviceName, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero) return;
            try
            {
                RAMP r = new RAMP { Red = new ushort[256], Green = new ushort[256], Blue = new ushort[256] };
                if (GetDeviceGammaRamp(hdc, ref r))
                {
                    _originalRamp = r;
                    _hasSavedOriginal = true;
                }
            }
            finally
            {
                DeleteDC(hdc);
            }
        }

        public void ApplyCurrentRamp()
        {
            if (_config == null || string.IsNullOrEmpty(_activeDevice)) return;

            bool useColor = _config.EnableDisplayColor;
            bool useAntiNl = _config.EnableAntiNightLight &&
                             (!_config.AntiNightLightAutoOnly || IsWindowsNightLightActive);

            if (!useColor && !useAntiNl)
            {
                RestoreOriginal();
                return;
            }

            double brightness = useColor ? (_config.DisplayBrightness / 100.0) : 0.0; // -0.5 .. +0.5
            double contrast = useColor ? (1.0 + _config.DisplayContrast / 100.0) : 1.0; // 0.5 .. 2.0
            double gamma = useColor ? Math.Max(0.45, Math.Min(2.8, _config.DisplayGamma)) : 1.0;

            // Counter-warmth RGB multipliers to neutralize Windows Night Light amber tint on Snowblind LCD
            double rMul = 1.0;
            double gMul = 1.0;
            double bMul = 1.0;
            if (useAntiNl)
            {
                double strength = Math.Max(0.0, Math.Min(1.0, _config.AntiNightLightStrength / 100.0));
                // Reduce red & slight green to shift color temperature back to crisp cool daylight white
                rMul = 1.0 - (0.36 * strength);
                gMul = 1.0 - (0.14 * strength);
                bMul = 1.0;
            }

            RAMP ramp = new RAMP
            {
                Red = new ushort[256],
                Green = new ushort[256],
                Blue = new ushort[256]
            };

            double invGamma = 1.0 / gamma;

            for (int i = 0; i < 256; i++)
            {
                double x = i / 255.0;
                // NVIDIA Control Panel style curve: gamma -> contrast around 0.5 -> brightness offset
                double v = Math.Pow(x, invGamma);
                v = ((v - 0.5) * contrast) + 0.5 + brightness;
                v = Math.Max(0.0, Math.Min(1.0, v));

                // Optional Snowblind white-clip boost: keeps highlights bright transparent white
                double vr = Math.Max(0.0, Math.Min(1.0, v * rMul));
                double vg = Math.Max(0.0, Math.Min(1.0, v * gMul));
                double vb = Math.Max(0.0, Math.Min(1.0, v * bMul));

                ramp.Red[i] = (ushort)Math.Round(vr * 65535.0);
                ramp.Green[i] = (ushort)Math.Round(vg * 65535.0);
                ramp.Blue[i] = (ushort)Math.Round(vb * 65535.0);
            }

            IntPtr hdc = CreateDC(null, _activeDevice, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero)
            {
                LastApplySucceeded = false;
                return;
            }
            try
            {
                LastApplySucceeded = SetDeviceGammaRamp(hdc, ref ramp);
            }
            finally
            {
                DeleteDC(hdc);
            }
        }

        public void RestoreOriginal()
        {
            if (string.IsNullOrEmpty(_activeDevice)) return;
            IntPtr hdc = CreateDC(null, _activeDevice, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero) return;
            try
            {
                if (_hasSavedOriginal)
                {
                    SetDeviceGammaRamp(hdc, ref _originalRamp);
                }
                else
                {
                    RAMP id = CreateIdentityRamp();
                    SetDeviceGammaRamp(hdc, ref id);
                }
            }
            finally
            {
                DeleteDC(hdc);
                _hasSavedOriginal = false;
            }
        }

        private static RAMP CreateIdentityRamp()
        {
            RAMP r = new RAMP { Red = new ushort[256], Green = new ushort[256], Blue = new ushort[256] };
            for (int i = 0; i < 256; i++)
            {
                ushort val = (ushort)(i * 257);
                r.Red[i] = val;
                r.Green[i] = val;
                r.Blue[i] = val;
            }
            return r;
        }

        /// <summary>
        /// Reads Windows 10/11 Night Light (Blue Light Reduction) state from CloudStore registry.
        /// </summary>
        public static bool DetectWindowsNightLight()
        {
            const string keyPath = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath, false))
                {
                    if (key == null) return false;
                    byte[] data = key.GetValue("Data") as byte[];
                    if (data == null || data.Length < 25) return false;

                    // Standard Windows 10/11 Night Light state signature: byte[18] == 0x15 when ON (0x13 when OFF)
                    // Also check payload marker 0x10 0x00 (ON) at offset 23..24
                    if (data[18] == 0x15 && data[23] == 0x10 && data[24] == 0x00) return true;
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        public void Dispose()
        {
            StopWatcher();
            RestoreOriginal();
        }
    }
}
