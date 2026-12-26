using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SnowblindMusic
{
    public class OverlayWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int VK_LBUTTON = 0x01;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private readonly WebSocketBridge _bridge;
        private readonly MouseBarrier _barrier;
        private readonly WasapiSpectrumAnalyzer _spectrum;
        private readonly HomeAssistantClient _haClient;
        private readonly InvertingCursorManager _cursorManager;
        private readonly string _themesDir;
        private AppConfig _config;
        private MonitorEntry _monitor;
        private ThemeDefinition _theme;
        private CustomCssSheet _cssSheet = new CustomCssSheet();

        public CustomCssSheet ActiveCssSheet { get { return _cssSheet; } }

        private Grid _outerGrid;
        private Grid _scaledLayer;
        private ScaleTransform _scaleTransform;

        // Free-Drag Canvas with OBS/Figma-style Magnetic Edge & Widget Snapping!
        private Canvas _widgetCanvas;
        private Canvas _guideCanvas;
        private Line _snapLineV;
        private Line _snapLineH;

        // Floating Flyout Layer (Playlists/Queue opens to the side, Background=null!)
        private Canvas _flyoutCanvas;
        private Border _drawerFlyout;
        private TextBlock _flyoutTitleText;
        private Button _btnCloseDrawer;
        private Path _icoCloseDrawer;

        // Edit Mode Banner (auto-dodges dragged widgets + 1-click Top/Bottom flip!)
        private Border _editBanner;
        private TextBlock _editBannerText;
        private Button _editFlipBtn;
        private Button _editDoneBtn;
        private bool _editBannerAtTop = false;
        private bool _editMode = false;

        // Magnetic Drag & Resize State
        private string _draggingWidgetId = null;
        private Border _draggingCard = null;
        private bool _isResizing = false;
        private Point _dragStartMouse;
        private double _dragStartX;
        private double _dragStartY;
        private double _dragStartW;
        private double _dragStartH;

        // Fast presence check timer for hardware inverting cursor swap (0% CPU, 0ms cursor lag)
        private DispatcherTimer _cursorPresenceTimer;

        // Floating subtle status pills (Unlock / Blocked Toast)
        private StackPanel _statusPills;
        private Border _unlockPill;
        private TextBlock _unlockText;
        private Border _toastPill;
        private TextBlock _toastText;

        // All 8 Widget Wrappers (Id -> Border, GlowBorder, EditOverlay Grid, SizeLabel)
        private readonly Dictionary<string, Border> _widgetCards = new Dictionary<string, Border>();
        private readonly Dictionary<string, Border> _widgetGlows = new Dictionary<string, Border>();
        private readonly Dictionary<string, Grid> _widgetEditOverlays = new Dictionary<string, Grid>();
        private readonly Dictionary<string, TextBlock> _widgetSizeLabels = new Dictionary<string, TextBlock>();

        // --- Widget 1: Music Player ---
        private Grid _musicContent;
        private Grid _playerContainer;
        private Border _artFrame;
        private Image _artImage;
        private Path _artPlaceholder;
        private Canvas _titleClipHost;
        private TextBlock _titleText;
        private DispatcherTimer _marqueeTimer;
        private string _lastMarqueeTitle = "";
        private double _marqueeOffset = 0;
        private double _marqueeMaxScroll = 0;
        private int _marqueeDir = -1; // -1 = scrolling left, +1 = returning right
        private DateTime _marqueePauseUntil = DateTime.MinValue;
        private TextBlock _artistText;
        private Slider _progressSlider;
        private TextBlock _timeCurText;
        private TextBlock _timeTotText;
        private Button _btnLike;
        private Path _icoLike;
        private Button _btnPrev;
        private Path _icoPrev;
        private Button _btnPlayPause;
        private Path _icoPlayPause;
        private Button _btnNext;
        private Path _icoNext;
        private Button _btnMute;
        private Path _icoMute;
        private Slider _volumeSlider;
        private Button _btnSettings;
        private Path _icoSettings;
        private Button _tabPlaylists;
        private Path _icoPlaylists;
        private TextBlock _lblPlaylists;
        private Button _tabQueue;
        private Path _icoQueue;
        private TextBlock _lblQueue;
        private Button _btnRefresh;
        private Path _icoRefresh;

        private Grid _drawerArea;
        private StackPanel _tracksHeaderBar;
        private Button _btnBackPlaylists;
        private TextBlock _tracksTitleText;
        private Button _btnPlayCurrentPl;
        private Button _btnShuffleCurrentPl;
        private ScrollViewer _listScroll;
        private StackPanel _listPanel;
        private TextBlock _emptyHint;

        // --- Widget 2: Clock ---
        private TextBlock _clockTimeText;
        private TextBlock _clockDateText;

        // --- Widget 3: Hardware ---
        private StackPanel _hwPanel;

        // --- Widget 4: Network ---
        private TextBlock _netHeaderLabel;
        private TextBlock _netDlText;
        private TextBlock _netUlText;
        private Grid _netSparkGrid;

        // --- Widget 5: Audio Visualizer ---
        private Grid _vizBarsGrid;
        private readonly List<Rectangle> _vizBars = new List<Rectangle>();
        private readonly List<LinearGradientBrush> _vizBarBrushes = new List<LinearGradientBrush>();
        private double[] _vizLevels = new double[22];
        private bool _vizPeakAccentEnabled = false;
        private bool _vizCssBarOverride = false;
        private bool _vizCenterWave = false;
        private Color _vizBaseBarColor = Colors.White;
        private Color _vizPeakColor = Color.FromRgb(255, 48, 86);
        private DispatcherTimer _vizTimer;

        // --- Widget 6: Storage & Uptime ---
        private TextBlock _storageHeaderLabel;
        private TextBlock _uptimeText;
        private StackPanel _drivesPanel;

        // --- Widget 7: Custom Note ---
        private TextBlock _noteTitleText;
        private TextBlock _noteBodyText;

        // --- Widget 8: Home Assistant Dashboard ---
        private Ellipse _haStatusDot;
        private ScrollViewer _haScroll;
        private UniformGrid _haTileGrid;
        private TextBlock _haEmptyText;
        private HaSnapshot _lastHa = new HaSnapshot();

        // Runtime State
        private bool _drawerOpen = false;
        private string _activeTab = "playlists";
        private PlaylistInfo _selectedPlaylist;
        private bool _isDraggingSeek = false;
        private bool _suppressVolumeEvent = false;
        private string _lastArtworkUrl = "";
        private TrackState _lastState = new TrackState();
        private HardwareSnapshot _lastHw = new HardwareSnapshot();
        private NetworkSnapshot _lastNet = new NetworkSnapshot();
        private StorageSnapshot _lastStorage = new StorageSnapshot();
        private DateTime _lastStateReceivedUtc = DateTime.UtcNow;
        private DateTime _toastHideTime = DateTime.MinValue;

        private DispatcherTimer _uiTimer;

        // Cached Theme Brushes
        private Brush _fgPrimary;
        private Brush _fgSecondary;
        private Brush _panelBg;
        private Brush _hairlineBrush;
        private Brush _hoverBg;
        private Brush _activeRowBg;
        private Brush _pillBg;
        private Brush _accentBg;
        private Brush _accentFg;
        private Brush _trackBg;
        private Brush _scrollThumbBg;
        private FontWeight? _overrideFontWeight;

        public bool EditMode { get { return _editMode; } }
        public double CanvasWidth { get { return _scaledLayer != null && _scaledLayer.ActualWidth > 100 ? _scaledLayer.ActualWidth : 1200; } }
        public double CanvasHeight { get { return _scaledLayer != null && _scaledLayer.ActualHeight > 100 ? _scaledLayer.ActualHeight : 900; } }
        public event Action SettingsRequested;
        public event Action<bool> EditModeChanged;
        public event Action LayoutPositionsSaved;

        public OverlayWindow(WebSocketBridge bridge, MouseBarrier barrier, WasapiSpectrumAnalyzer spectrum, HomeAssistantClient haClient, InvertingCursorManager cursorManager, AppConfig config, string themesDir)
        {
            _bridge = bridge;
            _barrier = barrier;
            _spectrum = spectrum;
            _haClient = haClient;
            _cursorManager = cursorManager;
            _config = config;
            _themesDir = themesDir ?? "";
            _theme = ThemeCatalog.Get(config.Theme);
            _drawerOpen = config.SidebarAlwaysShowPlaylists;

            Title = "panelTrigger Overlay";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = config.AlwaysOnTop;
            FontFamily = new FontFamily("Segoe UI");

            BuildUi();

            SourceInitialized += OnSourceInitialized;

            _uiTimer = new DispatcherTimer();
            _uiTimer.Interval = TimeSpan.FromMilliseconds(150);
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            _cursorPresenceTimer = new DispatcherTimer();
            _cursorPresenceTimer.Interval = TimeSpan.FromMilliseconds(35);
            _cursorPresenceTimer.Tick += OnCursorPresenceTick;
            _cursorPresenceTimer.Start();

            _vizTimer = new DispatcherTimer(DispatcherPriority.Render);
            _vizTimer.Interval = TimeSpan.FromMilliseconds(22);
            _vizTimer.Tick += OnVizTick;

            _marqueeTimer = new DispatcherTimer(DispatcherPriority.Render);
            _marqueeTimer.Interval = TimeSpan.FromMilliseconds(30);
            _marqueeTimer.Tick += OnMarqueeTick;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            ApplyWindowStyles();
            PositionOnMonitor();
        }

        private void ApplyWindowStyles()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex |= WS_EX_TOOLWINDOW;
            if (_config != null && _config.NoActivateOverlay && !_editMode)
            {
                ex |= WS_EX_NOACTIVATE;
            }
            else
            {
                ex &= ~WS_EX_NOACTIVATE;
            }
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
        }

        public void SetEditMode(bool enabled)
        {
            if (_editMode == enabled) return;
            _editMode = enabled;
            if (_editMode)
            {
                // Auto-close playlists/queue flyout so it never gets in the way while arranging widgets
                _drawerOpen = false;
                ApplyDrawerVisibility();
            }
            else
            {
                _draggingWidgetId = null;
                _draggingCard = null;
                _isResizing = false;
                HideSnapGuides();
            }
            ApplyWindowStyles();
            ApplyThemeAndLayout();
            if (EditModeChanged != null) EditModeChanged(_editMode);
        }

        public void ApplyConfig(AppConfig config, MonitorEntry monitor)
        {
            _config = config;
            _monitor = monitor;
            _theme = ThemeCatalog.Get(config.Theme);

            Opacity = config.OverlayOpacity;
            Topmost = config.AlwaysOnTop;
            ApplyWindowStyles();
            PositionOnMonitor();
            ApplyThemeAndLayout();
            RenderHardwareMetrics();
            RenderNetworkMetrics();
            RenderStorageMetrics();
            RenderCustomNote();
            RenderHomeAssistant();
            RebuildActiveList();

            if (_cursorManager != null)
            {
                _cursorManager.Configure(config.OverlayVisible && config.EnableCursorHighlight, config.CursorHighlightStyle, config.CursorHighlightSize);
            }

            bool runViz = config.OverlayVisible && config.IsWidgetEnabled("AudioViz");
            if (runViz && !_vizTimer.IsEnabled) _vizTimer.Start();
            else if (!runViz && _vizTimer.IsEnabled) _vizTimer.Stop();

            if (config.OverlayVisible)
            {
                if (!IsVisible) Show();
                PositionOnMonitor();
            }
            else
            {
                if (IsVisible) Hide();
                if (_cursorManager != null) _cursorManager.RestoreSystemCursors();
            }
        }

        public void PositionOnMonitor()
        {
            if (_monitor == null) return;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            RECT r = (_config != null && _config.CoverTaskbar) ? _monitor.Bounds : _monitor.WorkArea;
            if (hwnd != IntPtr.Zero)
            {
                IntPtr insertAfter = (_config != null && _config.AlwaysOnTop) ? HWND_TOPMOST : HWND_NOTOPMOST;
                SetWindowPos(hwnd, insertAfter, r.Left, r.Top, r.Width, r.Height, SWP_NOACTIVATE);
            }
            else
            {
                double scale = _monitor.DpiScale > 0 ? _monitor.DpiScale : 1.0;
                Left = r.Left / scale;
                Top = r.Top / scale;
                Width = r.Width / scale;
                Height = r.Height / scale;
            }
        }

        public void ShowBlockedToast(BlockedWindowEvent ev)
        {
            if (ev == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _toastText.Text = Loc.F("ov.moved_toast", ev.ProcessName);
                _toastPill.Visibility = Visibility.Visible;
                _toastHideTime = DateTime.UtcNow.AddSeconds(2.5);
            }));
        }

        public void UpdateHardware(HardwareSnapshot snap)
        {
            if (snap == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _lastHw = snap;
                RenderHardwareMetrics();
            }));
        }

        public void UpdateNetwork(NetworkSnapshot snap)
        {
            if (snap == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _lastNet = snap;
                RenderNetworkMetrics();
            }));
        }

        public void UpdateStorage(StorageSnapshot snap)
        {
            if (snap == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _lastStorage = snap;
                RenderStorageMetrics();
            }));
        }

        public void UpdateHomeAssistant(HaSnapshot snap)
        {
            if (snap == null) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _lastHa = snap;
                RenderHomeAssistant();
            }));
        }

        public void UpdateTrackState(TrackState st)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                _lastState = st ?? new TrackState();
                _lastStateReceivedUtc = DateTime.UtcNow;

                string newTitle;
                if (!_lastState.Connected)
                {
                    newTitle = Loc.T("ov.wait_chrome");
                    _artistText.Text = Loc.T("ov.open_ytm");
                }
                else if (!_lastState.HasTab)
                {
                    newTitle = "YouTube Music";
                    _artistText.Text = Loc.T("ov.select_pl");
                }
                else
                {
                    newTitle = string.IsNullOrEmpty(_lastState.Title) ? Loc.T("ov.nothing_playing") : _lastState.Title;
                    _artistText.Text = _lastState.Artist;
                }

                if (_titleText.Text != newTitle)
                {
                    _titleText.Text = newTitle;
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { ResetTitleMarquee(true); }));
                }
                else if (newTitle != _lastMarqueeTitle)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { ResetTitleMarquee(true); }));
                }

                // Crisp Vector Path icon updates (100% consistent in dark & light themes!)
                _icoPlayPause.Data = Geometry.Parse(_lastState.IsPlaying ? VectorIcons.Pause : VectorIcons.Play);
                _icoLike.Data = Geometry.Parse(_lastState.IsLiked ? VectorIcons.HeartFilled : VectorIcons.HeartOutline);
                _icoLike.Fill = _lastState.IsLiked ? _accentBg : _fgPrimary;

                if (_lastState.IsMuted || _lastState.Volume <= 0)
                    _icoMute.Data = Geometry.Parse(VectorIcons.VolumeMute);
                else if (_lastState.Volume < 50)
                    _icoMute.Data = Geometry.Parse(VectorIcons.VolumeLow);
                else
                    _icoMute.Data = Geometry.Parse(VectorIcons.VolumeHigh);

                if (!_isDraggingSeek)
                {
                    double dur = _lastState.Duration > 0 ? _lastState.Duration : 1;
                    _progressSlider.Maximum = dur;
                    _progressSlider.Value = Math.Min(_lastState.CurrentTime, dur);
                    _timeCurText.Text = FormatTime(_lastState.CurrentTime);
                    _timeTotText.Text = FormatTime(_lastState.Duration);
                }

                _suppressVolumeEvent = true;
                _volumeSlider.Value = _lastState.IsMuted ? 0 : Math.Max(0, Math.Min(100, _lastState.Volume));
                _suppressVolumeEvent = false;

                UpdateArtwork(_lastState.ArtworkUrl);
            }));
        }

        public void UpdatePlaylists(List<PlaylistInfo> playlists)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_activeTab == "playlists") RebuildActiveList();
            }));
        }

        public void UpdateQueue(List<QueueItemInfo> queue)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_activeTab == "queue") RebuildActiveList();
            }));
        }

        public void UpdatePlaylistTracks(string playlistId, List<PlaylistTrackInfo> tracks)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_activeTab == "tracks" && _selectedPlaylist != null && _selectedPlaylist.Id == playlistId)
                {
                    RebuildActiveList();
                }
            }));
        }

        private void UpdateArtwork(string url)
        {
            if (url == _lastArtworkUrl) return;
            _lastArtworkUrl = url ?? "";

            if (string.IsNullOrEmpty(_lastArtworkUrl))
            {
                _artImage.Source = null;
                _artPlaceholder.Visibility = Visibility.Visible;
                return;
            }

            try
            {
                BitmapImage bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(_lastArtworkUrl, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 160;
                bmp.EndInit();
                _artImage.Source = bmp;
                _artPlaceholder.Visibility = Visibility.Collapsed;
            }
            catch
            {
                _artImage.Source = null;
                _artPlaceholder.Visibility = Visibility.Visible;
            }
        }

        private bool IsCursorOnTargetMonitor(out POINT cur)
        {
            cur = new POINT();
            if (_monitor == null) return false;
            if (!GetCursorPos(out cur)) return false;
            return _monitor.Bounds.Contains(cur.X, cur.Y);
        }

        private void OnCursorPresenceTick(object sender, EventArgs e)
        {
            if (_cursorManager == null || _config == null || !_config.EnableCursorHighlight || !IsVisible)
            {
                if (_cursorManager != null) _cursorManager.UpdatePresence(false);
                return;
            }
            POINT cur;
            bool onSnow = IsCursorOnTargetMonitor(out cur);
            _cursorManager.UpdatePresence(onSnow);
        }

        private void OnMarqueeTick(object sender, EventArgs e)
        {
            if (_titleClipHost == null || _titleText == null || !IsVisible)
            {
                if (_marqueeTimer != null) _marqueeTimer.Stop();
                return;
            }
            if (_marqueeMaxScroll <= 2.0)
            {
                Canvas.SetLeft(_titleText, 0);
                _marqueeTimer.Stop();
                return;
            }
            if (DateTime.UtcNow < _marqueePauseUntil) return;

            double step = (_marqueeDir < 0) ? 1.15 : 1.55; // ~38 px/s forward, ~52 px/s return
            _marqueeOffset += _marqueeDir * step;

            if (_marqueeDir < 0 && _marqueeOffset <= -_marqueeMaxScroll)
            {
                _marqueeOffset = -_marqueeMaxScroll;
                _marqueeDir = 1;
                _marqueePauseUntil = DateTime.UtcNow.AddMilliseconds(1500);
            }
            else if (_marqueeDir > 0 && _marqueeOffset >= 0)
            {
                _marqueeOffset = 0;
                _marqueeDir = -1;
                _marqueePauseUntil = DateTime.UtcNow.AddMilliseconds(1600);
            }

            Canvas.SetLeft(_titleText, _marqueeOffset);
        }

        private void ResetTitleMarquee(bool forceResetPosition)
        {
            if (_titleClipHost == null || _titleText == null) return;

            double hostW = _titleClipHost.ActualWidth;
            if (hostW < 20)
            {
                _marqueeMaxScroll = 0;
                Canvas.SetLeft(_titleText, 0);
                if (_marqueeTimer != null) _marqueeTimer.Stop();
                return;
            }

            _titleText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double textW = _titleText.DesiredSize.Width;
            double textH = Math.Max(18.0, _titleText.DesiredSize.Height);
            _titleClipHost.Height = textH;

            double overflow = textW - hostW;
            bool titleChanged = (_lastMarqueeTitle != (_titleText.Text ?? ""));
            _lastMarqueeTitle = _titleText.Text ?? "";

            if (overflow > 3.0)
            {
                _marqueeMaxScroll = overflow + 10.0;
                if (forceResetPosition || titleChanged || _marqueeOffset < -_marqueeMaxScroll)
                {
                    _marqueeOffset = 0;
                    _marqueeDir = -1;
                    Canvas.SetLeft(_titleText, 0);
                    _marqueePauseUntil = DateTime.UtcNow.AddMilliseconds(1400);
                }
                if (_marqueeTimer != null && !_marqueeTimer.IsEnabled) _marqueeTimer.Start();
            }
            else
            {
                _marqueeMaxScroll = 0;
                _marqueeOffset = 0;
                Canvas.SetLeft(_titleText, 0);
                if (_marqueeTimer != null && _marqueeTimer.IsEnabled) _marqueeTimer.Stop();
            }
        }

        private void ApplyEditBannerPosition()
        {
            if (_editBanner == null) return;
            _editBanner.VerticalAlignment = _editBannerAtTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            _editBanner.Margin = _editBannerAtTop ? new Thickness(0, 6, 0, 0) : new Thickness(0, 0, 0, 6);
            if (_editFlipBtn != null) _editFlipBtn.Content = _editBannerAtTop ? "↓" : "↑";
        }

        private void AutoDodgeEditBanner(double widgetY, double widgetH, double canvasH)
        {
            if (!_editMode || _editBanner == null || canvasH < 200) return;
            if (!_editBannerAtTop && (widgetY + widgetH) > (canvasH - 56))
            {
                _editBannerAtTop = true;
                ApplyEditBannerPosition();
            }
            else if (_editBannerAtTop && widgetY < 56)
            {
                _editBannerAtTop = false;
                ApplyEditBannerPosition();
            }
        }

        private void OnVizTick(object sender, EventArgs e)
        {
            if (_vizBars.Count == 0 || !IsVisible || _spectrum == null) return;

            int count = _vizBars.Count;
            if (_vizLevels.Length != count) _vizLevels = new double[count];

            double[] bands = _spectrum.GetSpectrumBands(count);
            double maxH = _vizBarsGrid.ActualHeight > 12 ? _vizBarsGrid.ActualHeight : 54.0;
            double minH = 5.0;

            for (int i = 0; i < count; i++)
            {
                double target = (bands != null && i < bands.Length) ? bands[i] : 0.0;

                // Subtle neighbor smoothing for organic liquid-like spectrum look without losing sharp beats
                if (bands != null && i > 0 && i < count - 1)
                {
                    target = target * 0.76 + (bands[i - 1] + bands[i + 1]) * 0.12;
                }

                // Snappy attack (responds instantly to kick/snare), silky release
                if (target > _vizLevels[i])
                    _vizLevels[i] = _vizLevels[i] * 0.25 + target * 0.75;
                else
                    _vizLevels[i] = _vizLevels[i] * 0.74 + target * 0.26;

                double h = minH + (_vizLevels[i] * (maxH - minH));
                if (h > maxH) h = maxH;
                _vizBars[i].Height = h;

                if (_vizPeakAccentEnabled && !_vizCssBarOverride && i < _vizBarBrushes.Count)
                {
                    double heat = Math.Max(0.0, Math.Min(1.0, (_vizLevels[i] - 0.22) / 0.72));
                    Color tip = LerpColor(_vizBaseBarColor, _vizPeakColor, heat);
                    Color mid = LerpColor(_vizBaseBarColor, _vizPeakColor, heat * 0.42);
                    LinearGradientBrush lgb = _vizBarBrushes[i];
                    if (_vizCenterWave)
                    {
                        lgb.GradientStops[0].Color = tip;
                        lgb.GradientStops[1].Color = _vizBaseBarColor;
                        lgb.GradientStops[2].Color = tip;
                    }
                    else
                    {
                        lgb.GradientStops[0].Color = tip;
                        lgb.GradientStops[1].Color = mid;
                        lgb.GradientStops[2].Color = _vizBaseBarColor;
                    }
                }
            }
        }

        private static Color LerpColor(Color a, Color b, double t)
        {
            if (t <= 0.0) return a;
            if (t >= 1.0) return b;
            return Color.FromArgb(
                (byte)Math.Round(a.A + (b.A - a.A) * t),
                (byte)Math.Round(a.R + (b.R - a.R) * t),
                (byte)Math.Round(a.G + (b.G - a.G) * t),
                (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            // Clock update
            if (_config != null && _config.IsWidgetEnabled("Clock"))
            {
                DateTime now = DateTime.Now;
                _clockTimeText.Text = _config.ClockShowSeconds ? now.ToString("HH:mm:ss") : now.ToString("HH:mm");
                if (_config.ClockShowDate)
                {
                    CultureInfo ci = Loc.DateCulture;
                    string fmt = Loc.IsEnglish ? "dddd, MMMM d" : "dddd d. MMMM";
                    string d = now.ToString(fmt, ci);
                    if (d.Length > 1) d = char.ToUpper(d[0], ci) + d.Substring(1);
                    _clockDateText.Text = d;
                    _clockDateText.Visibility = Visibility.Visible;
                }
                else
                {
                    _clockDateText.Visibility = Visibility.Collapsed;
                }
            }

            // Smooth local progress interpolation
            if (_lastState != null && _lastState.IsPlaying && _lastState.Duration > 0 && !_isDraggingSeek)
            {
                double elapsed = (DateTime.UtcNow - _lastStateReceivedUtc).TotalSeconds;
                double est = Math.Min(_lastState.Duration, _lastState.CurrentTime + elapsed);
                _progressSlider.Value = est;
                _timeCurText.Text = FormatTime(est);
            }

            POINT cur;
            bool onSnow = IsCursorOnTargetMonitor(out cur);

            // Subtle unlock pill
            if (_config != null && _config.EnableMouseBarrier && _config.ShowUnlockIndicator && _barrier != null)
            {
                bool keyHeld = _barrier.IsUnlockKeyHeld();
                if (onSnow || keyHeld)
                {
                    _unlockText.Text = onSnow ? Loc.T("ov.cursor_on_snow") : Loc.F("ov.key_unlocked", _config.MouseUnlockKey);
                    _unlockPill.Visibility = Visibility.Visible;
                }
                else
                {
                    _unlockPill.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                _unlockPill.Visibility = Visibility.Collapsed;
            }

            if (_toastPill.Visibility == Visibility.Visible && DateTime.UtcNow > _toastHideTime)
            {
                _toastPill.Visibility = Visibility.Collapsed;
            }
        }

        private void BuildUi()
        {
            _outerGrid = new Grid();

            _scaleTransform = new ScaleTransform(1.0, 1.0);
            _scaledLayer = new Grid
            {
                Margin = new Thickness(0),
                LayoutTransform = _scaleTransform
            };

            // 1) Free-Drag Widget Canvas + OBS/Figma Magnetic Alignment Guide Canvas
            _widgetCanvas = new Canvas { Background = null };
            Panel.SetZIndex(_widgetCanvas, 10);

            _guideCanvas = new Canvas { Background = null, IsHitTestVisible = false };
            Panel.SetZIndex(_guideCanvas, 180);

            _snapLineV = new Line { StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 4, 3 }, Visibility = Visibility.Collapsed };
            _snapLineH = new Line { StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 4, 3 }, Visibility = Visibility.Collapsed };
            _guideCanvas.Children.Add(_snapLineV);
            _guideCanvas.Children.Add(_snapLineH);

            // 2) Flyout Layer (Background=null so clicks pass through empty canvas!)
            _flyoutCanvas = new Canvas { Background = null };
            Panel.SetZIndex(_flyoutCanvas, 200);

            // 3) Subtle floating status pills (Top-Center, always above flyout!)
            _statusPills = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 0, 0),
                IsHitTestVisible = false
            };
            Panel.SetZIndex(_statusPills, 450);
            _unlockPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 0),
                Visibility = Visibility.Collapsed
            };
            _unlockText = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold };
            _unlockPill.Child = _unlockText;

            _toastPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4, 10, 4),
                Visibility = Visibility.Collapsed
            };
            _toastText = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold };
            _toastPill.Child = _toastText;

            _statusPills.Children.Add(_unlockPill);
            _statusPills.Children.Add(_toastPill);

            // 4) Compact Edit Mode Floating Pill (auto-dodges dragged widgets + 1-click Top/Bottom flip!)
            _editBanner = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(12, 4, 6, 4),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_editBanner, 500);
            StackPanel ebStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _editBannerText = new TextBlock
            {
                Text = Loc.T("ov.edit_banner"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            _editFlipBtn = CreatePillButton("↑", 11);
            _editFlipBtn.Padding = new Thickness(7, 3, 7, 3);
            _editFlipBtn.Margin = new Thickness(0, 0, 5, 0);
            _editFlipBtn.ToolTip = Loc.T("ov.edit_flip_tip");
            _editFlipBtn.Click += delegate
            {
                _editBannerAtTop = !_editBannerAtTop;
                ApplyEditBannerPosition();
            };
            _editDoneBtn = CreatePillButton(Loc.T("app.done"), 11);
            _editDoneBtn.Padding = new Thickness(10, 3, 10, 3);
            _editDoneBtn.Click += delegate { SetEditMode(false); };
            ebStack.Children.Add(_editBannerText);
            ebStack.Children.Add(_editFlipBtn);
            ebStack.Children.Add(_editDoneBtn);
            _editBanner.Child = ebStack;

            // Build all 8 Widget Cards
            BuildMusicWidget();
            BuildClockWidget();
            BuildHardwareWidget();
            BuildNetworkWidget();
            BuildAudioVizWidget();
            BuildStorageWidget();
            BuildHomeAssistantWidget();
            BuildCustomNoteWidget();

            _scaledLayer.Children.Add(_widgetCanvas);
            _scaledLayer.Children.Add(_guideCanvas);
            _scaledLayer.Children.Add(_flyoutCanvas);
            _scaledLayer.Children.Add(_statusPills);
            _scaledLayer.Children.Add(_editBanner);

            _outerGrid.Children.Add(_scaledLayer);
            Content = _outerGrid;

            ApplyThemeAndLayout();
        }

        private Border WrapWidgetCard(string widgetId, string dragLabel, UIElement body)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10)
            };

            Grid wrapper = new Grid();

            // Perimeter-only glow/shadow layer (never blurs child text or fogs semi-transparent card fill!)
            Border glowBorder = new Border
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(glowBorder, -1);
            wrapper.Children.Add(glowBorder);

            wrapper.Children.Add(body);

            // Zero-shift Edit Overlay: drag anywhere to move with OBS/Figma magnetic guides, drag corner grip to resize!
            Grid editOverlay = new Grid
            {
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Cursor = Cursors.SizeAll,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(editOverlay, 50);

            Border sizeTag = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -3, -3, 0),
                Background = new SolidColorBrush(Color.FromArgb(220, 22, 22, 26)),
                IsHitTestVisible = false
            };
            TextBlock sizeLbl = new TextBlock { Text = dragLabel, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
            sizeTag.Child = sizeLbl;
            editOverlay.Children.Add(sizeTag);

            Border resizeHandle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -4, -4),
                Background = new SolidColorBrush(Color.FromArgb(225, 22, 22, 26)),
                Cursor = Cursors.SizeNWSE,
                ToolTip = "Táhni pro změnu velikosti"
            };
            resizeHandle.Child = VectorIcons.Create(VectorIcons.ResizeGrip, 12, Brushes.White);
            editOverlay.Children.Add(resizeHandle);

            AttachMagneticHandlers(editOverlay, resizeHandle, card, widgetId);

            wrapper.Children.Add(editOverlay);
            card.Child = wrapper;

            _widgetCards[widgetId] = card;
            _widgetGlows[widgetId] = glowBorder;
            _widgetEditOverlays[widgetId] = editOverlay;
            _widgetSizeLabels[widgetId] = sizeLbl;
            return card;
        }

        private void HideSnapGuides()
        {
            if (_snapLineV != null) _snapLineV.Visibility = Visibility.Collapsed;
            if (_snapLineH != null) _snapLineH.Visibility = Visibility.Collapsed;
        }

        private void AttachMagneticHandlers(UIElement moveHandle, UIElement resizeHandle, Border card, string widgetId)
        {
            moveHandle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_editMode) return;
                if (e.OriginalSource == resizeHandle) return;
                _draggingWidgetId = widgetId;
                _draggingCard = card;
                _isResizing = false;
                _dragStartMouse = e.GetPosition(_widgetCanvas);
                _dragStartX = Canvas.GetLeft(card);
                if (double.IsNaN(_dragStartX)) _dragStartX = 0;
                _dragStartY = Canvas.GetTop(card);
                if (double.IsNaN(_dragStartY)) _dragStartY = 0;
                _dragStartW = card.ActualWidth > 10 ? card.ActualWidth : card.Width;
                _dragStartH = card.ActualHeight > 10 ? card.ActualHeight : card.Height;
                Panel.SetZIndex(card, 120);
                if (_editBanner != null) { _editBanner.Opacity = 0.25; _editBanner.IsHitTestVisible = false; }
                moveHandle.CaptureMouse();
                e.Handled = true;
            };

            moveHandle.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_draggingCard != card || _isResizing || !moveHandle.IsMouseCaptured) return;
                Point cur = e.GetPosition(_widgetCanvas);
                double nx = _dragStartX + (cur.X - _dragStartMouse.X);
                double ny = _dragStartY + (cur.Y - _dragStartMouse.Y);
                double w = _dragStartW;
                double h = _dragStartH;
                double cw = CanvasWidth;
                double ch = CanvasHeight;

                bool bypassSnap = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                HideSnapGuides();

                if (!bypassSnap)
                {
                    double guideX, guideY;
                    ApplyMagneticMoveSnap(widgetId, ref nx, ref ny, w, h, cw, ch, out guideX, out guideY);
                    if (guideX >= 0)
                    {
                        _snapLineV.X1 = guideX; _snapLineV.X2 = guideX;
                        _snapLineV.Y1 = 0; _snapLineV.Y2 = ch;
                        _snapLineV.Visibility = Visibility.Visible;
                    }
                    if (guideY >= 0)
                    {
                        _snapLineH.X1 = 0; _snapLineH.X2 = cw;
                        _snapLineH.Y1 = guideY; _snapLineH.Y2 = guideY;
                        _snapLineH.Visibility = Visibility.Visible;
                    }
                }

                nx = Math.Max(0, Math.Min(Math.Max(0, cw - w), nx));
                ny = Math.Max(0, Math.Min(Math.Max(0, ch - h), ny));
                Canvas.SetLeft(card, Math.Round(nx));
                Canvas.SetTop(card, Math.Round(ny));
                AutoDodgeEditBanner(ny, h, ch);
            };

            moveHandle.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_draggingCard != card || _isResizing) return;
                moveHandle.ReleaseMouseCapture();
                Panel.SetZIndex(card, 10);
                if (_editBanner != null) { _editBanner.Opacity = 1.0; _editBanner.IsHitTestVisible = true; }
                HideSnapGuides();

                WidgetItemConfig wc = _config.GetWidget(widgetId);
                if (wc != null)
                {
                    wc.X = Math.Round(Canvas.GetLeft(card));
                    wc.Y = Math.Round(Canvas.GetTop(card));
                    _config.Save();
                    if (LayoutPositionsSaved != null) LayoutPositionsSaved();
                }

                _draggingCard = null;
                _draggingWidgetId = null;
                e.Handled = true;
            };

            resizeHandle.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!_editMode) return;
                _draggingWidgetId = widgetId;
                _draggingCard = card;
                _isResizing = true;
                _dragStartMouse = e.GetPosition(_widgetCanvas);
                _dragStartX = Canvas.GetLeft(card);
                if (double.IsNaN(_dragStartX)) _dragStartX = 0;
                _dragStartY = Canvas.GetTop(card);
                if (double.IsNaN(_dragStartY)) _dragStartY = 0;
                _dragStartW = card.ActualWidth > 10 ? card.ActualWidth : card.Width;
                _dragStartH = card.ActualHeight > 10 ? card.ActualHeight : card.Height;
                Panel.SetZIndex(card, 120);
                if (_editBanner != null) { _editBanner.Opacity = 0.25; _editBanner.IsHitTestVisible = false; }
                resizeHandle.CaptureMouse();
                e.Handled = true;
            };

            resizeHandle.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (_draggingCard != card || !_isResizing || !resizeHandle.IsMouseCaptured) return;
                Point cur = e.GetPosition(_widgetCanvas);
                double nw = _dragStartW + (cur.X - _dragStartMouse.X);
                double nh = _dragStartH + (cur.Y - _dragStartMouse.Y);
                double cw = CanvasWidth;
                double ch = CanvasHeight;

                double minW = (widgetId == "Music") ? 230 : 130;
                double minH = (widgetId == "Music") ? (nw >= 460 ? 96 : 138) : 52;

                nw = Math.Max(minW, Math.Min(cw - _dragStartX, nw));
                nh = Math.Max(minH, Math.Min(ch - _dragStartY, nh));

                bool bypassSnap = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                HideSnapGuides();

                if (!bypassSnap)
                {
                    double guideX, guideY;
                    ApplyMagneticResizeSnap(widgetId, _dragStartX, _dragStartY, ref nw, ref nh, cw, ch, out guideX, out guideY);
                    if (guideX >= 0)
                    {
                        _snapLineV.X1 = guideX; _snapLineV.X2 = guideX;
                        _snapLineV.Y1 = 0; _snapLineV.Y2 = ch;
                        _snapLineV.Visibility = Visibility.Visible;
                    }
                    if (guideY >= 0)
                    {
                        _snapLineH.X1 = 0; _snapLineH.X2 = cw;
                        _snapLineH.Y1 = guideY; _snapLineH.Y2 = guideY;
                        _snapLineH.Visibility = Visibility.Visible;
                    }
                }

                card.Width = Math.Round(nw);
                card.Height = Math.Round(nh);
                AutoDodgeEditBanner(_dragStartY, nh, ch);
                TextBlock lbl;
                if (_widgetSizeLabels.TryGetValue(widgetId, out lbl))
                {
                    lbl.Text = string.Format("{0:0}×{1:0}", card.Width, card.Height);
                }
            };

            resizeHandle.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (_draggingCard != card || !_isResizing) return;
                resizeHandle.ReleaseMouseCapture();
                Panel.SetZIndex(card, 10);
                if (_editBanner != null) { _editBanner.Opacity = 1.0; _editBanner.IsHitTestVisible = true; }
                HideSnapGuides();

                WidgetItemConfig wc = _config.GetWidget(widgetId);
                if (wc != null)
                {
                    wc.Width = Math.Round(card.Width);
                    wc.Height = Math.Round(card.Height);
                    _config.Save();
                    ApplyThemeAndLayout();
                    if (LayoutPositionsSaved != null) LayoutPositionsSaved();
                }

                _draggingCard = null;
                _draggingWidgetId = null;
                _isResizing = false;
                e.Handled = true;
            };
        }

        private void ApplyMagneticMoveSnap(string selfId, ref double nx, ref double ny, double w, double h, double cw, double ch, out double guideX, out double guideY)
        {
            const double SNAP = 14.0;
            const double PAD = 16.0;
            const double GAP = 8.0;

            guideX = -1;
            guideY = -1;

            double bestDx = SNAP + 1;
            double bestX = nx;
            double bestGx = -1;

            double bestDy = SNAP + 1;
            double bestY = ny;
            double bestGy = -1;

            // Screen edges & center
            double[,] xTargets = new double[,]
            {
                { PAD, PAD },
                { cw - PAD - w, cw - PAD },
                { (cw - w) / 2.0, cw / 2.0 }
            };
            for (int i = 0; i < xTargets.GetLength(0); i++)
            {
                double d = Math.Abs(nx - xTargets[i, 0]);
                if (d < bestDx) { bestDx = d; bestX = xTargets[i, 0]; bestGx = xTargets[i, 1]; }
            }

            double[,] yTargets = new double[,]
            {
                { PAD, PAD },
                { ch - PAD - h, ch - PAD },
                { (ch - h) / 2.0, ch / 2.0 }
            };
            for (int i = 0; i < yTargets.GetLength(0); i++)
            {
                double d = Math.Abs(ny - yTargets[i, 0]);
                if (d < bestDy) { bestDy = d; bestY = yTargets[i, 0]; bestGy = yTargets[i, 1]; }
            }

            // Other enabled widgets: align edges OR snap flush 8px beside/above/below!
            foreach (WidgetItemConfig other in _config.Widgets)
            {
                if (!other.Enabled || other.Id == selfId) continue;
                Border oc;
                if (!_widgetCards.TryGetValue(other.Id, out oc)) continue;
                double ox = Canvas.GetLeft(oc); if (double.IsNaN(ox)) ox = other.X;
                double oy = Canvas.GetTop(oc); if (double.IsNaN(oy)) oy = other.Y;
                double ow = oc.ActualWidth > 10 ? oc.ActualWidth : other.Width;
                double oh = oc.ActualHeight > 10 ? oc.ActualHeight : other.Height;

                double[,] oxCandidates = new double[,]
                {
                    { ox, ox },                               // Left-to-left
                    { ox + ow - w, ox + ow },                 // Right-to-right
                    { ox + ow + GAP, ox + ow + GAP },         // Flush 8px right of other
                    { ox - GAP - w, ox - GAP }                // Flush 8px left of other
                };
                for (int i = 0; i < oxCandidates.GetLength(0); i++)
                {
                    double d = Math.Abs(nx - oxCandidates[i, 0]);
                    if (d < bestDx) { bestDx = d; bestX = oxCandidates[i, 0]; bestGx = oxCandidates[i, 1]; }
                }

                double[,] oyCandidates = new double[,]
                {
                    { oy, oy },                               // Top-to-top
                    { oy + oh - h, oy + oh },                 // Bottom-to-bottom
                    { oy + oh + GAP, oy + oh + GAP },         // Flush 8px below other
                    { oy - GAP - h, oy - GAP }                // Flush 8px above other
                };
                for (int i = 0; i < oyCandidates.GetLength(0); i++)
                {
                    double d = Math.Abs(ny - oyCandidates[i, 0]);
                    if (d < bestDy) { bestDy = d; bestY = oyCandidates[i, 0]; bestGy = oyCandidates[i, 1]; }
                }
            }

            if (bestDx <= SNAP) { nx = bestX; guideX = bestGx; }
            if (bestDy <= SNAP) { ny = bestY; guideY = bestGy; }
        }

        private void ApplyMagneticResizeSnap(string selfId, double x, double y, ref double nw, ref double nh, double cw, double ch, out double guideX, out double guideY)
        {
            const double SNAP = 12.0;
            const double PAD = 16.0;
            const double GAP = 8.0;

            guideX = -1;
            guideY = -1;
            double right = x + nw;
            double bottom = y + nh;

            double bestDx = SNAP + 1;
            double bestRight = right;
            double bestGx = -1;

            double bestDy = SNAP + 1;
            double bestBottom = bottom;
            double bestGy = -1;

            if (Math.Abs(right - (cw - PAD)) < bestDx) { bestDx = Math.Abs(right - (cw - PAD)); bestRight = cw - PAD; bestGx = cw - PAD; }
            if (Math.Abs(bottom - (ch - PAD)) < bestDy) { bestDy = Math.Abs(bottom - (ch - PAD)); bestBottom = ch - PAD; bestGy = ch - PAD; }

            foreach (WidgetItemConfig other in _config.Widgets)
            {
                if (!other.Enabled || other.Id == selfId) continue;
                Border oc;
                if (!_widgetCards.TryGetValue(other.Id, out oc)) continue;
                double ox = Canvas.GetLeft(oc); if (double.IsNaN(ox)) ox = other.X;
                double oy = Canvas.GetTop(oc); if (double.IsNaN(oy)) oy = other.Y;
                double ow = oc.ActualWidth > 10 ? oc.ActualWidth : other.Width;
                double oh = oc.ActualHeight > 10 ? oc.ActualHeight : other.Height;

                double[] rCands = new double[] { ox + ow, ox - GAP };
                foreach (double rc in rCands)
                {
                    double d = Math.Abs(right - rc);
                    if (d < bestDx) { bestDx = d; bestRight = rc; bestGx = rc; }
                }

                double[] bCands = new double[] { oy + oh, oy - GAP };
                foreach (double bc in bCands)
                {
                    double d = Math.Abs(bottom - bc);
                    if (d < bestDy) { bestDy = d; bestBottom = bc; bestGy = bc; }
                }
            }

            if (bestDx <= SNAP) { nw = bestRight - x; guideX = bestGx; }
            if (bestDy <= SNAP) { nh = bestBottom - y; guideY = bestGy; }
        }

        private void BuildMusicWidget()
        {
            _musicContent = new Grid();
            _playerContainer = new Grid();

            _artFrame = new Border { Width = 50, Height = 50, CornerRadius = new CornerRadius(8), ClipToBounds = true };
            Grid artInner = new Grid();
            _artPlaceholder = VectorIcons.Create(VectorIcons.MusicNote, 22, Brushes.White);
            _artImage = new Image { Stretch = Stretch.UniformToFill };
            artInner.Children.Add(_artPlaceholder);
            artInner.Children.Add(_artImage);
            _artFrame.Child = artInner;

            _titleText = new TextBlock
            {
                Text = "panelTrigger",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.None,
                TextWrapping = TextWrapping.NoWrap
            };
            Canvas.SetLeft(_titleText, 0);
            Canvas.SetTop(_titleText, 0);
            _titleClipHost = new Canvas { ClipToBounds = true, Height = 20 };
            _titleClipHost.Children.Add(_titleText);
            _titleClipHost.SizeChanged += delegate { ResetTitleMarquee(false); };
            _artistText = new TextBlock { Text = "Čekám na YouTube Music...", FontSize = 11.5, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };

            _icoSettings = VectorIcons.Create(VectorIcons.Settings, 14, Brushes.White);
            _btnSettings = CreateFlatIconButton(_icoSettings, 28);
            _btnSettings.ToolTip = "Nastavení";
            _btnSettings.Opacity = 0.72;
            _btnSettings.MouseEnter += delegate { _btnSettings.Opacity = 1.0; };
            _btnSettings.MouseLeave += delegate { _btnSettings.Opacity = 0.72; };
            _btnSettings.Click += delegate { if (SettingsRequested != null) SettingsRequested(); };

            _icoLike = VectorIcons.Create(VectorIcons.HeartOutline, 15, Brushes.White);
            _btnLike = CreateFlatIconButton(_icoLike, 30);
            _btnLike.ToolTip = "Líbí se mi";
            _btnLike.Click += delegate { _bridge.SendCommand("toggleLike"); };

            _icoPrev = VectorIcons.Create(VectorIcons.Prev, 16, Brushes.White);
            _btnPrev = CreateFlatIconButton(_icoPrev, 32);
            _btnPrev.Click += delegate { _bridge.SendCommand("prev"); };

            _icoPlayPause = VectorIcons.Create(VectorIcons.Play, 17, Brushes.Black);
            _btnPlayPause = CreateAccentCircleButton(_icoPlayPause, 38);
            _btnPlayPause.Click += delegate { _bridge.SendCommand("playPause"); };

            _icoNext = VectorIcons.Create(VectorIcons.Next, 16, Brushes.White);
            _btnNext = CreateFlatIconButton(_icoNext, 32);
            _btnNext.Click += delegate { _bridge.SendCommand("next"); };

            _icoMute = VectorIcons.Create(VectorIcons.VolumeHigh, 15, Brushes.White);
            _btnMute = CreateFlatIconButton(_icoMute, 28);
            _btnMute.Click += delegate { _bridge.SendCommand("toggleMute"); };

            _volumeSlider = new Slider { Minimum = 0, Maximum = 100, Value = 100, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, Cursor = Cursors.Hand };
            _volumeSlider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> ev)
            {
                if (_suppressVolumeEvent) return;
                Dictionary<string, object> p = new Dictionary<string, object>();
                p["volume"] = (int)Math.Round(ev.NewValue);
                _bridge.SendCommand("setVolume", p);
            };

            _timeCurText = new TextBlock { Text = "0:00", FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
            _timeTotText = new TextBlock { Text = "0:00", FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
            _progressSlider = new Slider { Minimum = 0, Maximum = 100, Value = 0, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, Cursor = Cursors.Hand };
            _progressSlider.PreviewMouseLeftButtonDown += delegate { _isDraggingSeek = true; };
            _progressSlider.PreviewMouseLeftButtonUp += delegate
            {
                _isDraggingSeek = false;
                Dictionary<string, object> p = new Dictionary<string, object>();
                p["seconds"] = _progressSlider.Value;
                _bridge.SendCommand("seek", p);
            };

            // Vector-icon Pill Tabs
            _icoPlaylists = VectorIcons.Create(VectorIcons.Playlist, 13, Brushes.White);
            _lblPlaylists = new TextBlock { Text = "Playlisty", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _tabPlaylists = CreateIconPillButton(_icoPlaylists, _lblPlaylists);
            _tabPlaylists.Click += delegate { OnTabClicked("playlists"); };

            _icoQueue = VectorIcons.Create(VectorIcons.Queue, 13, Brushes.White);
            _lblQueue = new TextBlock { Text = "Fronta", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _tabQueue = CreateIconPillButton(_icoQueue, _lblQueue);
            _tabQueue.Click += delegate { OnTabClicked("queue"); };

            _icoRefresh = VectorIcons.Create(VectorIcons.Refresh, 14, Brushes.White);
            _btnRefresh = CreateFlatIconButton(_icoRefresh, 26);
            _btnRefresh.ToolTip = "Obnovit seznam";
            _btnRefresh.Click += delegate
            {
                _bridge.SendCommand("refreshPlaylists");
                if (_activeTab == "tracks" && _selectedPlaylist != null)
                {
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["playlistId"] = _selectedPlaylist.Id;
                    _bridge.SendCommand("getPlaylistTracks", p);
                }
            };

            // Floating Side-Flyout Drawer (opens cleanly beside Music without pushing down widgets below!)
            _drawerFlyout = new Border
            {
                Width = 310,
                MaxHeight = 420,
                CornerRadius = new CornerRadius(15),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                Visibility = Visibility.Collapsed
            };

            _drawerArea = new Grid();
            _drawerArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Flyout top bar (title + refresh + close X)
            _drawerArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Tracks sub-header (when inside playlist)
            _drawerArea.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Scroll list

            DockPanel flyoutHeader = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 0, 0, 8) };
            Grid.SetRow(flyoutHeader, 0);

            StackPanel flyoutRightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(flyoutRightBtns, Dock.Right);

            _icoCloseDrawer = VectorIcons.Create(VectorIcons.Close, 13, Brushes.White);
            _btnCloseDrawer = CreateFlatIconButton(_icoCloseDrawer, 26);
            _btnCloseDrawer.ToolTip = "Zavřít";
            _btnCloseDrawer.Margin = new Thickness(4, 0, 0, 0);
            _btnCloseDrawer.Click += delegate
            {
                _drawerOpen = false;
                ApplyDrawerVisibility();
            };

            flyoutRightBtns.Children.Add(_btnRefresh);
            flyoutRightBtns.Children.Add(_btnCloseDrawer);
            flyoutHeader.Children.Add(flyoutRightBtns);

            _flyoutTitleText = new TextBlock
            {
                Text = "Playlisty",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            flyoutHeader.Children.Add(_flyoutTitleText);
            _drawerArea.Children.Add(flyoutHeader);

            _tracksHeaderBar = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
            Grid.SetRow(_tracksHeaderBar, 1);

            DockPanel backRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 5) };
            _btnBackPlaylists = CreatePillButton("Zpět", 11);
            DockPanel.SetDock(_btnBackPlaylists, Dock.Left);
            _btnBackPlaylists.Click += delegate
            {
                _activeTab = "playlists";
                _selectedPlaylist = null;
                RebuildActiveList();
            };

            StackPanel plAct = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(plAct, Dock.Right);
            _btnPlayCurrentPl = CreatePillButton("Přehrát", 11);
            _btnPlayCurrentPl.Margin = new Thickness(0, 0, 5, 0);
            _btnPlayCurrentPl.Click += delegate
            {
                if (_selectedPlaylist != null)
                {
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["playlistId"] = _selectedPlaylist.Id;
                    _bridge.SendCommand("playPlaylist", p);
                }
            };
            _btnShuffleCurrentPl = CreatePillButton("Náhodně", 11);
            _btnShuffleCurrentPl.Click += delegate
            {
                if (_selectedPlaylist != null)
                {
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["playlistId"] = _selectedPlaylist.Id;
                    _bridge.SendCommand("shufflePlaylist", p);
                }
            };
            plAct.Children.Add(_btnPlayCurrentPl);
            plAct.Children.Add(_btnShuffleCurrentPl);

            backRow.Children.Add(_btnBackPlaylists);
            backRow.Children.Add(plAct);
            _tracksHeaderBar.Children.Add(backRow);

            _tracksTitleText = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(2, 0, 2, 2) };
            _tracksHeaderBar.Children.Add(_tracksTitleText);
            _drawerArea.Children.Add(_tracksHeaderBar);

            _listScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            Grid.SetRow(_listScroll, 2);

            _listPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 4, 0) };
            _emptyHint = new TextBlock
            {
                Text = "Zatím nejsou načtené žádné playlisty.\nOtevři music.youtube.com v Chrome a obnov seznam.",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 10, 4, 6)
            };
            _listPanel.Children.Add(_emptyHint);
            _listScroll.Content = _listPanel;
            _drawerArea.Children.Add(_listScroll);

            _drawerFlyout.Child = _drawerArea;
            _flyoutCanvas.Children.Add(_drawerFlyout);

            WrapWidgetCard("Music", "Hudební přehrávač", _musicContent);
        }

        private void BuildClockWidget()
        {
            Viewbox vb = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _clockTimeText = new TextBlock { Text = DateTime.Now.ToString("HH:mm"), FontSize = 34, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Center };
            _clockDateText = new TextBlock { Text = "", FontSize = 11.5, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) };
            sp.Children.Add(_clockTimeText);
            sp.Children.Add(_clockDateText);
            vb.Child = sp;
            WrapWidgetCard("Clock", "Hodiny", vb);
        }

        private void BuildHardwareWidget()
        {
            _hwPanel = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
            ScrollViewer sv = new ScrollViewer { Content = _hwPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            WrapWidgetCard("Hardware", "Hardware", sv);
        }

        private void BuildNetworkWidget()
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical };
            DockPanel header = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
            _netHeaderLabel = new TextBlock { Text = Loc.T("ov.net_header"), FontSize = 10.5, FontWeight = FontWeights.Bold, Tag = "sub" };
            DockPanel.SetDock(_netHeaderLabel, Dock.Left);
            StackPanel speeds = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(speeds, Dock.Right);
            _netDlText = new TextBlock { Text = "↓ 0 KB/s", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 10, 0) };
            _netUlText = new TextBlock { Text = "↑ 0 KB/s", FontSize = 11.5, FontWeight = FontWeights.Medium };
            speeds.Children.Add(_netDlText);
            speeds.Children.Add(_netUlText);
            header.Children.Add(_netHeaderLabel);
            header.Children.Add(speeds);
            sp.Children.Add(header);

            _netSparkGrid = new Grid { Height = 26 };
            sp.Children.Add(_netSparkGrid);
            WrapWidgetCard("Network", Loc.T("widget.Network"), sp);
        }

        private void BuildAudioVizWidget()
        {
            _vizBarsGrid = new Grid { VerticalAlignment = VerticalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch, ClipToBounds = true };
            Border card = WrapWidgetCard("AudioViz", "Audio Vizualizér", _vizBarsGrid);
            card.Padding = new Thickness(12, 8, 12, 8);
            card.CornerRadius = new CornerRadius(18);
            card.SizeChanged += delegate
            {
                if (_config != null && _config.AudioVizAutoBars != false)
                {
                    int target = ComputeVizBarCount(card.ActualWidth);
                    if (target != _vizBars.Count) RebuildVizBars();
                }
            };
        }

        private int ComputeVizBarCount(double cardWidth)
        {
            if (_config != null && _config.AudioVizAutoBars == false)
            {
                return Math.Max(8, Math.Min(128, _config.AudioVizBars));
            }
            double w = cardWidth > 40 ? cardWidth : (_config != null && _config.GetWidget("AudioViz") != null ? _config.GetWidget("AudioViz").Width : 310);
            double inner = Math.Max(60, w - 20);
            int count = (int)Math.Round(inner / 9.0);
            return Math.Max(10, Math.Min(128, count));
        }

        private void RebuildVizBars()
        {
            Border vizCard = null;
            _widgetCards.TryGetValue("AudioViz", out vizCard);
            Border vizGlow = null;
            _widgetGlows.TryGetValue("AudioViz", out vizGlow);
            double curW = (vizCard != null && vizCard.ActualWidth > 40) ? vizCard.ActualWidth : 0;
            int count = ComputeVizBarCount(curW);
            bool centerWave = (_config != null && _config.AudioVizStyle == "CenterWave");
            bool transparentCard = (_config != null && _config.AudioVizTransparentBg && !_editMode);

            _vizCenterWave = centerWave;
            _vizPeakAccentEnabled = (_config != null && _config.AudioVizPeakAccent);
            SolidColorBrush baseScb = _accentBg as SolidColorBrush;
            _vizBaseBarColor = baseScb != null ? baseScb.Color : Colors.White;
            Color peakParsed;
            if (_config != null && !string.IsNullOrWhiteSpace(_config.AudioVizPeakColorHex) &&
                CustomCssSheet.TryParseColor(_config.AudioVizPeakColorHex, out peakParsed))
            {
                _vizPeakColor = peakParsed;
            }
            else
            {
                _vizPeakColor = Color.FromRgb(255, 48, 86);
            }

            _vizBarsGrid.Height = double.NaN;
            _vizBarsGrid.Children.Clear();
            _vizBarsGrid.ColumnDefinitions.Clear();
            _vizBars.Clear();
            _vizBarBrushes.Clear();

            if (vizCard != null)
            {
                vizCard.Clip = null;
                if (transparentCard)
                {
                    vizCard.Padding = new Thickness(4, 2, 4, 2);
                    vizCard.Background = Brushes.Transparent;
                    vizCard.BorderBrush = Brushes.Transparent;
                    vizCard.BorderThickness = new Thickness(0);
                    vizCard.Effect = null;
                    if (vizGlow != null) vizGlow.Visibility = Visibility.Collapsed;
                }
            }

            double radius = count > 64 ? 1.5 : (count > 36 ? 2.5 : 4.0);
            double hMargin = count > 80 ? 0.5 : (count > 52 ? 0.9 : (count > 32 ? 1.3 : 2.0));
            double maxBarW = count > 64 ? 4.5 : (count > 36 ? 6.5 : 8.5);
            Brush barFill = _accentBg;
            double barOpacity = 1.0;
            _vizCssBarOverride = false;
            if (_config != null && _config.EnableCustomCss && _cssSheet.HasContent)
            {
                Dictionary<string, string> barProps = _cssSheet.GetMergedProperties(".viz-bar");
                string bv;
                if (barProps.TryGetValue("background", out bv) || barProps.TryGetValue("background-color", out bv))
                {
                    Brush pb = CustomCssSheet.ParseBrush(bv);
                    if (pb != null) { barFill = pb; _vizCssBarOverride = true; }
                }
                if (barProps.TryGetValue("border-radius", out bv))
                {
                    double br;
                    if (CustomCssSheet.TryParsePx(bv, out br)) radius = Math.Max(0, Math.Min(12, br));
                }
                if (barProps.TryGetValue("opacity", out bv))
                {
                    double op;
                    if (double.TryParse(bv, NumberStyles.Float, CultureInfo.InvariantCulture, out op))
                        barOpacity = Math.Max(0.1, Math.Min(1.0, op));
                }
            }

            for (int i = 0; i < count; i++)
            {
                _vizBarsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Brush fillForBar = barFill;
                if (_vizPeakAccentEnabled && !_vizCssBarOverride)
                {
                    LinearGradientBrush lgb = new LinearGradientBrush
                    {
                        StartPoint = new Point(0.5, 0.0),
                        EndPoint = new Point(0.5, 1.0)
                    };
                    if (centerWave)
                    {
                        lgb.GradientStops.Add(new GradientStop(_vizBaseBarColor, 0.0));
                        lgb.GradientStops.Add(new GradientStop(_vizBaseBarColor, 0.50));
                        lgb.GradientStops.Add(new GradientStop(_vizBaseBarColor, 1.0));
                    }
                    else
                    {
                        lgb.GradientStops.Add(new GradientStop(_vizBaseBarColor, 0.0));
                        lgb.GradientStops.Add(new GradientStop(_vizBaseBarColor, 0.38));
                        lgb.GradientStops.Add(new GradientStop(_vizBaseBarColor, 0.78));
                    }
                    _vizBarBrushes.Add(lgb);
                    fillForBar = lgb;
                }

                Rectangle bar = new Rectangle
                {
                    Height = 5,
                    MaxWidth = maxBarW,
                    RadiusX = radius,
                    RadiusY = radius,
                    Fill = fillForBar,
                    Opacity = barOpacity,
                    Margin = new Thickness(hMargin, 0, hMargin, 0),
                    VerticalAlignment = centerWave ? VerticalAlignment.Center : VerticalAlignment.Bottom,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                Grid.SetColumn(bar, i);
                _vizBarsGrid.Children.Add(bar);
                _vizBars.Add(bar);
            }
            _vizLevels = new double[count];
        }

        private void BuildStorageWidget()
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical };
            DockPanel header = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 6) };
            _storageHeaderLabel = new TextBlock { Text = Loc.T("ov.storage_header"), FontSize = 10.5, FontWeight = FontWeights.Bold, Tag = "sub" };
            DockPanel.SetDock(_storageHeaderLabel, Dock.Left);
            _uptimeText = new TextBlock { Text = "0h 0m", FontSize = 11, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(_uptimeText, Dock.Right);
            header.Children.Add(_storageHeaderLabel);
            header.Children.Add(_uptimeText);
            sp.Children.Add(header);

            _drivesPanel = new StackPanel { Orientation = Orientation.Vertical };
            sp.Children.Add(_drivesPanel);
            WrapWidgetCard("Storage", Loc.T("widget.Storage"), sp);
        }

        private void BuildHomeAssistantWidget()
        {
            DockPanel root = new DockPanel { LastChildFill = true };

            DockPanel header = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 7) };
            DockPanel.SetDock(header, Dock.Top);
            TextBlock lbl = new TextBlock { Text = "HOME ASSISTANT", FontSize = 10, FontWeight = FontWeights.Bold, Tag = "sub" };
            DockPanel.SetDock(lbl, Dock.Left);
            _haStatusDot = new Ellipse { Width = 7, Height = 7, Fill = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_haStatusDot, Dock.Right);
            header.Children.Add(lbl);
            header.Children.Add(_haStatusDot);
            root.Children.Add(header);

            _haScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            StackPanel contentWrap = new StackPanel();
            _haEmptyText = new TextBlock
            {
                Text = "Nastav URL, token a entity v Nastavení → Home Assistant",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            _haTileGrid = new UniformGrid { Columns = 2 };
            contentWrap.Children.Add(_haEmptyText);
            contentWrap.Children.Add(_haTileGrid);
            _haScroll.Content = contentWrap;
            root.Children.Add(_haScroll);

            WrapWidgetCard("HomeAssistant", "Home Assistant", root);
        }

        private void BuildCustomNoteWidget()
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Vertical };
            _noteTitleText = new TextBlock { Text = "SNOWBLIND PC", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 3) };
            _noteBodyText = new TextBlock { Text = "", FontSize = 13, TextWrapping = TextWrapping.Wrap };
            sp.Children.Add(_noteTitleText);
            sp.Children.Add(_noteBodyText);
            WrapWidgetCard("CustomNote", "Vlastní text", sp);
        }

        private void OnTabClicked(string targetTab)
        {
            if (_drawerOpen && (_activeTab == targetTab || (targetTab == "playlists" && _activeTab == "tracks")))
            {
                _drawerOpen = false;
            }
            else
            {
                _activeTab = targetTab;
                if (targetTab == "playlists") _selectedPlaylist = null;
                _drawerOpen = true;
                if (targetTab == "playlists" && _bridge.Playlists.Count == 0)
                {
                    _bridge.SendCommand("refreshPlaylists");
                }
            }
            ApplyDrawerVisibility();
            RebuildActiveList();
        }

        private static void DetachFromParent(UIElement el)
        {
            if (el == null) return;
            DependencyObject parent = LogicalTreeHelper.GetParent(el);
            Panel p = parent as Panel;
            if (p != null) { p.Children.Remove(el); return; }
            Decorator d = parent as Decorator;
            if (d != null) { d.Child = null; return; }
            ContentControl cc = parent as ContentControl;
            if (cc != null) { cc.Content = null; }
        }

        private void RebuildPlayerInterior(bool horizontalBar)
        {
            foreach (UIElement el in new UIElement[]
            {
                _artFrame, _titleClipHost, _artistText, _btnSettings,
                _btnLike, _btnPrev, _btnPlayPause, _btnNext,
                _btnMute, _volumeSlider, _timeCurText, _progressSlider, _timeTotText,
                _tabPlaylists, _tabQueue
            })
            {
                DetachFromParent(el);
            }
            _playerContainer.Children.Clear();
            _playerContainer.RowDefinitions.Clear();
            _playerContainer.ColumnDefinitions.Clear();

            if (!horizontalBar)
            {
                // Tight, zero-wasted-space vertical card: combines Transport + Volume onto 1 sleek row when width >= 270px!
                WidgetItemConfig mCfg = _config != null ? _config.GetWidget("Music") : null;
                double cardW = mCfg != null ? mCfg.Width : 310;
                bool inlineVol = (cardW >= 270);

                _playerContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 0: Header
                _playerContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 1: Seek
                _playerContainer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 2: Controls (centered cleanly, no dead gap!)
                _playerContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 3: Playlists / Queue tabs

                Grid top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(top, 0);

                _artFrame.Width = 38;
                _artFrame.Height = 38;
                _artFrame.Margin = new Thickness(0, 0, 8, 0);
                Grid.SetColumn(_artFrame, 0);
                top.Children.Add(_artFrame);

                StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
                _titleText.FontSize = 13;
                _artistText.FontSize = 11;
                meta.Children.Add(_titleClipHost);
                meta.Children.Add(_artistText);
                Grid.SetColumn(meta, 1);
                top.Children.Add(meta);

                Grid.SetColumn(_btnSettings, 2);
                _btnSettings.VerticalAlignment = VerticalAlignment.Top;
                top.Children.Add(_btnSettings);
                _playerContainer.Children.Add(top);

                // Slim Seek bar
                Grid seek = new Grid { Margin = new Thickness(0, 5, 0, 2) };
                seek.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                seek.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                seek.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(seek, 1);
                _timeCurText.Margin = new Thickness(0, 0, 6, 0);
                _timeTotText.Margin = new Thickness(6, 0, 0, 0);
                Grid.SetColumn(_timeCurText, 0);
                Grid.SetColumn(_progressSlider, 1);
                Grid.SetColumn(_timeTotText, 2);
                seek.Children.Add(_timeCurText);
                seek.Children.Add(_progressSlider);
                seek.Children.Add(_timeTotText);
                _playerContainer.Children.Add(seek);

                if (inlineVol)
                {
                    // Single unified row: Transport on left + Volume on right (zero wasted whitespace!)
                    Grid ctrlRow = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) };
                    ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    Grid.SetRow(ctrlRow, 2);

                    StackPanel transport = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                    _btnLike.Width = 26; _btnLike.Height = 26; _btnLike.Margin = new Thickness(0, 0, 3, 0);
                    _btnPrev.Width = 26; _btnPrev.Height = 26; _btnPrev.Margin = new Thickness(0, 0, 4, 0);
                    _btnPlayPause.Width = 34; _btnPlayPause.Height = 34; _btnPlayPause.Margin = new Thickness(0, 0, 4, 0);
                    _btnNext.Width = 26; _btnNext.Height = 26; _btnNext.Margin = new Thickness(0);
                    transport.Children.Add(_btnLike);
                    transport.Children.Add(_btnPrev);
                    transport.Children.Add(_btnPlayPause);
                    transport.Children.Add(_btnNext);
                    Grid.SetColumn(transport, 0);
                    ctrlRow.Children.Add(transport);

                    Grid vol = new Grid { VerticalAlignment = VerticalAlignment.Center };
                    vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    _btnMute.Width = 24; _btnMute.Height = 24; _btnMute.Margin = new Thickness(0, 0, 4, 0);
                    _volumeSlider.Width = double.NaN;
                    _volumeSlider.Margin = new Thickness(0);
                    Grid.SetColumn(_btnMute, 0);
                    Grid.SetColumn(_volumeSlider, 1);
                    vol.Children.Add(_btnMute);
                    vol.Children.Add(_volumeSlider);
                    Grid.SetColumn(vol, 1);
                    ctrlRow.Children.Add(vol);

                    _playerContainer.Children.Add(ctrlRow);
                }
                else
                {
                    // Narrow card fallback: tight 2-line controls
                    StackPanel ctrlStack = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) };
                    Grid.SetRow(ctrlStack, 2);

                    StackPanel transport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3) };
                    _btnLike.Width = 26; _btnLike.Height = 26; _btnLike.Margin = new Thickness(0, 0, 6, 0);
                    _btnPrev.Width = 26; _btnPrev.Height = 26; _btnPrev.Margin = new Thickness(0, 0, 6, 0);
                    _btnPlayPause.Width = 32; _btnPlayPause.Height = 32; _btnPlayPause.Margin = new Thickness(0, 0, 6, 0);
                    _btnNext.Width = 26; _btnNext.Height = 26; _btnNext.Margin = new Thickness(0);
                    transport.Children.Add(_btnLike);
                    transport.Children.Add(_btnPrev);
                    transport.Children.Add(_btnPlayPause);
                    transport.Children.Add(_btnNext);
                    ctrlStack.Children.Add(transport);

                    Grid vol = new Grid();
                    vol.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    vol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    _btnMute.Width = 22; _btnMute.Height = 22; _btnMute.Margin = new Thickness(0, 0, 5, 0);
                    _volumeSlider.Width = double.NaN;
                    _volumeSlider.Margin = new Thickness(0);
                    Grid.SetColumn(_btnMute, 0);
                    Grid.SetColumn(_volumeSlider, 1);
                    vol.Children.Add(_btnMute);
                    vol.Children.Add(_volumeSlider);
                    ctrlStack.Children.Add(vol);

                    _playerContainer.Children.Add(ctrlStack);
                }

                // Clean equal-width Playlists / Queue pill row pinned neatly at bottom
                UniformGrid tabs = new UniformGrid { Rows = 1, Columns = 2 };
                Grid.SetRow(tabs, 3);
                _tabPlaylists.Margin = new Thickness(0, 0, 3, 0);
                _tabQueue.Margin = new Thickness(3, 0, 0, 0);
                tabs.Children.Add(_tabPlaylists);
                tabs.Children.Add(_tabQueue);
                _playerContainer.Children.Add(tabs);
            }
            else
            {
                _playerContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _playerContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Grid main = new Grid();
                main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                main.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(main, 0);

                _artFrame.Width = 46;
                _artFrame.Height = 46;
                _artFrame.Margin = new Thickness(0, 0, 12, 0);
                Grid.SetColumn(_artFrame, 0);
                main.Children.Add(_artFrame);

                StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                _titleText.FontSize = 15;
                _artistText.FontSize = 12;
                meta.Children.Add(_titleClipHost);
                meta.Children.Add(_artistText);
                Grid.SetColumn(meta, 1);
                main.Children.Add(meta);

                StackPanel transport = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
                _btnLike.Margin = new Thickness(0, 0, 4, 0);
                _btnPrev.Margin = new Thickness(0, 0, 5, 0);
                _btnPlayPause.Margin = new Thickness(0, 0, 5, 0);
                _btnNext.Margin = new Thickness(0);
                transport.Children.Add(_btnLike);
                transport.Children.Add(_btnPrev);
                transport.Children.Add(_btnPlayPause);
                transport.Children.Add(_btnNext);
                Grid.SetColumn(transport, 2);
                main.Children.Add(transport);

                StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                _btnMute.Margin = new Thickness(0, 0, 4, 0);
                _volumeSlider.Width = 72;
                _volumeSlider.Margin = new Thickness(0, 0, 10, 0);
                _tabPlaylists.Margin = new Thickness(0, 0, 5, 0);
                _tabQueue.Margin = new Thickness(0, 0, 8, 0);
                right.Children.Add(_btnMute);
                right.Children.Add(_volumeSlider);
                right.Children.Add(_tabPlaylists);
                right.Children.Add(_tabQueue);
                right.Children.Add(_btnSettings);
                Grid.SetColumn(right, 3);
                main.Children.Add(right);

                _playerContainer.Children.Add(main);

                Grid seek = new Grid { Margin = new Thickness(0, 8, 0, 0) };
                seek.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                seek.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                seek.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetRow(seek, 1);
                _timeCurText.Margin = new Thickness(0, 0, 8, 0);
                _timeTotText.Margin = new Thickness(8, 0, 0, 0);
                Grid.SetColumn(_timeCurText, 0);
                Grid.SetColumn(_progressSlider, 1);
                Grid.SetColumn(_timeTotText, 2);
                seek.Children.Add(_timeCurText);
                seek.Children.Add(_progressSlider);
                seek.Children.Add(_timeTotText);
                _playerContainer.Children.Add(seek);
            }
        }

        private void ApplyThemeAndLayout()
        {
            if (_config == null) return;
            _theme = ThemeCatalog.Get(_config.Theme);
            ThemeOverrideConfig ts = _config.GetThemeSettings(_theme.Id);

            // Load & parse Custom CSS if enabled
            if (_config.EnableCustomCss)
            {
                string rawCss = CustomCssSheet.CombineAndLoad(_themesDir, _config.CustomCssFile, _config.CustomCssInline);
                _cssSheet = CustomCssSheet.Parse(rawCss);
            }
            else
            {
                _cssSheet = new CustomCssSheet();
            }

            _scaleTransform.ScaleX = _config.UiScale;
            _scaleTransform.ScaleY = _config.UiScale;

            // Resolve base colors from Theme + Per-Theme Overrides
            Color basePanelCol = _theme.PanelBaseColor;
            Color parsedTmp;
            if (!string.IsNullOrWhiteSpace(ts.CardBgHex) && CustomCssSheet.TryParseColor(ts.CardBgHex, out parsedTmp))
                basePanelCol = parsedTmp;

            double effAlpha = Math.Max(0.0, Math.Min(1.0, ts.CardOpacity));
            byte cardA = (byte)Math.Round(effAlpha * 255.0);

            Color fgCol = _theme.FgPrimary;
            Color fgSecCol = _theme.FgSecondary;
            if (!string.IsNullOrWhiteSpace(ts.TextColorHex) && CustomCssSheet.TryParseColor(ts.TextColorHex, out parsedTmp))
            {
                fgCol = parsedTmp;
                fgSecCol = Color.FromArgb(180, parsedTmp.R, parsedTmp.G, parsedTmp.B);
            }

            Color accCol = _theme.Accent;
            Color accFgCol = _theme.AccentFg;
            if (!string.IsNullOrWhiteSpace(ts.AccentColorHex) && CustomCssSheet.TryParseColor(ts.AccentColorHex, out parsedTmp))
            {
                accCol = parsedTmp;
                double luma = 0.299 * accCol.R + 0.587 * accCol.G + 0.114 * accCol.B;
                accFgCol = luma > 155 ? Color.FromRgb(14, 15, 20) : Color.FromRgb(255, 255, 255);
            }

            Color borderBaseCol = _theme.Hairline;
            if (!string.IsNullOrWhiteSpace(ts.BorderColorHex) && CustomCssSheet.TryParseColor(ts.BorderColorHex, out parsedTmp))
                borderBaseCol = parsedTmp;
            byte borderA = (byte)Math.Round(Math.Max(0.0, Math.Min(1.0, ts.BorderOpacity)) * 255.0);
            Color finalBorderCol = Color.FromArgb(borderA, borderBaseCol.R, borderBaseCol.G, borderBaseCol.B);

            Brush panelBrush = new SolidColorBrush(Color.FromArgb(cardA, basePanelCol.R, basePanelCol.G, basePanelCol.B));
            Brush borderBrush = new SolidColorBrush(finalBorderCol);
            Brush fgBrush = new SolidColorBrush(fgCol);
            Brush fgSecBrush = new SolidColorBrush(fgSecCol);
            Brush accBrush = new SolidColorBrush(accCol);
            Brush accFgBrush = new SolidColorBrush(accFgCol);
            Brush hoverBrush = new SolidColorBrush(_theme.Hover);
            Brush activeRowBrush = new SolidColorBrush(_theme.ActiveRow);
            Brush pillBrush = new SolidColorBrush(_theme.PillBg);
            Brush trackBrush = new SolidColorBrush(_theme.TrackBg);
            Brush scrollBrush = new SolidColorBrush(_theme.ScrollThumb);

            double borderThick = Math.Max(0.0, Math.Min(8.0, ts.BorderThickness));
            double cardRadius = Math.Max(0.0, Math.Min(36.0, ts.CornerRadius));
            double cardPad = Math.Max(4.0, Math.Min(24.0, ts.CardPadding));
            Thickness defaultPadding = new Thickness(cardPad, Math.Max(4, cardPad - 2), cardPad, Math.Max(4, cardPad - 2));
            FontFamily rootFont = new FontFamily("Segoe UI");
            _overrideFontWeight = ParseOptionalFontWeight(ts.TextWeight);

            // Apply :root CSS variables if Custom CSS is active
            if (_config.EnableCustomCss && _cssSheet.HasContent)
            {
                string v;
                Brush b;
                double px;
                if ((v = _cssSheet.GetVariable("--bg")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) panelBrush = b;
                if ((v = _cssSheet.GetVariable("--border-color")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) borderBrush = b;
                if ((v = _cssSheet.GetVariable("--border-width")) != null && CustomCssSheet.TryParsePx(v, out px)) borderThick = Math.Max(0, Math.Min(16, px));
                if ((v = _cssSheet.GetVariable("--border-radius")) != null && CustomCssSheet.TryParsePx(v, out px)) cardRadius = Math.Max(0, Math.Min(48, px));
                if ((v = _cssSheet.GetVariable("--padding")) != null)
                {
                    Thickness pt;
                    if (CustomCssSheet.TryParseThickness(v, out pt)) defaultPadding = pt;
                }
                if ((v = _cssSheet.GetVariable("--text")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) fgBrush = b;
                if ((v = _cssSheet.GetVariable("--text-muted")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) fgSecBrush = b;
                if ((v = _cssSheet.GetVariable("--accent")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) accBrush = b;
                if ((v = _cssSheet.GetVariable("--accent-fg")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) accFgBrush = b;
                if ((v = _cssSheet.GetVariable("--hover-bg")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) hoverBrush = b;
                if ((v = _cssSheet.GetVariable("--active-bg")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) activeRowBrush = b;
                if ((v = _cssSheet.GetVariable("--pill-bg")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) pillBrush = b;
                if ((v = _cssSheet.GetVariable("--track-bg")) != null && (b = CustomCssSheet.ParseBrush(v)) != null) trackBrush = b;
                if ((v = _cssSheet.GetVariable("--font-family")) != null)
                {
                    FontFamily ff = CustomCssSheet.ParseFontFamily(v);
                    if (ff != null) rootFont = ff;
                }
                if ((v = _cssSheet.GetVariable("--font-weight")) != null)
                {
                    _overrideFontWeight = ParseOptionalFontWeight(v);
                }
            }

            FontFamily = rootFont;

            _fgPrimary = fgBrush;
            _fgSecondary = fgSecBrush;
            _panelBg = panelBrush;
            _hairlineBrush = borderBrush;
            _hoverBg = hoverBrush;
            _activeRowBg = activeRowBrush;
            _pillBg = pillBrush;
            _accentBg = accBrush;
            _accentFg = accFgBrush;
            _trackBg = trackBrush;
            _scrollThumbBg = scrollBrush;

            // Build per-theme DropShadow / Glow effect if enabled
            DropShadowEffect defaultShadow = null;
            if (ts.EnableShadow && ts.ShadowBlur > 0)
            {
                Color shCol = _theme.IsDark ? accCol : Color.FromRgb(0, 0, 0);
                defaultShadow = new DropShadowEffect
                {
                    Color = shCol,
                    BlurRadius = ts.ShadowBlur,
                    ShadowDepth = 0,
                    Opacity = _theme.IsDark ? 0.55 : 0.35
                };
            }
            if (_config.EnableCustomCss && _cssSheet.HasContent)
            {
                string shColorVar = _cssSheet.GetVariable("--shadow-color");
                string shBlurVar = _cssSheet.GetVariable("--shadow-blur");
                if (shColorVar != null || shBlurVar != null)
                {
                    Color sc = Colors.Black;
                    if (shColorVar != null) CustomCssSheet.TryParseColor(shColorVar, out sc);
                    double sb = ts.ShadowBlur > 0 ? ts.ShadowBlur : 14;
                    if (shBlurVar != null) CustomCssSheet.TryParsePx(shBlurVar, out sb);
                    defaultShadow = sb > 0 ? new DropShadowEffect { Color = Color.FromRgb(sc.R, sc.G, sc.B), Opacity = sc.A / 255.0, BlurRadius = sb, ShadowDepth = 0 } : null;
                }
            }

            // Refresh localized static strings across overlay
            RefreshLocalizedLabels();

            // Style all widget cards & zero-shift Edit Overlays
            // IMPORTANT: Never attach DropShadowEffect directly to card (that blurs text & fogs semi-transparent fills!).
            // Instead apply DropShadowEffect ONLY to the perimeter-only _widgetGlows border behind content.
            foreach (KeyValuePair<string, Border> kv in _widgetCards)
            {
                Border card = kv.Value;
                card.Background = _panelBg;
                card.BorderBrush = _editMode ? _accentBg : _hairlineBrush;
                card.BorderThickness = new Thickness(_editMode ? Math.Max(1.5, borderThick) : borderThick);
                card.CornerRadius = new CornerRadius(cardRadius);
                card.Padding = defaultPadding;
                card.Opacity = 1.0;
                card.Effect = null;

                DropShadowEffect cardShadow = defaultShadow != null ? defaultShadow.Clone() : null;
                if (_config.EnableCustomCss && _cssSheet.HasContent)
                {
                    string widgetClass = ".widget-" + GetCssWidgetSlug(kv.Key);
                    Dictionary<string, string> cardProps = _cssSheet.GetMergedProperties(".card", ".widget", ".panel-card", widgetClass);
                    CustomCssSheet.ApplyToBorder(card, cardProps, _editMode);
                    string bsVal;
                    if (cardProps.TryGetValue("box-shadow", out bsVal))
                    {
                        cardShadow = CustomCssSheet.ParseBoxShadow(bsVal);
                    }
                    // Ensure card itself NEVER keeps Effect on its visual subtree
                    card.Effect = null;
                }

                Border glow;
                if (_widgetGlows.TryGetValue(kv.Key, out glow))
                {
                    ApplyPerimeterGlow(glow, card, cardShadow);
                }
            }
            foreach (KeyValuePair<string, Grid> kv in _widgetEditOverlays)
            {
                kv.Value.Visibility = _editMode ? Visibility.Visible : Visibility.Collapsed;
            }
            foreach (KeyValuePair<string, TextBlock> kv in _widgetSizeLabels)
            {
                WidgetItemConfig wc = _config.GetWidget(kv.Key);
                kv.Value.Text = wc != null ? string.Format("{0:0}×{1:0}", wc.Width, wc.Height) : "";
            }

            // Style Magnetic Guide Lines
            _snapLineV.Stroke = _accentBg;
            _snapLineH.Stroke = _accentBg;

            // Edit banner & status pills
            _editBanner.Visibility = _editMode ? Visibility.Visible : Visibility.Collapsed;
            _editBanner.Background = _panelBg;
            _editBanner.BorderBrush = _accentBg;
            _editBannerText.Foreground = _fgPrimary;
            StylePillButton(_editFlipBtn, false);
            StylePillButton(_editDoneBtn, true);
            ApplyEditBannerPosition();

            Dictionary<string, string> pillCss = (_config.EnableCustomCss && _cssSheet.HasContent)
                ? _cssSheet.GetMergedProperties(".status-pill") : null;
            foreach (Border b in new Border[] { _unlockPill, _toastPill })
            {
                b.Background = _panelBg;
                b.BorderBrush = _hairlineBrush;
                b.BorderThickness = new Thickness(Math.Max(1.0, Math.Min(3.0, borderThick)));
                b.Effect = null;
                if (pillCss != null && pillCss.Count > 0) CustomCssSheet.ApplyToBorder(b, pillCss, false);
            }
            _unlockText.Foreground = _fgPrimary;
            _toastText.Foreground = _fgPrimary;

            // Music widget colors & vector icons (100% crisp in dark mode!)
            _artFrame.Background = _pillBg;
            _artPlaceholder.Fill = _fgSecondary;
            // Keep floating Playlists/Queue flyout nearly opaque so underlying widgets don't bleed ghost text through it!
            _drawerFlyout.Background = MakeFlyoutBackingBrush(_panelBg);
            _drawerFlyout.BorderBrush = _hairlineBrush;
            _drawerFlyout.BorderThickness = new Thickness(borderThick);
            _drawerFlyout.CornerRadius = new CornerRadius(cardRadius);
            _drawerFlyout.Padding = defaultPadding;
            _drawerFlyout.Effect = null;
            if (_config.EnableCustomCss && _cssSheet.HasContent)
            {
                CustomCssSheet.ApplyToBorder(_drawerFlyout, _cssSheet.GetMergedProperties(".card", ".panel-card", ".flyout"), false);
                _drawerFlyout.Effect = null;
                if (!_cssSheet.GetMergedProperties(".flyout").ContainsKey("background") &&
                    !_cssSheet.GetMergedProperties(".flyout").ContainsKey("background-color"))
                {
                    _drawerFlyout.Background = MakeFlyoutBackingBrush(_drawerFlyout.Background);
                }
            }

            _flyoutTitleText.Foreground = _fgPrimary;
            _titleText.Foreground = _fgPrimary;
            _titleText.FontFamily = rootFont;
            _artistText.Foreground = _fgSecondary;
            _artistText.FontFamily = rootFont;
            _timeCurText.Foreground = _fgSecondary;
            _timeTotText.Foreground = _fgSecondary;
            _tracksTitleText.Foreground = _fgPrimary;
            _emptyHint.Foreground = _fgSecondary;

            _icoLike.Fill = _lastState.IsLiked ? _accentBg : _fgPrimary;
            _icoPrev.Fill = _fgPrimary;
            _icoNext.Fill = _fgPrimary;
            _icoMute.Fill = _fgPrimary;
            _icoSettings.Fill = _fgPrimary;
            _icoRefresh.Fill = _fgPrimary;
            _icoCloseDrawer.Fill = _fgPrimary;

            _btnPlayPause.Background = _accentBg;
            _icoPlayPause.Fill = _accentFg;

            ApplyMinimalButtonHover(_btnLike, _hoverBg);
            ApplyMinimalButtonHover(_btnPrev, _hoverBg);
            ApplyMinimalButtonHover(_btnNext, _hoverBg);
            ApplyMinimalButtonHover(_btnMute, _hoverBg);
            ApplyMinimalButtonHover(_btnSettings, _hoverBg);
            ApplyMinimalButtonHover(_btnRefresh, _hoverBg);
            ApplyMinimalButtonHover(_btnCloseDrawer, _hoverBg);

            StylePillButton(_btnBackPlaylists, false);
            StylePillButton(_btnPlayCurrentPl, true);
            StylePillButton(_btnShuffleCurrentPl, false);

            ApplyMinimalSliderTemplate(_progressSlider, _trackBg, _accentBg, _accentBg, 10);
            ApplyMinimalSliderTemplate(_volumeSlider, _trackBg, _accentBg, _accentBg, 9);
            ApplyMinimalScrollViewerStyle(_listScroll, _scrollThumbBg);
            ApplyMinimalScrollViewerStyle(_haScroll, _scrollThumbBg);

            _artFrame.Visibility = _config.ShowAlbumArt ? Visibility.Visible : Visibility.Collapsed;

            // Other widget colors & reset default fonts/weights before applying theme/CSS text rules
            _titleText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;
            _artistText.FontWeight = _overrideFontWeight ?? FontWeights.Normal;
            _timeCurText.FontWeight = _overrideFontWeight ?? FontWeights.Normal;
            _timeTotText.FontWeight = _overrideFontWeight ?? FontWeights.Normal;
            _lblPlaylists.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;
            _lblQueue.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;
            _flyoutTitleText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;
            _tracksTitleText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;

            _clockTimeText.Foreground = _fgPrimary;
            _clockTimeText.FontFamily = rootFont;
            _clockTimeText.FontSize = 34;
            _clockTimeText.FontWeight = _overrideFontWeight ?? FontWeights.Light;

            _clockDateText.Foreground = _fgSecondary;
            _clockDateText.FontFamily = rootFont;
            _clockDateText.FontSize = 11.5;
            _clockDateText.FontWeight = _overrideFontWeight ?? FontWeights.Medium;

            _netDlText.Foreground = _fgPrimary;
            _netDlText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;
            _netUlText.Foreground = _fgSecondary;
            _netUlText.FontWeight = _overrideFontWeight ?? FontWeights.Medium;
            _uptimeText.Foreground = _fgPrimary;
            _uptimeText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;

            _noteTitleText.Foreground = _accentBg;
            _noteTitleText.FontFamily = rootFont;
            _noteTitleText.FontSize = 11;
            _noteTitleText.FontWeight = _overrideFontWeight ?? FontWeights.Bold;

            _noteBodyText.Foreground = _fgPrimary;
            _noteBodyText.FontFamily = rootFont;
            _noteBodyText.FontSize = 13;
            _noteBodyText.FontWeight = _overrideFontWeight ?? FontWeights.Normal;

            _unlockText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;
            _toastText.FontWeight = _overrideFontWeight ?? FontWeights.SemiBold;

            UpdateSubLabels(_widgetCards["Network"]);
            UpdateSubLabels(_widgetCards["Storage"]);
            UpdateSubLabels(_widgetCards["HomeAssistant"]);

            // Per-element Custom CSS Typography overrides
            if (_config.EnableCustomCss && _cssSheet.HasContent)
            {
                CustomCssSheet.ApplyToTextBlock(_clockTimeText, _cssSheet.GetMergedProperties(".clock-time"));
                CustomCssSheet.ApplyToTextBlock(_clockDateText, _cssSheet.GetMergedProperties(".clock-date"));
                CustomCssSheet.ApplyToTextBlock(_titleText, _cssSheet.GetMergedProperties(".music-title"));
                CustomCssSheet.ApplyToTextBlock(_artistText, _cssSheet.GetMergedProperties(".music-artist"));
                CustomCssSheet.ApplyToTextBlock(_noteTitleText, _cssSheet.GetMergedProperties(".note-title"));
                CustomCssSheet.ApplyToTextBlock(_noteBodyText, _cssSheet.GetMergedProperties(".note-body"));
            }

            RebuildVizBars();

            // Arrange Music interior (horizontal bar when wide & short, vertical card otherwise)
            WidgetItemConfig musicCfg = _config.GetWidget("Music");
            bool musicHoriz = (musicCfg != null && musicCfg.Width >= 460 && musicCfg.Height <= 145);
            RebuildPlayerInterior(musicHoriz);

            // Re-apply music typography CSS after RebuildPlayerInterior sets default sizes
            if (_config.EnableCustomCss && _cssSheet.HasContent)
            {
                CustomCssSheet.ApplyToTextBlock(_titleText, _cssSheet.GetMergedProperties(".music-title"));
                CustomCssSheet.ApplyToTextBlock(_artistText, _cssSheet.GetMergedProperties(".music-artist"));
            }

            // Music internal content (Player only — drawer floats cleanly beside it!)
            DetachFromParent(_playerContainer);
            _musicContent.Children.Clear();
            _musicContent.RowDefinitions.Clear();
            _musicContent.Children.Add(_playerContainer);

            // Place all enabled widgets into Free Canvas
            PlaceWidgets();
            ApplyDrawerVisibility();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { ResetTitleMarquee(false); }));
        }

        private static string GetCssWidgetSlug(string widgetId)
        {
            if (string.Equals(widgetId, "HomeAssistant", StringComparison.OrdinalIgnoreCase)) return "ha";
            if (string.Equals(widgetId, "CustomNote", StringComparison.OrdinalIgnoreCase)) return "note";
            return (widgetId ?? "").ToLowerInvariant();
        }

        private void RefreshLocalizedLabels()
        {
            if (_editBannerText != null) _editBannerText.Text = Loc.T("ov.edit_banner");
            if (_editFlipBtn != null) _editFlipBtn.ToolTip = Loc.T("ov.edit_flip_tip");
            if (_editDoneBtn != null) _editDoneBtn.Content = Loc.T("app.done");
            if (_btnSettings != null) _btnSettings.ToolTip = Loc.T("ov.settings_tip");
            if (_btnLike != null) _btnLike.ToolTip = Loc.T("ov.like_tip");
            if (_lblPlaylists != null) _lblPlaylists.Text = Loc.T("ov.playlists");
            if (_lblQueue != null) _lblQueue.Text = Loc.T("ov.queue");
            if (_btnRefresh != null) _btnRefresh.ToolTip = Loc.T("ov.refresh_tip");
            if (_btnCloseDrawer != null) _btnCloseDrawer.ToolTip = Loc.T("app.close");
            if (_btnBackPlaylists != null) _btnBackPlaylists.Content = Loc.T("ov.back");
            if (_btnPlayCurrentPl != null) _btnPlayCurrentPl.Content = Loc.T("ov.play");
            if (_btnShuffleCurrentPl != null) _btnShuffleCurrentPl.Content = Loc.T("ov.shuffle");
            if (_emptyHint != null) _emptyHint.Text = Loc.T("ov.playlists_empty");
            if (_netHeaderLabel != null) _netHeaderLabel.Text = Loc.T("ov.net_header");
            if (_storageHeaderLabel != null) _storageHeaderLabel.Text = Loc.T("ov.storage_header");

            if (_lastState != null && !_lastState.Connected && _titleText != null)
            {
                _titleText.Text = Loc.T("ov.wait_chrome");
                _artistText.Text = Loc.T("ov.open_ytm");
            }
        }

        private static FontWeight? ParseOptionalFontWeight(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string s = name.Trim().ToLowerInvariant();
            if (s == "default") return null;
            if (s == "thin" || s == "100" || s == "200") return FontWeights.Thin;
            if (s == "light" || s == "300") return FontWeights.Light;
            if (s == "normal" || s == "regular" || s == "400") return FontWeights.Normal;
            if (s == "medium" || s == "500") return FontWeights.Medium;
            if (s == "semibold" || s == "600") return FontWeights.SemiBold;
            if (s == "bold" || s == "700") return FontWeights.Bold;
            if (s == "extrabold" || s == "800") return FontWeights.ExtraBold;
            if (s == "black" || s == "900") return FontWeights.Black;
            return null;
        }

        private void UpdateSubLabels(DependencyObject root)
        {
            if (root == null) return;
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                TextBlock tb = child as TextBlock;
                if (tb != null && (tb.Tag as string) == "sub")
                {
                    tb.Foreground = _fgSecondary;
                    tb.FontWeight = _overrideFontWeight ?? FontWeights.Bold;
                }
                DependencyObject dep = child as DependencyObject;
                if (dep != null) UpdateSubLabels(dep);
            }
        }

        private static void ApplyPerimeterGlow(Border glow, Border card, DropShadowEffect shadow)
        {
            if (glow == null || card == null) return;
            if (shadow == null || shadow.BlurRadius <= 0 || shadow.Opacity <= 0.01)
            {
                glow.Effect = null;
                glow.Visibility = Visibility.Collapsed;
                return;
            }
            Thickness p = card.Padding;
            Thickness bt = card.BorderThickness;
            glow.Margin = new Thickness(-(p.Left + bt.Left), -(p.Top + bt.Top), -(p.Right + bt.Right), -(p.Bottom + bt.Bottom));
            glow.CornerRadius = card.CornerRadius;
            glow.BorderThickness = new Thickness(Math.Max(1.5, Math.Max(bt.Left, bt.Top)));
            glow.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Math.Min(1.0, shadow.Opacity) * 255), shadow.Color.R, shadow.Color.G, shadow.Color.B));
            glow.Effect = shadow;
            glow.Visibility = Visibility.Visible;
        }

        private static Brush MakeFlyoutBackingBrush(Brush src)
        {
            SolidColorBrush scb = src as SolidColorBrush;
            if (scb != null)
            {
                byte a = Math.Max((byte)244, scb.Color.A);
                return new SolidColorBrush(Color.FromArgb(a, scb.Color.R, scb.Color.G, scb.Color.B));
            }
            LinearGradientBrush lgb = src as LinearGradientBrush;
            if (lgb != null)
            {
                LinearGradientBrush copy = lgb.Clone();
                foreach (GradientStop gs in copy.GradientStops)
                {
                    if (gs.Color.A < 244) gs.Color = Color.FromArgb(244, gs.Color.R, gs.Color.G, gs.Color.B);
                }
                return copy;
            }
            return src;
        }

        private void PlaceWidgets()
        {
            foreach (Border c in _widgetCards.Values) DetachFromParent(c);
            _widgetCanvas.Children.Clear();
            HideSnapGuides();

            double cw = CanvasWidth;
            double ch = CanvasHeight;

            foreach (WidgetItemConfig wc in _config.Widgets)
            {
                if (!wc.Enabled) continue;
                Border card;
                if (!_widgetCards.TryGetValue(wc.Id, out card)) continue;

                double minH = 52;
                double w = Math.Max(130, Math.Min(cw, wc.Width));
                double h = Math.Max(minH, Math.Min(ch, wc.Height));

                // Guarantee Music card always has enough height to show Playlisty & Fronta buttons without forcing dead space!
                if (wc.Id == "Music")
                {
                    bool horiz = (w >= 460 && h <= 145);
                    minH = horiz ? 96 : 138;
                    if (h < minH) h = minH;
                }

                double x = Math.Max(0, wc.X);
                double y = Math.Max(0, wc.Y);

                // Avoid shoving bottom widgets UP on top of widgets above them when UiScale is high (e.g. 1.5x):
                // first trim height cleanly to remaining viewport space before shifting X/Y!
                if (x + w > cw)
                {
                    if (cw - x >= 150) w = cw - x - 4;
                    else x = Math.Max(0, cw - w);
                }
                if (y + h > ch)
                {
                    if (ch - y >= Math.Max(minH, 72)) h = ch - y - 4;
                    else y = Math.Max(0, ch - h);
                }

                card.Width = Math.Round(w);
                card.Height = Math.Round(h);
                card.HorizontalAlignment = HorizontalAlignment.Left;
                card.VerticalAlignment = VerticalAlignment.Top;
                card.Margin = new Thickness(0);

                Canvas.SetLeft(card, Math.Round(x));
                Canvas.SetTop(card, Math.Round(y));
                _widgetCanvas.Children.Add(card);
            }
        }

        private void ApplyDrawerVisibility()
        {
            bool musicEnabled = (_config != null && _config.IsWidgetEnabled("Music"));
            bool visible = musicEnabled && _drawerOpen;
            _drawerFlyout.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

            bool plActive = visible && (_activeTab == "playlists" || _activeTab == "tracks");
            bool qActive = visible && _activeTab == "queue";

            StyleIconPillButton(_tabPlaylists, _icoPlaylists, _lblPlaylists, plActive);
            StyleIconPillButton(_tabQueue, _icoQueue, _lblQueue, qActive);

            if (visible)
            {
                // Position after layout pass so ActualWidth/ActualHeight of Music card are fresh
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PositionFlyoutBesideMusic));
            }
        }

        private void PositionFlyoutBesideMusic()
        {
            if (!_drawerOpen || _drawerFlyout.Visibility != Visibility.Visible) return;
            Border musicCard;
            if (!_widgetCards.TryGetValue("Music", out musicCard) || !musicCard.IsLoaded) return;

            double canvasW = _scaledLayer.ActualWidth;
            double canvasH = _scaledLayer.ActualHeight;
            if (canvasW <= 10 || canvasH <= 10) return;

            Point mPos = musicCard.TranslatePoint(new Point(0, 0), _scaledLayer);
            double mW = musicCard.ActualWidth;
            double mH = musicCard.ActualHeight;
            double gap = 10.0;

            double flyW = Math.Max(240.0, Math.Min(320.0, canvasW * 0.32));
            double maxH = Math.Max(220.0, Math.Min(420.0, canvasH - 28.0));
            _drawerFlyout.Width = flyW;
            _drawerFlyout.MaxHeight = maxH;

            double fx;
            double fy;

            bool wideBar = (mW >= canvasW * 0.55);
            bool atBottom = (mPos.Y + mH / 2.0) > (canvasH * 0.62);

            if (wideBar)
            {
                fx = mPos.X + (mW - flyW) / 2.0;
                if (atBottom)
                {
                    _drawerFlyout.Measure(new Size(flyW, maxH));
                    double estH = Math.Min(maxH, Math.Max(200.0, _drawerFlyout.DesiredSize.Height));
                    fy = mPos.Y - estH - gap;
                }
                else
                {
                    fy = mPos.Y + mH + gap;
                }
            }
            else
            {
                bool onLeftHalf = (mPos.X + mW / 2.0) < (canvasW / 2.0);
                fx = onLeftHalf ? (mPos.X + mW + gap) : (mPos.X - flyW - gap);
                if (atBottom)
                {
                    _drawerFlyout.Measure(new Size(flyW, maxH));
                    double estH = Math.Min(maxH, Math.Max(220.0, _drawerFlyout.DesiredSize.Height));
                    fy = mPos.Y + mH - estH;
                }
                else
                {
                    fy = mPos.Y;
                }
            }

            // Clamp safely inside visible Snowblind area
            if (fx + flyW > canvasW) fx = Math.Max(0, canvasW - flyW);
            if (fx < 0) fx = 0;
            if (fy + maxH > canvasH) fy = Math.Max(0, canvasH - maxH);
            if (fy < 0) fy = 0;

            Canvas.SetLeft(_drawerFlyout, fx);
            Canvas.SetTop(_drawerFlyout, fy);
        }

        // --- WIDGET RENDERERS ---

        private void RenderHardwareMetrics()
        {
            if (_hwPanel == null || _config == null) return;
            _hwPanel.Children.Clear();

            HardwareSnapshot hw = _lastHw ?? new HardwareSnapshot();
            int count = 0;

            if (_config.HwShowCpu)
            {
                string val = hw.HasCpuTemp
                    ? string.Format("{0:0}%  {1:0}°C", hw.CpuUsagePercent, hw.CpuTempC)
                    : string.Format("{0:0}%", hw.CpuUsagePercent);
                _hwPanel.Children.Add(BuildMetricBar("CPU", val, hw.CpuUsagePercent / 100.0));
                count++;
            }
            if (_config.HwShowGpu && hw.HasGpu)
            {
                string val = hw.HasGpuTemp
                    ? string.Format("{0:0}%  {1:0}°C", hw.GpuUsagePercent, hw.GpuTempC)
                    : string.Format("{0:0}%", hw.GpuUsagePercent);
                _hwPanel.Children.Add(BuildMetricBar("GPU", val, hw.GpuUsagePercent / 100.0));
                count++;
            }
            if (_config.HwShowRam && hw.RamTotalGb > 0)
            {
                string val = string.Format("{0:0}%  {1:0.0} GB", hw.RamUsagePercent, hw.RamUsedGb);
                _hwPanel.Children.Add(BuildMetricBar("RAM", val, hw.RamUsagePercent / 100.0));
                count++;
            }
            if (_config.HwShowVram && hw.HasGpu && hw.VramTotalGb > 0)
            {
                string val = string.Format("{0:0.0}/{1:0} GB", hw.VramUsedGb, hw.VramTotalGb);
                _hwPanel.Children.Add(BuildMetricBar("VRAM", val, hw.VramUsedGb / hw.VramTotalGb));
                count++;
            }

            if (count == 0)
            {
                _hwPanel.Children.Add(new TextBlock { Text = Loc.T("ov.loading_hw"), FontSize = 11.5, Foreground = _fgSecondary });
            }
        }

        private void RenderNetworkMetrics()
        {
            if (_netDlText == null || _lastNet == null) return;
            _netDlText.Text = "↓ " + SystemWidgetsMonitor.FormatSpeed(_lastNet.DownloadBytesPerSec);
            _netUlText.Text = "↑ " + SystemWidgetsMonitor.FormatSpeed(_lastNet.UploadBytesPerSec);

            _netSparkGrid.Children.Clear();
            _netSparkGrid.ColumnDefinitions.Clear();

            List<double> hist = _lastNet.DownloadHistory;
            if (hist == null || hist.Count == 0) return;

            double maxVal = 64 * 1024; // 64 KB/s baseline
            foreach (double v in hist) if (v > maxVal) maxVal = v;

            for (int i = 0; i < hist.Count; i++)
            {
                _netSparkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                double h = Math.Max(2.0, (hist[i] / maxVal) * 24.0);
                Border b = new Border
                {
                    Height = h,
                    CornerRadius = new CornerRadius(1.5),
                    Background = _accentBg,
                    Opacity = 0.35 + (0.65 * i / Math.Max(1, hist.Count - 1)),
                    Margin = new Thickness(1, 0, 1, 0),
                    VerticalAlignment = VerticalAlignment.Bottom
                };
                Grid.SetColumn(b, i);
                _netSparkGrid.Children.Add(b);
            }
        }

        private void RenderStorageMetrics()
        {
            if (_drivesPanel == null || _lastStorage == null) return;
            TimeSpan up = _lastStorage.Uptime;
            if (up.Days > 0)
                _uptimeText.Text = string.Format("{0}d {1}h {2}m", up.Days, up.Hours, up.Minutes);
            else
                _uptimeText.Text = string.Format("{0}h {1}m", up.Hours, up.Minutes);

            _drivesPanel.Children.Clear();
            foreach (DriveUsageInfo d in _lastStorage.Drives)
            {
                string val = string.Format("{0:0} / {1:0} GB", d.UsedGb, d.TotalGb);
                _drivesPanel.Children.Add(BuildMetricBar(d.Name, val, d.UsedPercent / 100.0));
            }
            if (_lastStorage.Drives.Count == 0)
            {
                _drivesPanel.Children.Add(new TextBlock { Text = Loc.T("ov.loading_drives"), FontSize = 11.5, Foreground = _fgSecondary });
            }
        }

        private void RenderHomeAssistant()
        {
            if (_haTileGrid == null || _config == null) return;
            _haTileGrid.Children.Clear();

            HaSnapshot snap = _lastHa ?? new HaSnapshot();
            if (!snap.Configured)
            {
                _haStatusDot.Fill = new SolidColorBrush(Color.FromRgb(150, 150, 160));
                _haEmptyText.Text = Loc.T("ov.ha_unconfigured");
                _haEmptyText.Foreground = _fgSecondary;
                _haEmptyText.Visibility = Visibility.Visible;
                return;
            }

            _haStatusDot.Fill = snap.Connected
                ? new SolidColorBrush(Color.FromRgb(45, 205, 110))
                : new SolidColorBrush(Color.FromRgb(235, 85, 85));

            if (!snap.Connected || snap.Entities.Count == 0)
            {
                _haEmptyText.Text = string.IsNullOrEmpty(snap.ErrorMessage) ? Loc.T("ov.ha_empty") : snap.ErrorMessage;
                _haEmptyText.Foreground = _fgSecondary;
                _haEmptyText.Visibility = Visibility.Visible;
                return;
            }

            _haEmptyText.Visibility = Visibility.Collapsed;

            // Adaptive Lovelace Tile Dashboard column count based on widget pixel width!
            WidgetItemConfig haCfg = _config.GetWidget("HomeAssistant");
            int tileCols = _config.HaTileColumns;
            if (tileCols <= 0)
            {
                double hw = haCfg != null ? haCfg.Width : 340;
                tileCols = (hw < 240) ? 1 : (hw < 440 ? 2 : (hw < 640 ? 3 : 4));
            }
            _haTileGrid.Columns = tileCols;

            foreach (HaEntityState ent in snap.Entities)
            {
                HaEntityState item = ent;
                bool clickable = item.IsToggleable || item.IsTriggerable;
                bool active = item.IsOn;

                Border tile = new Border
                {
                    Background = active ? _activeRowBg : _pillBg,
                    BorderBrush = active ? _accentBg : _hairlineBrush,
                    BorderThickness = new Thickness(active ? 1.2 : 0.8),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(9, 8, 9, 8),
                    Margin = new Thickness(3),
                    Cursor = clickable ? Cursors.Hand : Cursors.Arrow
                };

                if (_config.EnableCustomCss && _cssSheet.HasContent)
                {
                    Dictionary<string, string> tileProps = active
                        ? _cssSheet.GetMergedProperties(".ha-tile", ".ha-tile.active")
                        : _cssSheet.GetMergedProperties(".ha-tile");
                    CustomCssSheet.ApplyToBorder(tile, tileProps, false);
                }

                Brush restTileBg = tile.Background;
                if (clickable)
                {
                    tile.MouseEnter += delegate { tile.Background = _hoverBg; };
                    tile.MouseLeave += delegate { tile.Background = restTileBg; };
                    tile.MouseLeftButtonUp += delegate
                    {
                        if (_haClient != null) _haClient.TriggerEntity(item);
                    };
                }

                StackPanel ts = new StackPanel { Orientation = Orientation.Vertical };

                // Top row of tile: domain vector icon + status dot/badge
                DockPanel topRow = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 5) };
                string icoData = GetHaDomainIcon(item);
                Path ico = VectorIcons.Create(icoData, 14, active ? _accentBg : _fgSecondary);
                DockPanel.SetDock(ico, Dock.Left);
                topRow.Children.Add(ico);

                if (clickable)
                {
                    TextBlock stBadge = new TextBlock
                    {
                        Text = item.IsTriggerable ? "▶" : (active ? "ON" : "OFF"),
                        FontSize = 9.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = active ? _accentBg : _fgSecondary,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    DockPanel.SetDock(stBadge, Dock.Right);
                    topRow.Children.Add(stBadge);
                }
                ts.Children.Add(topRow);

                // Value (big readable metric for sensors, or friendly state)
                if (!clickable)
                {
                    ts.Children.Add(new TextBlock
                    {
                        Text = item.DisplayValue,
                        FontSize = 14,
                        FontWeight = _overrideFontWeight ?? FontWeights.Bold,
                        Foreground = active ? _accentBg : _fgPrimary,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }

                // Friendly Name
                ts.Children.Add(new TextBlock
                {
                    Text = item.FriendlyName,
                    FontSize = clickable ? 11.5 : 10.5,
                    FontWeight = _overrideFontWeight ?? (clickable ? FontWeights.SemiBold : FontWeights.Normal),
                    Foreground = clickable ? _fgPrimary : _fgSecondary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, clickable ? 0 : 1, 0, 0)
                });

                tile.Child = ts;
                _haTileGrid.Children.Add(tile);
            }
        }

        private static string GetHaDomainIcon(HaEntityState item)
        {
            if (item == null) return VectorIcons.Home;
            if (item.Domain == "light") return VectorIcons.Bulb;
            if (item.Domain == "switch" || item.Domain == "input_boolean" || item.Domain == "fan") return VectorIcons.Power;
            if (item.Domain == "climate" || (item.Unit != null && item.Unit.Contains("°"))) return VectorIcons.Thermo;
            if (item.Unit != null && (item.Unit.Contains("W") || item.Unit.Contains("kWh") || item.Unit.Contains("V"))) return VectorIcons.Bolt;
            if (item.IsTriggerable) return VectorIcons.Play;
            return VectorIcons.Home;
        }

        private void RenderCustomNote()
        {
            if (_noteTitleText == null || _config == null) return;
            _noteTitleText.Text = _config.CustomNoteTitle ?? "";
            _noteTitleText.Visibility = string.IsNullOrWhiteSpace(_noteTitleText.Text) ? Visibility.Collapsed : Visibility.Visible;
            _noteBodyText.Text = _config.CustomNoteBody ?? "";
        }

        private UIElement BuildMetricBar(string label, string valueText, double ratio)
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, ratio));
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };

            DockPanel row = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 3) };
            TextBlock lbl = new TextBlock { Text = label, FontSize = 10.5, FontWeight = _overrideFontWeight ?? FontWeights.Bold, Foreground = _fgSecondary };
            DockPanel.SetDock(lbl, Dock.Left);
            TextBlock val = new TextBlock { Text = valueText, FontSize = 11.5, FontWeight = _overrideFontWeight ?? FontWeights.SemiBold, Foreground = _fgPrimary };
            DockPanel.SetDock(val, Dock.Right);
            row.Children.Add(lbl);
            row.Children.Add(val);
            sp.Children.Add(row);

            Grid barTrack = new Grid { Height = 3 };
            barTrack.Children.Add(new Border { Background = _trackBg, CornerRadius = new CornerRadius(1.5) });
            Border fill = new Border { Background = _accentBg, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left };
            barTrack.SizeChanged += delegate(object s, SizeChangedEventArgs e)
            {
                fill.Width = Math.Max(2, e.NewSize.Width * clamped);
            };
            barTrack.Children.Add(fill);
            sp.Children.Add(barTrack);

            return sp;
        }

        // --- BUTTONS, SLIDERS, SCROLLBARS ---

        private Button CreateFlatIconButton(UIElement icon, double size)
        {
            Button btn = new Button
            {
                Content = icon,
                Width = size,
                Height = size,
                Cursor = Cursors.Hand,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            ApplyMinimalButtonTemplate(btn, size / 2.0, new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)));
            return btn;
        }

        private void ApplyMinimalButtonHover(Button btn, Brush hoverBrush)
        {
            if (btn == null) return;
            ApplyMinimalButtonTemplate(btn, btn.Width / 2.0, hoverBrush);
        }

        private Button CreateAccentCircleButton(UIElement icon, double size)
        {
            Button btn = new Button
            {
                Content = icon,
                Width = size,
                Height = size,
                Cursor = Cursors.Hand,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0)
            };
            ApplyMinimalButtonTemplate(btn, size / 2.0, null);
            return btn;
        }

        private Button CreatePillButton(string text, double fontSize)
        {
            Button btn = new Button
            {
                Content = text,
                FontSize = fontSize,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 5, 10, 5),
                BorderThickness = new Thickness(0)
            };
            ApplyMinimalButtonTemplate(btn, 8, null);
            return btn;
        }

        private Button CreateIconPillButton(Path icon, TextBlock label)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(icon);
            sp.Children.Add(label);
            Button btn = new Button
            {
                Content = sp,
                Cursor = Cursors.Hand,
                Padding = new Thickness(10, 5, 11, 5),
                BorderThickness = new Thickness(0)
            };
            ApplyMinimalButtonTemplate(btn, 8, null);
            return btn;
        }

        private static void ApplyMinimalButtonTemplate(Button btn, double cornerRadius, Brush flatHoverBrush)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            if (flatHoverBrush != null)
                hover.Setters.Add(new Setter(Border.BackgroundProperty, flatHoverBrush, "bd"));
            else
                hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85));
            tpl.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.65));
            tpl.Triggers.Add(pressed);

            btn.Template = tpl;
        }

        private void StylePillButton(Button btn, bool active)
        {
            if (btn == null) return;
            btn.Background = active ? _accentBg : _pillBg;
            btn.Foreground = active ? _accentFg : _fgPrimary;
        }

        private void StyleIconPillButton(Button btn, Path icon, TextBlock label, bool active)
        {
            if (btn == null) return;
            btn.Background = active ? _accentBg : _pillBg;
            Brush fg = active ? _accentFg : _fgPrimary;
            if (icon != null) icon.Fill = fg;
            if (label != null) label.Foreground = fg;
        }

        private static string ColorToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B);
        }

        private static string BrushToHex(Brush b, string fallback)
        {
            SolidColorBrush scb = b as SolidColorBrush;
            return scb != null ? ColorToHex(scb.Color) : fallback;
        }

        private static void ApplyMinimalSliderTemplate(Slider slider, Brush trackBrush, Brush fillBrush, Brush thumbBrush, double thumbSize)
        {
            string trk = BrushToHex(trackBrush, "#30FFFFFF");
            string fl = BrushToHex(fillBrush, "#FFFFFFFF");
            string th = BrushToHex(thumbBrush, "#FFFFFFFF");
            double h = Math.Max(14.0, thumbSize + 4.0);

            string xaml = string.Format(CultureInfo.InvariantCulture,
@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                   xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                   TargetType='Slider'>
    <Grid Height='{0}' Background='Transparent' VerticalAlignment='Center'>
        <Border Height='3' CornerRadius='1.5' Background='{1}' VerticalAlignment='Center'/>
        <Track x:Name='PART_Track' VerticalAlignment='Center'>
            <Track.DecreaseRepeatButton>
                <RepeatButton Command='Slider.DecreaseLarge'>
                    <RepeatButton.Template>
                        <ControlTemplate TargetType='RepeatButton'>
                            <Border Height='3' CornerRadius='1.5' Background='{2}' VerticalAlignment='Center'/>
                        </ControlTemplate>
                    </RepeatButton.Template>
                </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton>
                <RepeatButton Command='Slider.IncreaseLarge'>
                    <RepeatButton.Template>
                        <ControlTemplate TargetType='RepeatButton'>
                            <Border Height='{0}' Background='Transparent'/>
                        </ControlTemplate>
                    </RepeatButton.Template>
                </RepeatButton>
            </Track.IncreaseRepeatButton>
            <Track.Thumb>
                <Thumb Width='{3}' Height='{3}'>
                    <Thumb.Template>
                        <ControlTemplate TargetType='Thumb'>
                            <Ellipse Fill='{4}'/>
                        </ControlTemplate>
                    </Thumb.Template>
                </Thumb>
            </Track.Thumb>
        </Track>
    </Grid>
</ControlTemplate>", h, trk, fl, thumbSize, th);

            slider.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private static void ApplyMinimalScrollViewerStyle(ScrollViewer sv, Brush thumbBrush)
        {
            string th = BrushToHex(thumbBrush, "#60FFFFFF");
            string xaml = string.Format(
@"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
         xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
         TargetType='ScrollBar'>
    <Setter Property='Width' Value='6'/>
    <Setter Property='MinWidth' Value='6'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
                <Grid Background='Transparent'>
                    <Track x:Name='PART_Track' IsDirectionReversed='True'>
                        <Track.Thumb>
                            <Thumb>
                                <Thumb.Template>
                                    <ControlTemplate TargetType='Thumb'>
                                        <Border CornerRadius='3' Background='{0}' Margin='1,2,0,2'/>
                                    </ControlTemplate>
                                </Thumb.Template>
                            </Thumb>
                        </Track.Thumb>
                    </Track>
                </Grid>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>", th);

            sv.Resources[typeof(ScrollBar)] = (Style)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        // --- PLAYLISTS / TRACKS / QUEUE LISTS ---

        private void RebuildActiveList()
        {
            _listPanel.Children.Clear();
            ApplyDrawerVisibility();

            if (_activeTab == "playlists")
            {
                _flyoutTitleText.Text = string.Format("{0} ({1})", Loc.T("ov.playlists"), _bridge.Playlists.Count);
                _tracksHeaderBar.Visibility = Visibility.Collapsed;
                if (_bridge.Playlists.Count == 0)
                {
                    _listPanel.Children.Add(_emptyHint);
                    return;
                }
                foreach (PlaylistInfo pl in _bridge.Playlists)
                {
                    _listPanel.Children.Add(CreatePlaylistRow(pl));
                }
            }
            else if (_activeTab == "tracks")
            {
                _flyoutTitleText.Text = Loc.T("ov.tracks_header");
                _tracksHeaderBar.Visibility = Visibility.Visible;
                _tracksTitleText.Text = _selectedPlaylist != null ? _selectedPlaylist.Title : Loc.T("ov.tracks_fallback");

                if (_selectedPlaylist == null || _bridge.ActivePlaylistDetailsId != _selectedPlaylist.Id)
                {
                    _listPanel.Children.Add(new TextBlock { Text = Loc.T("ov.loading_tracks"), FontSize = 12, Foreground = _fgSecondary, Margin = new Thickness(4, 10, 4, 6) });
                    return;
                }

                if (_bridge.ActivePlaylistTracks.Count == 0)
                {
                    _listPanel.Children.Add(new TextBlock { Text = Loc.T("ov.tracks_failed"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = _fgSecondary, Margin = new Thickness(4, 10, 4, 6) });
                    return;
                }

                foreach (PlaylistTrackInfo tr in _bridge.ActivePlaylistTracks)
                {
                    _listPanel.Children.Add(CreateTrackRow(tr));
                }
            }
            else if (_activeTab == "queue")
            {
                _flyoutTitleText.Text = string.Format("{0} ({1})", Loc.T("ov.queue"), _bridge.Queue.Count);
                _tracksHeaderBar.Visibility = Visibility.Collapsed;
                if (_bridge.Queue.Count == 0)
                {
                    _listPanel.Children.Add(new TextBlock { Text = Loc.T("ov.queue_empty"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = _fgSecondary, Margin = new Thickness(4, 10, 4, 6) });
                    return;
                }
                foreach (QueueItemInfo q in _bridge.Queue)
                {
                    _listPanel.Children.Add(CreateQueueRow(q));
                }
            }
        }

        private UIElement CreatePlaylistRow(PlaylistInfo pl)
        {
            Border row = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 0, 2), Cursor = Cursors.Hand };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border thumb = CreateMiniThumb(pl.ThumbnailUrl);
            Grid.SetColumn(thumb, 0);
            g.Children.Add(thumb);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 6, 0) };
            texts.Children.Add(new TextBlock { Text = pl.Title, FontSize = 12.5, FontWeight = _overrideFontWeight ?? FontWeights.Medium, Foreground = _fgPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(pl.Subtitle))
            {
                texts.Children.Add(new TextBlock { Text = pl.Subtitle, FontSize = 10.5, FontWeight = _overrideFontWeight ?? FontWeights.Normal, Foreground = _fgSecondary, TextTrimming = TextTrimming.CharacterEllipsis });
            }
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            Path playIcon = VectorIcons.Create(VectorIcons.Play, 12, _fgPrimary);
            Button playBtn = CreateFlatIconButton(playIcon, 28);
            ApplyMinimalButtonHover(playBtn, _activeRowBg);
            playBtn.Opacity = 0.55;
            playBtn.ToolTip = Loc.T("ov.play_pl_tip");
            playBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                e.Handled = true;
                Dictionary<string, object> p = new Dictionary<string, object>();
                p["playlistId"] = pl.Id;
                _bridge.SendCommand("playPlaylist", p);
            };
            Grid.SetColumn(playBtn, 2);
            g.Children.Add(playBtn);

            row.MouseEnter += delegate { row.Background = _hoverBg; playBtn.Opacity = 1.0; playIcon.Fill = _accentBg; };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; playBtn.Opacity = 0.55; playIcon.Fill = _fgPrimary; };

            row.Child = g;
            row.MouseLeftButtonUp += delegate { OpenPlaylistDetails(pl); };
            return row;
        }

        private void OpenPlaylistDetails(PlaylistInfo pl)
        {
            _selectedPlaylist = pl;
            _activeTab = "tracks";
            RebuildActiveList();
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["playlistId"] = pl.Id;
            _bridge.SendCommand("getPlaylistTracks", p);
        }

        private UIElement CreateTrackRow(PlaylistTrackInfo tr)
        {
            Border row = new Border { Background = Brushes.Transparent, CornerRadius = new CornerRadius(7), Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 0, 2), Cursor = Cursors.Hand };
            row.MouseEnter += delegate { row.Background = _hoverBg; };
            row.MouseLeave += delegate { row.Background = Brushes.Transparent; };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border thumb = CreateMiniThumb(tr.ThumbnailUrl);
            Grid.SetColumn(thumb, 0);
            g.Children.Add(thumb);

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
            texts.Children.Add(new TextBlock { Text = tr.Title, FontSize = 12, FontWeight = _overrideFontWeight ?? FontWeights.Medium, Foreground = _fgPrimary, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(tr.Artist))
            {
                texts.Children.Add(new TextBlock { Text = tr.Artist, FontSize = 10.5, FontWeight = _overrideFontWeight ?? FontWeights.Normal, Foreground = _fgSecondary, TextTrimming = TextTrimming.CharacterEllipsis });
            }
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            TextBlock dur = new TextBlock { Text = tr.Duration, FontSize = 10.5, Foreground = _fgSecondary, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dur, 2);
            g.Children.Add(dur);

            row.Child = g;
            row.MouseLeftButtonUp += delegate
            {
                Dictionary<string, object> p = new Dictionary<string, object>();
                p["videoId"] = tr.VideoId;
                p["playlistId"] = tr.PlaylistId;
                _bridge.SendCommand("playTrack", p);
            };
            return row;
        }

        private UIElement CreateQueueRow(QueueItemInfo q)
        {
            Border row = new Border
            {
                Background = q.IsPlaying ? _activeRowBg : Brushes.Transparent,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand
            };

            if (!q.IsPlaying)
            {
                row.MouseEnter += delegate { row.Background = _hoverBg; };
                row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
            }

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (q.IsPlaying)
            {
                Path pIco = VectorIcons.Create(VectorIcons.Play, 10, _accentBg);
                pIco.Margin = new Thickness(0, 0, 7, 0);
                Grid.SetColumn(pIco, 0);
                g.Children.Add(pIco);
            }

            StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            texts.Children.Add(new TextBlock
            {
                Text = q.Title,
                FontSize = 12,
                FontWeight = _overrideFontWeight ?? (q.IsPlaying ? FontWeights.Bold : FontWeights.Medium),
                Foreground = q.IsPlaying ? _accentBg : _fgPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrEmpty(q.Artist))
            {
                texts.Children.Add(new TextBlock { Text = q.Artist, FontSize = 10.5, FontWeight = _overrideFontWeight ?? FontWeights.Normal, Foreground = _fgSecondary, TextTrimming = TextTrimming.CharacterEllipsis });
            }
            Grid.SetColumn(texts, 1);
            g.Children.Add(texts);

            TextBlock dur = new TextBlock { Text = q.Duration, FontSize = 10.5, Foreground = _fgSecondary, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dur, 2);
            g.Children.Add(dur);

            row.Child = g;
            row.MouseLeftButtonUp += delegate
            {
                Dictionary<string, object> p = new Dictionary<string, object>();
                p["index"] = q.Index;
                _bridge.SendCommand("playQueueIndex", p);
            };
            return row;
        }

        private Border CreateMiniThumb(string url)
        {
            Border b = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(6), Background = _pillBg, ClipToBounds = true };
            Grid g = new Grid();
            g.Children.Add(VectorIcons.Create(VectorIcons.MusicNote, 14, _fgSecondary));
            if (!string.IsNullOrEmpty(url))
            {
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(url, UriKind.Absolute);
                    bmp.DecodePixelWidth = 64;
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    g.Children.Add(new Image { Source = bmp, Stretch = Stretch.UniformToFill });
                }
                catch { }
            }
            b.Child = g;
            return b;
        }

        private static string FormatTime(double sec)
        {
            if (double.IsNaN(sec) || double.IsInfinity(sec) || sec < 0) sec = 0;
            TimeSpan ts = TimeSpan.FromSeconds(sec);
            if (ts.TotalHours >= 1) return string.Format("{0}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            return string.Format("{0}:{1:D2}", ts.Minutes, ts.Seconds);
        }
    }
}
