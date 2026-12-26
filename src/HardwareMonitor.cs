using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SnowblindMusic
{
    public class HardwareSnapshot
    {
        public double CpuUsagePercent { get; set; }
        public bool HasCpuTemp { get; set; }
        public double CpuTempC { get; set; }

        public bool HasGpu { get; set; }
        public string GpuName { get; set; }
        public double GpuUsagePercent { get; set; }
        public bool HasGpuTemp { get; set; }
        public double GpuTempC { get; set; }
        public double VramUsedGb { get; set; }
        public double VramTotalGb { get; set; }

        public double RamUsagePercent { get; set; }
        public double RamUsedGb { get; set; }
        public double RamTotalGb { get; set; }

        public HardwareSnapshot()
        {
            GpuName = "";
        }
    }

    public class HardwareMonitor : IDisposable
    {
        // --- Win32 CPU & RAM ---
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint LowDateTime;
            public uint HighDateTime;
            public ulong ToUInt64() { return ((ulong)HighDateTime << 32) | LowDateTime; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        // --- NVIDIA NVML (direct C:\Windows\System32\nvml.dll — zero process spawn!) ---
        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint Gpu;
            public uint Memory;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlMemory
        {
            public ulong Total;
            public ulong Free;
            public ulong Used;
        }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlInit_v2")]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlShutdown")]
        private static extern int nvmlShutdown();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetName")]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetTemperature")]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensorType, out uint temp);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetUtilizationRates")]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetMemoryInfo")]
        private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

        private bool _nvmlInitialized = false;
        private IntPtr _nvmlDevice = IntPtr.Zero;
        private string _nvmlGpuName = "";
        private bool _nvmlChecked = false;

        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasPrevCpu;

        private Timer _pollTimer;
        private volatile bool _enabled;
        private int _polling;

        public HardwareSnapshot Current { get; private set; }
        public event Action<HardwareSnapshot> Updated;

        public HardwareMonitor()
        {
            Current = new HardwareSnapshot();
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (enabled)
            {
                if (_pollTimer == null)
                {
                    _pollTimer = new Timer(PollCallback, null, 150, 2000);
                }
            }
            else
            {
                if (_pollTimer != null)
                {
                    _pollTimer.Dispose();
                    _pollTimer = null;
                }
            }
        }

        private void InitNvmlIfNeeded()
        {
            if (_nvmlChecked) return;
            _nvmlChecked = true;
            try
            {
                if (nvmlInit_v2() == 0)
                {
                    _nvmlInitialized = true;
                    IntPtr dev;
                    if (nvmlDeviceGetHandleByIndex_v2(0, out dev) == 0)
                    {
                        _nvmlDevice = dev;
                        StringBuilder sb = new StringBuilder(96);
                        if (nvmlDeviceGetName(dev, sb, (uint)sb.Capacity) == 0)
                        {
                            _nvmlGpuName = sb.ToString();
                        }
                    }
                }
            }
            catch
            {
                _nvmlInitialized = false;
                _nvmlDevice = IntPtr.Zero;
            }
        }

        private void PollCallback(object state)
        {
            if (!_enabled) return;
            if (Interlocked.Exchange(ref _polling, 1) != 0) return;
            try
            {
                HardwareSnapshot snap = ReadSnapshot();
                Current = snap;
                if (Updated != null) Updated(snap);
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref _polling, 0);
            }
        }

        public HardwareSnapshot ReadSnapshot()
        {
            HardwareSnapshot s = new HardwareSnapshot();

            // 1. CPU Utilization via GetSystemTimes
            try
            {
                FILETIME idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    ulong i = idle.ToUInt64();
                    ulong k = kernel.ToUInt64();
                    ulong u = user.ToUInt64();
                    if (_hasPrevCpu)
                    {
                        ulong di = i - _prevIdle;
                        ulong dk = k - _prevKernel;
                        ulong du = u - _prevUser;
                        ulong total = dk + du;
                        if (total > 0)
                        {
                            double busy = (double)(total - di) / (double)total * 100.0;
                            s.CpuUsagePercent = Math.Max(0, Math.Min(100, busy));
                        }
                    }
                    _prevIdle = i;
                    _prevKernel = k;
                    _prevUser = u;
                    _hasPrevCpu = true;
                }
            }
            catch { }

            // 2. RAM via GlobalMemoryStatusEx
            try
            {
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref mem) && mem.ullTotalPhys > 0)
                {
                    double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                    s.RamTotalGb = totalGb;
                    s.RamUsedGb = usedGb;
                    s.RamUsagePercent = mem.dwMemoryLoad;
                }
            }
            catch { }

            // 3. NVIDIA GPU via direct NVML P/Invoke
            InitNvmlIfNeeded();
            if (_nvmlInitialized && _nvmlDevice != IntPtr.Zero)
            {
                try
                {
                    s.HasGpu = true;
                    s.GpuName = _nvmlGpuName;

                    uint temp;
                    if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out temp) == 0 && temp > 0 && temp < 130)
                    {
                        s.HasGpuTemp = true;
                        s.GpuTempC = temp;
                    }

                    NvmlUtilization util;
                    if (nvmlDeviceGetUtilizationRates(_nvmlDevice, out util) == 0)
                    {
                        s.GpuUsagePercent = util.Gpu;
                    }

                    NvmlMemory memInfo;
                    if (nvmlDeviceGetMemoryInfo(_nvmlDevice, out memInfo) == 0 && memInfo.Total > 0)
                    {
                        s.VramTotalGb = memInfo.Total / (1024.0 * 1024.0 * 1024.0);
                        s.VramUsedGb = memInfo.Used / (1024.0 * 1024.0 * 1024.0);
                    }
                }
                catch { }
            }

            // 4. Optional LibreHardwareMonitor / OpenHardwareMonitor WMI (CPU temp + AMD/Intel GPU fallback)
            TryReadHardwareMonitorWmi(@"root\LibreHardwareMonitor", s);
            if (!s.HasCpuTemp || !s.HasGpu)
            {
                TryReadHardwareMonitorWmi(@"root\OpenHardwareMonitor", s);
            }

            // 5. Core Temp shared memory fallback for CPU temp
            if (!s.HasCpuTemp)
            {
                TryReadCoreTempSharedMemory(s);
            }

            // 6. Windows ThermalZone WMI fallback for CPU temp
            if (!s.HasCpuTemp)
            {
                TryReadWindowsThermalZone(s);
            }

            return s;
        }

        private static void TryReadHardwareMonitorWmi(string ns, HardwareSnapshot s)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(ns, "SELECT Name, SensorType, Value, Identifier FROM Sensor"))
                {
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string stype = Convert.ToString(obj["SensorType"]) ?? "";
                        string name = (Convert.ToString(obj["Name"]) ?? "").ToLowerInvariant();
                        string ident = (Convert.ToString(obj["Identifier"]) ?? "").ToLowerInvariant();
                        double val = Convert.ToDouble(obj["Value"]);

                        if (stype == "Temperature")
                        {
                            if (!s.HasCpuTemp && ident.Contains("cpu") && val > 5 && val < 125)
                            {
                                if (name.Contains("package") || name.Contains("tctl") || name.Contains("tdie") || name.Contains("core average") || name.Contains("core max"))
                                {
                                    s.HasCpuTemp = true;
                                    s.CpuTempC = val;
                                }
                            }
                            else if (!s.HasGpuTemp && ident.Contains("gpu") && val > 5 && val < 125)
                            {
                                if (name.Contains("core") || name.Contains("gpu"))
                                {
                                    s.HasGpu = true;
                                    s.HasGpuTemp = true;
                                    s.GpuTempC = val;
                                }
                            }
                        }
                        else if (stype == "Load" && !s.HasGpu && ident.Contains("gpu") && name.Contains("core"))
                        {
                            s.HasGpu = true;
                            s.GpuUsagePercent = val;
                        }
                    }
                }
            }
            catch { }
        }

        private static void TryReadCoreTempSharedMemory(HardwareSnapshot s)
        {
            try
            {
                using (MemoryMappedFile mmf = MemoryMappedFile.OpenExisting("CoreTempMappingObject"))
                using (MemoryMappedViewAccessor acc = mmf.CreateViewAccessor(0, 2048, MemoryMappedFileAccess.Read))
                {
                    // CoreTemp layout: uiLoad[256] (1024 bytes), uiTjMax[128] (512 bytes), uiCoreCnt (4), uiCPUCnt (4), fTemp[256] (starts at 1544)
                    uint coreCnt = acc.ReadUInt32(1536);
                    if (coreCnt > 0 && coreCnt <= 128)
                    {
                        float maxT = 0;
                        for (int i = 0; i < (int)coreCnt; i++)
                        {
                            float t = acc.ReadSingle(1544 + i * 4);
                            if (t > maxT && t < 125) maxT = t;
                        }
                        if (maxT > 5)
                        {
                            s.HasCpuTemp = true;
                            s.CpuTempC = maxT;
                        }
                    }
                }
            }
            catch { }
        }

        private static void TryReadWindowsThermalZone(HardwareSnapshot s)
        {
            // Method A: HighPrecisionTemperature (often works without Admin)
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\CIMV2",
                    "SELECT HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                {
                    double best = 0;
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        double hp = Convert.ToDouble(obj["HighPrecisionTemperature"]);
                        double c = (hp > 2000) ? ((hp / 10.0) - 273.15) : 0;
                        if (c <= 5 || c >= 120)
                        {
                            double raw = Convert.ToDouble(obj["Temperature"]);
                            if (raw > 273 && raw < 400) c = raw - 273.15;
                        }
                        if (c > best && c > 15 && c < 115) best = c;
                    }
                    if (best > 15)
                    {
                        s.HasCpuTemp = true;
                        s.CpuTempC = best;
                        return;
                    }
                }
            }
            catch { }

            // Method B: MSAcpi_ThermalZoneTemperature (when elevated)
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\WMI",
                    "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    double best = 0;
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        double k10 = Convert.ToDouble(obj["CurrentTemperature"]);
                        double c = (k10 / 10.0) - 273.15;
                        if (c > best && c > 15 && c < 115) best = c;
                    }
                    if (best > 15)
                    {
                        s.HasCpuTemp = true;
                        s.CpuTempC = best;
                    }
                }
            }
            catch { }
        }

        public void Dispose()
        {
            SetEnabled(false);
            if (_nvmlInitialized)
            {
                try { nvmlShutdown(); } catch { }
                _nvmlInitialized = false;
            }
        }
    }
}
