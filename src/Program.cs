using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace SnowblindMusic
{
    public class Program
    {
        private static Mutex _singleInstanceMutex;
        private static AppConfig _config;
        private static WebSocketBridge _bridge;
        private static WindowBlocker _blocker;
        private static MouseBarrier _barrier;
        private static HardwareMonitor _hwMonitor;
        private static SystemWidgetsMonitor _sysMonitor;
        private static WasapiSpectrumAnalyzer _spectrum;
        private static HomeAssistantClient _haClient;
        private static DisplayColorManager _colorManager;
        private static InvertingCursorManager _cursorManager;
        private static OverlayWindow _overlay;
        private static SettingsWindow _settingsWindow;
        private static FileSystemWatcher _cssWatcher;
        private static Timer _cssDebounceTimer;
        private static WinForms.NotifyIcon _trayIcon;
        private static WinForms.ToolStripMenuItem _miSettings;
        private static WinForms.ToolStripMenuItem _miToggleOverlay;
        private static WinForms.ToolStripMenuItem _miEditLayout;
        private static WinForms.ToolStripMenuItem _miTempUnlock;
        private static WinForms.ToolStripMenuItem _miRefresh;
        private static WinForms.ToolStripMenuItem _miThemes;
        private static WinForms.ToolStripMenuItem _miExt;
        private static WinForms.ToolStripMenuItem _miExit;
        private static int _activePort;
        private static string _exePath;
        private static string _baseDir;
        private static string _themesDir;
        private static string _extensionDir;

        [STAThread]
        public static void Main(string[] args)
        {
            _config = AppConfig.Load();
            Loc.Language = _config.Language;

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "panelTrigger_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show(Loc.T("app.already_running"), "panelTrigger",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (args != null && args.Length > 0 && args[0] == "--self-test")
            {
                RunSelfTest();
                return;
            }

            _exePath = Assembly.GetExecutingAssembly().Location;
            _baseDir = Path.GetDirectoryName(_exePath) ?? AppDomain.CurrentDomain.BaseDirectory;
            _extensionDir = Path.Combine(_baseDir, "chrome-extension");
            _themesDir = Path.Combine(_baseDir, "themes");
            PresetManager.CustomBaseDir = _baseDir;
            PresetManager.EnsureDirectory();
            try { if (!Directory.Exists(_themesDir)) Directory.CreateDirectory(_themesDir); } catch { }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _bridge = new WebSocketBridge();
            _blocker = new WindowBlocker();
            _barrier = new MouseBarrier();
            _hwMonitor = new HardwareMonitor();
            _sysMonitor = new SystemWidgetsMonitor();
            _spectrum = new WasapiSpectrumAnalyzer();
            _haClient = new HomeAssistantClient();
            _colorManager = new DisplayColorManager();
            _cursorManager = new InvertingCursorManager();
            _overlay = new OverlayWindow(_bridge, _barrier, _spectrum, _haClient, _cursorManager, _config, _themesDir);

            _overlay.SettingsRequested += OpenSettings;
            _overlay.EditModeChanged += delegate(bool active)
            {
                if (_miEditLayout != null) _miEditLayout.Checked = active;
            };

            _hwMonitor.Updated += delegate(HardwareSnapshot snap) { _overlay.UpdateHardware(snap); };
            _sysMonitor.NetworkUpdated += delegate(NetworkSnapshot snap) { _overlay.UpdateNetwork(snap); };
            _sysMonitor.StorageUpdated += delegate(StorageSnapshot snap) { _overlay.UpdateStorage(snap); };
            _haClient.Updated += delegate(HaSnapshot snap) { _overlay.UpdateHomeAssistant(snap); };

            _bridge.StateUpdated += delegate(TrackState st) { _overlay.UpdateTrackState(st); };
            _bridge.PlaylistsUpdated += delegate(System.Collections.Generic.List<PlaylistInfo> list) { _overlay.UpdatePlaylists(list); };
            _bridge.QueueUpdated += delegate(System.Collections.Generic.List<QueueItemInfo> list) { _overlay.UpdateQueue(list); };
            _bridge.PlaylistTracksUpdated += delegate(string plId, System.Collections.Generic.List<PlaylistTrackInfo> list)
            {
                _overlay.UpdatePlaylistTracks(plId, list);
            };
            _blocker.WindowBlocked += delegate(BlockedWindowEvent ev) { _overlay.ShowBlockedToast(ev); };

            SetupTrayIcon(app);
            SetupCssWatcher(app);
            ApplyAllSettings();

            SystemEvents.DisplaySettingsChanged += delegate
            {
                app.Dispatcher.BeginInvoke(new Action(ApplyAllSettings));
            };
            SystemEvents.SessionEnding += delegate { Cleanup(); };

            if (!File.Exists(AppConfig.ConfigPath))
            {
                _config.Save();
                OpenSettings();
            }

            // Optional background update check on startup
            if (_config.CheckUpdatesOnStartup)
            {
                System.Threading.Tasks.Task.Run(delegate
                {
                    Thread.Sleep(4000);
                    UpdateCheckResult res = UpdateManager.CheckForUpdatesSync();
                    if (res != null && res.Success && res.UpdateAvailable)
                    {
                        app.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            try
                            {
                                if (_trayIcon != null)
                                {
                                    _trayIcon.ShowBalloonTip(5000, Loc.T("app.update_balloon_title"),
                                        Loc.F("app.update_balloon_body", res.LatestVersion),
                                        WinForms.ToolTipIcon.Info);
                                }
                            }
                            catch { }
                        }));
                    }
                });
            }

            app.Exit += delegate { Cleanup(); };
            app.Run();
        }

        private static void SetupCssWatcher(Application app)
        {
            try
            {
                if (!Directory.Exists(_themesDir)) return;
                _cssWatcher = new FileSystemWatcher(_themesDir, "*.css");
                _cssWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                FileSystemEventHandler handler = delegate
                {
                    if (_config == null || !_config.EnableCustomCss) return;
                    if (_cssDebounceTimer == null)
                    {
                        _cssDebounceTimer = new Timer(delegate
                        {
                            app.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                ApplyAllSettings();
                                if (_settingsWindow != null && _settingsWindow.IsVisible)
                                    _settingsWindow.RefreshCssStatusFromOutside();
                            }));
                        }, null, 200, Timeout.Infinite);
                    }
                    else
                    {
                        _cssDebounceTimer.Change(200, Timeout.Infinite);
                    }
                };
                _cssWatcher.Changed += handler;
                _cssWatcher.Created += handler;
                _cssWatcher.Renamed += delegate(object s, RenamedEventArgs e) { handler(s, e); };
                _cssWatcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        private static void ApplyAllSettings()
        {
            Loc.Language = _config.Language;
            RefreshTrayLabels();

            MonitorEntry snow = MonitorHelper.ResolveSnowblindMonitor(_config);
            MonitorEntry fallback = MonitorHelper.ResolveFallbackMonitor(_config, snow);

            if (_activePort != _config.WebSocketPort)
            {
                _activePort = _config.WebSocketPort;
                _bridge.Start(_activePort);
            }

            _config.ApplyStartupRegistry(_exePath);
            _overlay.ApplyConfig(_config, snow);
            _blocker.Configure(_config, snow, fallback);
            _barrier.Configure(_config, snow, fallback);
            _colorManager.Configure(_config, snow);
            _hwMonitor.SetEnabled(_config.OverlayVisible && _config.IsWidgetEnabled("Hardware"));
            _spectrum.SetEnabled(_config.OverlayVisible && _config.IsWidgetEnabled("AudioViz"));
            _haClient.Configure(
                _config.OverlayVisible && _config.IsWidgetEnabled("HomeAssistant"),
                _config.HaUrl,
                _config.HaToken,
                _config.HaEntities);
            _sysMonitor.Configure(
                _config.OverlayVisible && _config.IsWidgetEnabled("Network"),
                _config.OverlayVisible && _config.IsWidgetEnabled("Storage"));

            if (_miToggleOverlay != null) _miToggleOverlay.Checked = _config.OverlayVisible;
        }

        private static void OpenSettings()
        {
            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_settingsWindow != null && _settingsWindow.IsVisible)
                {
                    _settingsWindow.Activate();
                    return;
                }
                _settingsWindow = new SettingsWindow(_config, _bridge, _blocker, _overlay, _baseDir, _themesDir, _extensionDir, ApplyAllSettings);
                _settingsWindow.Show();
                _settingsWindow.Activate();
            }));
        }

        private static void RefreshTrayLabels()
        {
            if (_miSettings != null) _miSettings.Text = Loc.T("tray.settings");
            if (_miEditLayout != null) _miEditLayout.Text = Loc.T("tray.edit_layout");
            if (_miToggleOverlay != null) _miToggleOverlay.Text = Loc.T("tray.show_overlay");
            if (_miTempUnlock != null) _miTempUnlock.Text = Loc.T("tray.temp_unlock");
            if (_miRefresh != null) _miRefresh.Text = Loc.T("tray.refresh_playlists");
            if (_miThemes != null) _miThemes.Text = Loc.T("tray.open_themes");
            if (_miExt != null) _miExt.Text = Loc.T("tray.open_ext");
            if (_miExit != null) _miExit.Text = Loc.T("tray.exit");
        }

        private static void SetupTrayIcon(Application app)
        {
            _trayIcon = new WinForms.NotifyIcon();
            _trayIcon.Icon = CreateTrayIcon();
            _trayIcon.Text = "panelTrigger — by bojler";
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate { OpenSettings(); };

            WinForms.ContextMenuStrip menu = new WinForms.ContextMenuStrip();

            _miSettings = new WinForms.ToolStripMenuItem(Loc.T("tray.settings"));
            _miSettings.Click += delegate { OpenSettings(); };
            menu.Items.Add(_miSettings);

            _miEditLayout = new WinForms.ToolStripMenuItem(Loc.T("tray.edit_layout"));
            _miEditLayout.CheckOnClick = true;
            _miEditLayout.Click += delegate
            {
                _overlay.SetEditMode(_miEditLayout.Checked);
            };
            menu.Items.Add(_miEditLayout);

            _miToggleOverlay = new WinForms.ToolStripMenuItem(Loc.T("tray.show_overlay"));
            _miToggleOverlay.CheckOnClick = true;
            _miToggleOverlay.Checked = _config.OverlayVisible;
            _miToggleOverlay.Click += delegate
            {
                _config.OverlayVisible = _miToggleOverlay.Checked;
                _config.Save();
                ApplyAllSettings();
            };
            menu.Items.Add(_miToggleOverlay);

            _miTempUnlock = new WinForms.ToolStripMenuItem(Loc.T("tray.temp_unlock"));
            _miTempUnlock.CheckOnClick = true;
            _miTempUnlock.Click += delegate { _barrier.TempUnlocked = _miTempUnlock.Checked; };
            menu.Items.Add(_miTempUnlock);

            _miRefresh = new WinForms.ToolStripMenuItem(Loc.T("tray.refresh_playlists"));
            _miRefresh.Click += delegate { _bridge.SendCommand("refreshPlaylists"); };
            menu.Items.Add(_miRefresh);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            _miThemes = new WinForms.ToolStripMenuItem(Loc.T("tray.open_themes"));
            _miThemes.Click += delegate
            {
                try
                {
                    if (!Directory.Exists(_themesDir)) Directory.CreateDirectory(_themesDir);
                    Process.Start("explorer.exe", "\"" + _themesDir + "\"");
                }
                catch { }
            };
            menu.Items.Add(_miThemes);

            _miExt = new WinForms.ToolStripMenuItem(Loc.T("tray.open_ext"));
            _miExt.Click += delegate
            {
                try { if (Directory.Exists(_extensionDir)) Process.Start("explorer.exe", "\"" + _extensionDir + "\""); } catch { }
            };
            menu.Items.Add(_miExt);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            _miExit = new WinForms.ToolStripMenuItem(Loc.T("tray.exit"));
            _miExit.Click += delegate
            {
                Cleanup();
                app.Shutdown();
            };
            menu.Items.Add(_miExit);

            _trayIcon.ContextMenuStrip = menu;
        }

        private static Icon CreateTrayIcon()
        {
            try
            {
                if (!string.IsNullOrEmpty(_exePath) && File.Exists(_exePath))
                {
                    Icon extracted = Icon.ExtractAssociatedIcon(_exePath);
                    if (extracted != null) return extracted;
                }
            }
            catch { }

            using (Bitmap bmp = new Bitmap(32, 32))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Brush bg = new SolidBrush(Color.FromArgb(255, 22, 24, 32)))
                using (Pen border = new Pen(Color.FromArgb(255, 0, 229, 255), 2f))
                {
                    g.FillRectangle(bg, 3, 3, 26, 26);
                    g.DrawRectangle(border, 3, 3, 26, 26);
                }
                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        public static System.Windows.Media.ImageSource LoadAppWindowIcon()
        {
            try
            {
                string path = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(path))
                    {
                        if (ico != null)
                        {
                            return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle,
                                Int32Rect.Empty,
                                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static void Cleanup()
        {
            try { if (_cssWatcher != null) _cssWatcher.Dispose(); } catch { }
            try { if (_cssDebounceTimer != null) _cssDebounceTimer.Dispose(); } catch { }
            try { if (_barrier != null) _barrier.Dispose(); } catch { }
            try { if (_blocker != null) _blocker.Dispose(); } catch { }
            try { if (_cursorManager != null) _cursorManager.Dispose(); } catch { }
            try { if (_colorManager != null) _colorManager.Dispose(); } catch { }
            try { if (_hwMonitor != null) _hwMonitor.Dispose(); } catch { }
            try { if (_sysMonitor != null) _sysMonitor.Dispose(); } catch { }
            try { if (_spectrum != null) _spectrum.Dispose(); } catch { }
            try { if (_haClient != null) _haClient.Dispose(); } catch { }
            try { if (_bridge != null) _bridge.Dispose(); } catch { }
            try
            {
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
            }
            catch { }
            try { if (_singleInstanceMutex != null) _singleInstanceMutex.ReleaseMutex(); } catch { }
        }

        private static void RunSelfTest()
        {
            var monitors = MonitorHelper.GetMonitors();
            using (HardwareMonitor hw = new HardwareMonitor())
            {
                hw.ReadSnapshot();
                Thread.Sleep(100);
                hw.ReadSnapshot();
            }
            using (WebSocketBridge ws = new WebSocketBridge())
            {
                ws.Start(28919);
                Thread.Sleep(150);
                using (System.Net.WebClient wc = new System.Net.WebClient())
                {
                    string res = wc.DownloadString("http://127.0.0.1:28919/health");
                    if (!res.Contains("SnowblindMusic")) Environment.Exit(2);
                }
            }
            // Quick CSS parser & localization self-check
            CustomCssSheet sheet = CustomCssSheet.Parse(":root { --accent: #00E5FF; } .panel-card { border: 2px solid var(--accent); border-radius: 16px; }");
            if (sheet.Variables.Count != 1 || sheet.Rules.Count != 1) Environment.Exit(3);
            Loc.Language = "en";
            if (Loc.T("nav.appearance") != "Theme & Borders") Environment.Exit(4);
            Loc.Language = "cs";
            if (Loc.T("nav.appearance") != "Motiv a okraje") Environment.Exit(5);
            if (LoadAppWindowIcon() == null) Environment.Exit(6);

            Environment.Exit(monitors.Count >= 0 ? 0 : 1);
        }
    }
}
