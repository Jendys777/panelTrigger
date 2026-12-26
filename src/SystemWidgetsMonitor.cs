using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

namespace SnowblindMusic
{
    public class NetworkSnapshot
    {
        public double DownloadBytesPerSec { get; set; }
        public double UploadBytesPerSec { get; set; }
        public List<double> DownloadHistory { get; set; }
        public List<double> UploadHistory { get; set; }

        public NetworkSnapshot()
        {
            DownloadHistory = new List<double>();
            UploadHistory = new List<double>();
        }
    }

    public class DriveUsageInfo
    {
        public string Name { get; set; }
        public double UsedGb { get; set; }
        public double TotalGb { get; set; }
        public double UsedPercent { get; set; }
    }

    public class StorageSnapshot
    {
        public TimeSpan Uptime { get; set; }
        public List<DriveUsageInfo> Drives { get; set; }

        public StorageSnapshot()
        {
            Drives = new List<DriveUsageInfo>();
        }
    }

    /// <summary>
    /// Real-time Windows WASAPI Loopback capture + 1024-point Radix-2 FFT spectrum analyzer.
    /// Captures actual system audio frequencies (sub-bass -> mids -> vocals -> treble) with zero external DLLs!
    /// </summary>
    public class WasapiSpectrumAnalyzer : IDisposable
    {
        private const int FFT_SIZE = 1024;
        private const int AUDCLNT_SHAREMODE_SHARED = 0;
        private const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        private const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x00000002;

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out int pdwState);
        }

        [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            int Initialize(int ShareMode, uint StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
            int GetBufferSize(out uint pNumBufferFrames);
            int GetStreamLatency(out long phnsLatency);
            int GetCurrentPadding(out uint pNumPaddingFrames);
            int IsFormatSupported(int ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            int GetMixFormat(out IntPtr ppDeviceFormat);
            int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            int Start();
            int Stop();
            int Reset();
            int SetEventHandle(IntPtr eventHandle);
            int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            int ReleaseBuffer(uint numFramesRead);
            int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        private static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00aa00389b71");

        private readonly object _ringLock = new object();
        private readonly float[] _ring = new float[FFT_SIZE];
        private int _ringWritePos = 0;
        private int _sampleRate = 48000;
        private DateTime _lastAudioUtc = DateTime.MinValue;

        private readonly double[] _hann = new double[FFT_SIZE];
        private readonly double[] _fftReal = new double[FFT_SIZE];
        private readonly double[] _fftImag = new double[FFT_SIZE];
        private double _autoGain = 0.25;

        private Thread _captureThread;
        private volatile bool _running = false;
        private volatile bool _isCapturing = false;

        public bool IsCapturing { get { return _isCapturing; } }

        public WasapiSpectrumAnalyzer()
        {
            for (int i = 0; i < FFT_SIZE; i++)
            {
                _hann[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FFT_SIZE - 1)));
            }
        }

        public void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                if (_running) return;
                _running = true;
                _captureThread = new Thread(CaptureLoop);
                _captureThread.IsBackground = true;
                _captureThread.SetApartmentState(ApartmentState.MTA);
                _captureThread.Start();
            }
            else
            {
                _running = false;
                _isCapturing = false;
            }
        }

        private void CaptureLoop()
        {
            while (_running)
            {
                IMMDeviceEnumerator enumerator = null;
                IMMDevice device = null;
                IAudioClient audioClient = null;
                IAudioCaptureClient captureClient = null;
                IntPtr formatPtr = IntPtr.Zero;

                try
                {
                    enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                    if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device) != 0 || device == null)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    string activeDeviceId = "";
                    try { device.GetId(out activeDeviceId); } catch { activeDeviceId = ""; }

                    Guid iidClient = IID_IAudioClient;
                    object clientObj;
                    if (device.Activate(ref iidClient, 23 /* CLSCTX_ALL */, IntPtr.Zero, out clientObj) != 0 || clientObj == null)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }
                    audioClient = (IAudioClient)clientObj;

                    if (audioClient.GetMixFormat(out formatPtr) != 0 || formatPtr == IntPtr.Zero)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    ushort formatTag = (ushort)Marshal.ReadInt16(formatPtr, 0);
                    ushort channels = (ushort)Marshal.ReadInt16(formatPtr, 2);
                    int sampleRate = Marshal.ReadInt32(formatPtr, 4);
                    ushort blockAlign = (ushort)Marshal.ReadInt16(formatPtr, 12);
                    ushort bitsPerSample = (ushort)Marshal.ReadInt16(formatPtr, 14);

                    bool isFloat = (formatTag == 3 && bitsPerSample == 32);
                    if (formatTag == 0xFFFE && bitsPerSample == 32)
                    {
                        byte[] guidBytes = new byte[16];
                        Marshal.Copy(IntPtr.Add(formatPtr, 24), guidBytes, 0, 16);
                        Guid subFormat = new Guid(guidBytes);
                        isFloat = (subFormat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT);
                    }

                    if (channels < 1) channels = 2;
                    if (sampleRate < 8000 || sampleRate > 384000) sampleRate = 48000;
                    _sampleRate = sampleRate;

                    int hrInit = audioClient.Initialize(
                        AUDCLNT_SHAREMODE_SHARED,
                        AUDCLNT_STREAMFLAGS_LOOPBACK,
                        500000, // 50 ms buffer
                        0,
                        formatPtr,
                        IntPtr.Zero);

                    Marshal.FreeCoTaskMem(formatPtr);
                    formatPtr = IntPtr.Zero;

                    if (hrInit != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    Guid iidCap = IID_IAudioCaptureClient;
                    object capObj;
                    if (audioClient.GetService(ref iidCap, out capObj) != 0 || capObj == null)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }
                    captureClient = (IAudioCaptureClient)capObj;

                    if (audioClient.Start() != 0)
                    {
                        Thread.Sleep(1500);
                        continue;
                    }

                    _isCapturing = true;
                    byte[] rawBuf = new byte[65536];
                    DateTime lastDeviceCheck = DateTime.UtcNow;

                    while (_running)
                    {
                        // Detect Windows default audio device change (e.g. switching speakers <-> headphones) every ~1s!
                        if ((DateTime.UtcNow - lastDeviceCheck).TotalMilliseconds >= 1000)
                        {
                            lastDeviceCheck = DateTime.UtcNow;
                            IMMDevice checkDev = null;
                            try
                            {
                                if (enumerator.GetDefaultAudioEndpoint(0, 1, out checkDev) == 0 && checkDev != null)
                                {
                                    string curId = "";
                                    if (checkDev.GetId(out curId) == 0 && !string.IsNullOrEmpty(curId) &&
                                        !string.Equals(curId, activeDeviceId, StringComparison.OrdinalIgnoreCase))
                                    {
                                        break; // Reconnect immediately to newly selected headphones/speakers!
                                    }
                                }
                            }
                            catch { }
                            finally
                            {
                                try { if (checkDev != null) Marshal.ReleaseComObject(checkDev); } catch { }
                            }
                        }

                        uint packetFrames = 0;
                        int hrNext = captureClient.GetNextPacketSize(out packetFrames);
                        if (hrNext != 0) break; // Device disconnected/changed -> reconnect cleanly

                        if (packetFrames == 0)
                        {
                            Thread.Sleep(10);
                            continue;
                        }

                        while (packetFrames > 0 && _running)
                        {
                            IntPtr dataPtr;
                            uint numFrames;
                            uint flags;
                            ulong devPos;
                            ulong qpcPos;

                            if (captureClient.GetBuffer(out dataPtr, out numFrames, out flags, out devPos, out qpcPos) != 0)
                            {
                                break;
                            }

                            try
                            {
                                int byteCount = (int)(numFrames * blockAlign);
                                bool silent = ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0) || dataPtr == IntPtr.Zero;

                                if (!silent && byteCount > 0)
                                {
                                    if (byteCount > rawBuf.Length) rawBuf = new byte[byteCount];
                                    Marshal.Copy(dataPtr, rawBuf, 0, byteCount);

                                    lock (_ringLock)
                                    {
                                        int step = blockAlign;
                                        for (int f = 0; f < numFrames; f++)
                                        {
                                            int offset = f * step;
                                            float mono = 0f;
                                            if (isFloat)
                                            {
                                                for (int ch = 0; ch < channels; ch++)
                                                {
                                                    mono += BitConverter.ToSingle(rawBuf, offset + ch * 4);
                                                }
                                                mono /= channels;
                                            }
                                            else if (bitsPerSample == 16)
                                            {
                                                for (int ch = 0; ch < channels; ch++)
                                                {
                                                    mono += BitConverter.ToInt16(rawBuf, offset + ch * 2) / 32768f;
                                                }
                                                mono /= channels;
                                            }
                                            _ring[_ringWritePos] = mono;
                                            _ringWritePos = (_ringWritePos + 1) & (FFT_SIZE - 1);
                                        }
                                        _lastAudioUtc = DateTime.UtcNow;
                                    }
                                }
                                else if (numFrames > 0)
                                {
                                    lock (_ringLock)
                                    {
                                        for (int f = 0; f < numFrames; f++)
                                        {
                                            _ring[_ringWritePos] = 0f;
                                            _ringWritePos = (_ringWritePos + 1) & (FFT_SIZE - 1);
                                        }
                                    }
                                }
                            }
                            finally
                            {
                                captureClient.ReleaseBuffer(numFrames);
                            }

                            if (captureClient.GetNextPacketSize(out packetFrames) != 0) break;
                        }
                    }

                    try { audioClient.Stop(); } catch { }
                }
                catch
                {
                    Thread.Sleep(1200);
                }
                finally
                {
                    _isCapturing = false;
                    if (formatPtr != IntPtr.Zero) { try { Marshal.FreeCoTaskMem(formatPtr); } catch { } }
                    try { if (captureClient != null) Marshal.ReleaseComObject(captureClient); } catch { }
                    try { if (audioClient != null) Marshal.ReleaseComObject(audioClient); } catch { }
                    try { if (device != null) Marshal.ReleaseComObject(device); } catch { }
                    try { if (enumerator != null) Marshal.ReleaseComObject(enumerator); } catch { }
                }
            }
        }

        /// <summary>
        /// Computes real logarithmic frequency spectrum bands (0.0 .. 1.0) representing bass -> mids -> treble.
        /// </summary>
        public double[] GetSpectrumBands(int bandCount)
        {
            if (bandCount < 4) bandCount = 4;
            double[] bands = new double[bandCount];

            // If no audio packets recently (silence), return zeros cleanly
            if ((DateTime.UtcNow - _lastAudioUtc).TotalMilliseconds > 280)
            {
                return bands;
            }

            lock (_ringLock)
            {
                int pos = _ringWritePos;
                for (int i = 0; i < FFT_SIZE; i++)
                {
                    double sample = _ring[(pos + i) & (FFT_SIZE - 1)];
                    _fftReal[i] = sample * _hann[i];
                    _fftImag[i] = 0.0;
                }
            }

            RunRadix2Fft(_fftReal, _fftImag);

            int half = FFT_SIZE / 2;
            double binHz = (double)_sampleRate / FFT_SIZE;
            double minFreq = 36.0;
            double maxFreq = Math.Min(14000.0, (_sampleRate * 0.45));
            double logMin = Math.Log(minFreq);
            double logMax = Math.Log(maxFreq);

            double frameMax = 0.0;
            double[] raw = new double[bandCount];

            for (int b = 0; b < bandCount; b++)
            {
                double f0 = Math.Exp(logMin + (logMax - logMin) * b / bandCount);
                double f1 = Math.Exp(logMin + (logMax - logMin) * (b + 1) / bandCount);

                double exactPos0 = f0 / binHz;
                double exactPos1 = f1 / binHz;
                int idx0 = Math.Max(1, (int)Math.Floor(exactPos0));
                int idx1 = Math.Min(half - 1, Math.Max(idx0, (int)Math.Ceiling(exactPos1)));

                double val;
                if (idx1 - idx0 <= 1)
                {
                    // Smooth fractional interpolation when bandCount is high (e.g. 64-128 bars) so bass never staircases!
                    double mid = Math.Max(1.0, Math.Min(half - 1.001, (exactPos0 + exactPos1) * 0.5));
                    int k0 = (int)Math.Floor(mid);
                    int k1 = Math.Min(half - 1, k0 + 1);
                    double frac = mid - k0;
                    double m0 = Math.Sqrt(_fftReal[k0] * _fftReal[k0] + _fftImag[k0] * _fftImag[k0]) / (FFT_SIZE * 0.25);
                    double m1 = Math.Sqrt(_fftReal[k1] * _fftReal[k1] + _fftImag[k1] * _fftImag[k1]) / (FFT_SIZE * 0.25);
                    val = m0 * (1.0 - frac) + m1 * frac;
                }
                else
                {
                    // Take peak + average blend in wider upper bands for punchy transients
                    double peakMag = 0.0;
                    double sumMag = 0.0;
                    int cnt = 0;
                    for (int k = idx0; k <= idx1; k++)
                    {
                        double mag = Math.Sqrt(_fftReal[k] * _fftReal[k] + _fftImag[k] * _fftImag[k]) / (FFT_SIZE * 0.25);
                        if (mag > peakMag) peakMag = mag;
                        sumMag += mag;
                        cnt++;
                    }
                    val = cnt > 0 ? (peakMag * 0.72 + (sumMag / cnt) * 0.28) : 0.0;
                }

                // Strong perceptual tilt for mids & highs so vocals and hi-hats dance evenly with bass
                double t = (double)b / Math.Max(1, bandCount - 1);
                double tilt = 0.48 + (2.45 * Math.Pow(t, 1.15));
                val *= tilt;

                raw[b] = val;
                if (val > frameMax) frameMax = val;
            }

            // Responsive auto-gain so active music consistently fills 85-98% of visualizer height
            if (frameMax > 0.0015)
            {
                if (frameMax > _autoGain)
                    _autoGain = _autoGain * 0.55 + frameMax * 0.45;
                else
                    _autoGain = _autoGain * 0.975 + Math.Max(0.035, frameMax) * 0.025;
            }

            double normDiv = Math.Max(0.03, _autoGain * 0.92);
            for (int b = 0; b < bandCount; b++)
            {
                double n = raw[b] / normDiv;
                // Expressive perceptual curve so mid-energy bands rise cleanly
                n = Math.Pow(Math.Max(0.0, Math.Min(1.2, n)), 0.60);
                bands[b] = Math.Max(0.0, Math.Min(1.0, n));
            }

            return bands;
        }

        private static void RunRadix2Fft(double[] real, double[] imag)
        {
            int n = real.Length;
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < j)
                {
                    double tr = real[i]; real[i] = real[j]; real[j] = tr;
                    double ti = imag[i]; imag[i] = imag[j]; imag[j] = ti;
                }
                int m = n >> 1;
                while (m >= 1 && j >= m)
                {
                    j -= m;
                    m >>= 1;
                }
                j += m;
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                double wlenR = Math.Cos(ang);
                double wlenI = Math.Sin(ang);
                int halfLen = len >> 1;

                for (int i = 0; i < n; i += len)
                {
                    double wR = 1.0;
                    double wI = 0.0;
                    for (int k = 0; k < halfLen; k++)
                    {
                        int u = i + k;
                        int v = u + halfLen;
                        double vr = real[v] * wR - imag[v] * wI;
                        double vi = real[v] * wI + imag[v] * wR;

                        real[v] = real[u] - vr;
                        imag[v] = imag[u] - vi;
                        real[u] += vr;
                        imag[u] += vi;

                        double nwR = wR * wlenR - wI * wlenI;
                        wI = wR * wlenI + wI * wlenR;
                        wR = nwR;
                    }
                }
            }
        }

        public void Dispose()
        {
            SetEnabled(false);
        }
    }

    public class SystemWidgetsMonitor : IDisposable
    {
        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        private Timer _netTimer;
        private Timer _storageTimer;
        private bool _netEnabled;
        private bool _storageEnabled;

        private long _prevRx;
        private long _prevTx;
        private DateTime _prevNetTime = DateTime.MinValue;
        private readonly List<double> _dlHist = new List<double>();
        private readonly List<double> _ulHist = new List<double>();

        public NetworkSnapshot CurrentNetwork { get; private set; }
        public StorageSnapshot CurrentStorage { get; private set; }

        public event Action<NetworkSnapshot> NetworkUpdated;
        public event Action<StorageSnapshot> StorageUpdated;

        public SystemWidgetsMonitor()
        {
            CurrentNetwork = new NetworkSnapshot();
            CurrentStorage = new StorageSnapshot();
            for (int i = 0; i < 24; i++)
            {
                _dlHist.Add(0);
                _ulHist.Add(0);
            }
        }

        public void Configure(bool enableNetwork, bool enableStorage)
        {
            _netEnabled = enableNetwork;
            _storageEnabled = enableStorage;

            if (_netEnabled)
            {
                if (_netTimer == null)
                {
                    _prevNetTime = DateTime.MinValue;
                    _netTimer = new Timer(PollNetwork, null, 150, 1000);
                }
            }
            else if (_netTimer != null)
            {
                _netTimer.Dispose();
                _netTimer = null;
            }

            if (_storageEnabled)
            {
                if (_storageTimer == null)
                {
                    _storageTimer = new Timer(PollStorage, null, 200, 15000);
                }
            }
            else if (_storageTimer != null)
            {
                _storageTimer.Dispose();
                _storageTimer = null;
            }
        }

        private void PollNetwork(object state)
        {
            if (!_netEnabled) return;
            try
            {
                long rx = 0;
                long tx = 0;
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface nic in nics)
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    IPv4InterfaceStatistics stats = nic.GetIPv4Statistics();
                    rx += stats.BytesReceived;
                    tx += stats.BytesSent;
                }

                DateTime now = DateTime.UtcNow;
                double dl = 0;
                double ul = 0;

                if (_prevNetTime != DateTime.MinValue)
                {
                    double dt = (now - _prevNetTime).TotalSeconds;
                    if (dt > 0.2)
                    {
                        long dRx = rx - _prevRx;
                        long dTx = tx - _prevTx;
                        if (dRx >= 0) dl = dRx / dt;
                        if (dTx >= 0) ul = dTx / dt;
                    }
                }

                _prevRx = rx;
                _prevTx = tx;
                _prevNetTime = now;

                _dlHist.Add(dl);
                if (_dlHist.Count > 24) _dlHist.RemoveAt(0);
                _ulHist.Add(ul);
                if (_ulHist.Count > 24) _ulHist.RemoveAt(0);

                NetworkSnapshot snap = new NetworkSnapshot();
                snap.DownloadBytesPerSec = dl;
                snap.UploadBytesPerSec = ul;
                snap.DownloadHistory = new List<double>(_dlHist);
                snap.UploadHistory = new List<double>(_ulHist);

                CurrentNetwork = snap;
                if (NetworkUpdated != null) NetworkUpdated(snap);
            }
            catch { }
        }

        private void PollStorage(object state)
        {
            if (!_storageEnabled) return;
            try
            {
                StorageSnapshot snap = new StorageSnapshot();
                snap.Uptime = TimeSpan.FromMilliseconds(GetTickCount64());

                DriveInfo[] drives = DriveInfo.GetDrives();
                foreach (DriveInfo d in drives)
                {
                    try
                    {
                        if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                        double total = d.TotalSize / (1024.0 * 1024.0 * 1024.0);
                        double free = d.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                        double used = Math.Max(0, total - free);
                        if (total <= 1) continue;

                        DriveUsageInfo info = new DriveUsageInfo();
                        info.Name = d.Name.TrimEnd('\\');
                        info.TotalGb = total;
                        info.UsedGb = used;
                        info.UsedPercent = (used / total) * 100.0;
                        snap.Drives.Add(info);
                    }
                    catch { }
                }

                CurrentStorage = snap;
                if (StorageUpdated != null) StorageUpdated(snap);
            }
            catch { }
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec < 1024) return string.Format("{0:0} B/s", bytesPerSec);
            double kb = bytesPerSec / 1024.0;
            if (kb < 1024) return string.Format("{0:0.0} KB/s", kb);
            double mb = kb / 1024.0;
            return string.Format("{0:0.00} MB/s", mb);
        }

        public void Dispose()
        {
            Configure(false, false);
        }
    }
}
