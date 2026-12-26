using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SnowblindMusic
{
    public class SettingsWindow : Window
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly AppConfig _config;
        private readonly WebSocketBridge _bridge;
        private readonly WindowBlocker _blocker;
        private readonly OverlayWindow _overlay;
        private readonly Action _onConfigChanged;
        private readonly string _baseDir;
        private readonly string _themesDir;
        private readonly string _extensionDir;

        // Snapshot JSON for clean Cancel revert (changes only apply on OK / Apply!)
        private string _savedSnapshotJson;
        private bool _closingViaAction = false;
        private bool _isDirty = false;
        private string _editingThemeId = "DarkGlass";

        // Clean Native Neutral Dark Palette
        private static readonly Brush BgWindow = new SolidColorBrush(Color.FromRgb(18, 18, 21));
        private static readonly Brush BgRail = new SolidColorBrush(Color.FromRgb(23, 23, 27));
        private static readonly Brush BgFooter = new SolidColorBrush(Color.FromRgb(22, 22, 26));
        private static readonly Brush BgGroup = new SolidColorBrush(Color.FromRgb(28, 28, 33));
        private static readonly Brush BgControl = new SolidColorBrush(Color.FromRgb(38, 38, 44));
        private static readonly Brush BgHover = new SolidColorBrush(Color.FromRgb(46, 46, 54));
        private static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(44, 44, 52));
        private static readonly Brush TextMain = new SolidColorBrush(Color.FromRgb(238, 238, 242));
        private static readonly Brush TextMuted = new SolidColorBrush(Color.FromRgb(144, 144, 156));
        private static readonly Brush PrimaryBtnBg = new SolidColorBrush(Color.FromRgb(238, 238, 242));
        private static readonly Brush PrimaryBtnFg = new SolidColorBrush(Color.FromRgb(18, 18, 21));
        private static readonly Brush StatusGreen = new SolidColorBrush(Color.FromRgb(64, 192, 114));
        private static readonly Brush StatusAmber = new SolidColorBrush(Color.FromRgb(224, 162, 54));
        private static readonly Brush StatusRed = new SolidColorBrush(Color.FromRgb(220, 82, 82));

        // Navigation & Footer
        private readonly Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Border> _navIndicators = new Dictionary<string, Border>();
        private readonly Dictionary<string, System.Windows.Shapes.Path> _navIcons = new Dictionary<string, System.Windows.Shapes.Path>();
        private readonly Dictionary<string, UIElement> _pages = new Dictionary<string, UIElement>();
        private ContentPresenter _pageHost;
        private string _currentPageKey = "appearance";
        private TextBlock _lblFooterStatus;
        private Button _btnFooterApply;

        // General Page & Custom Preset Manager
        private ComboBox _cbLanguage;
        private TextBox _txtPresetName;
        private ComboBox _cbUserPresets;
        private TextBlock _lblPresetStatus;
        private CheckBox _chkOverlayVisible;
        private CheckBox _chkShowArt;
        private CheckBox _chkSidebarPlaylists;
        private CheckBox _chkAlwaysOnTop;
        private CheckBox _chkCoverTaskbar;
        private CheckBox _chkNoActivate;
        private CheckBox _chkStartup;
        private Slider _slScale;
        private TextBlock _lblScale;
        private Slider _slOverlayOpacity;
        private TextBlock _lblOverlayOpacity;

        // Theme & Borders Page
        private readonly Dictionary<string, Border> _themeCards = new Dictionary<string, Border>();
        private readonly Dictionary<string, Border> _customThemeCards = new Dictionary<string, Border>();
        private WrapPanel _customThemesWrap;
        private string _selectedCustomThemeName = "";
        private TextBox _txtQuickCustomName;
        private Border _cssOverrideBanner;
        private TextBlock _lblBordersGroupHeader;
        private TextBlock _lblColorsGroupHeader;
        private Border _previewCard;
        private Border _previewAccentPill;
        private TextBlock _previewTitle;
        private TextBlock _previewSub;
        private TextBlock _previewPillTxt;
        private Slider _slBorderWidth;
        private TextBlock _lblBorderWidth;
        private Slider _slBorderOpacity;
        private TextBlock _lblBorderOpacity;
        private TextBox _txtBorderColor;
        private Slider _slThemeRadius;
        private TextBlock _lblThemeRadius;
        private Slider _slThemePadding;
        private TextBlock _lblThemePadding;
        private Slider _slThemeCardOpacity;
        private TextBlock _lblThemeCardOpacity;
        private TextBox _txtThemeBgColor;
        private TextBox _txtThemeAccentColor;
        private TextBox _txtThemeTextColor;
        private ComboBox _cbThemeTextWeight;
        private CheckBox _chkThemeShadow;
        private Slider _slThemeShadowBlur;
        private TextBlock _lblThemeShadowBlur;

        // Custom CSS Page
        private CheckBox _chkCssEnable;
        private ComboBox _cbCssFile;
        private TextBox _txtCssInline;
        private TextBlock _lblCssStatus;

        // Widgets Page
        private Button _btnToggleEditMode;
        private StackPanel _widgetsListPanel;
        private CheckBox _chkClockSec;
        private CheckBox _chkClockDate;
        private CheckBox _chkHwCpu;
        private CheckBox _chkHwGpu;
        private CheckBox _chkHwRam;
        private CheckBox _chkHwVram;
        private CheckBox _chkVizAutoBars;
        private Slider _slVizBars;
        private TextBlock _lblVizBars;
        private ComboBox _cbVizStyle;
        private CheckBox _chkVizTransparent;
        private CheckBox _chkVizPeakAccent;
        private TextBox _txtVizPeakColor;
        private TextBox _txtNoteTitle;
        private TextBox _txtNoteBody;

        // Home Assistant Page
        private CheckBox _chkHaEnabled;
        private TextBox _txtHaUrl;
        private TextBox _txtHaToken;
        private ComboBox _cbHaCols;
        private TextBlock _lblHaStatus;
        private TextBox _txtHaSearch;
        private StackPanel _haEntitiesPickerPanel;
        private List<HaEntityState> _loadedHaEntities = new List<HaEntityState>();

        // Displays Page
        private ComboBox _cbSnowblind;
        private ComboBox _cbFallback;
        private CheckBox _chkColorEnable;
        private Slider _slBright;
        private TextBlock _lblBright;
        private Slider _slContrast;
        private TextBlock _lblContrast;
        private Slider _slGamma;
        private TextBlock _lblGamma;
        private CheckBox _chkAntiNl;
        private CheckBox _chkAntiNlAuto;
        private Slider _slAntiNlStrength;
        private TextBlock _lblAntiNlStrength;
        private TextBlock _lblNlState;
        private List<MonitorEntry> _monitors = new List<MonitorEntry>();

        // Mouse & Windows Page
        private CheckBox _chkMouseBarrier;
        private ComboBox _cbUnlockKey;
        private CheckBox _chkShowUnlock;
        private CheckBox _chkCursorHighlight;
        private ComboBox _cbCursorStyle;
        private Slider _slCursorSize;
        private TextBlock _lblCursorSize;
        private CheckBox _chkBlockWindows;
        private TextBox _txtWhitelist;
        private ListBox _lstRecentBlocked;
        private TextBlock _lblBlockedStats;

        // Connection & About Page
        private Ellipse _connDot;
        private TextBlock _lblConnStatus;
        private TextBox _txtPort;
        private CheckBox _chkAutoUpdate;
        private TextBlock _lblUpdateStatus;
        private TextBlock _lblReleaseNotes;
        private Button _btnCheckUpdate;
        private Button _btnInstallUpdate;
        private Button _btnOpenRelease;
        private UpdateCheckResult _lastUpdateResult;

        private bool _loading = true;
        private DispatcherTimer _refreshTimer;

        public SettingsWindow(AppConfig config, WebSocketBridge bridge, WindowBlocker blocker, OverlayWindow overlay, string baseDir, string themesDir, string extensionDir, Action onConfigChanged)
        {
            _config = config;
            _bridge = bridge;
            _blocker = blocker;
            _overlay = overlay;
            _baseDir = baseDir ?? "";
            _themesDir = themesDir ?? "";
            _extensionDir = extensionDir ?? "";
            _onConfigChanged = onConfigChanged;

            Loc.Language = _config.Language;
            _editingThemeId = _config.Theme;
            CaptureSnapshot();

            Title = "panelTrigger — " + (Loc.IsEnglish ? "Settings" : "Nastavení");
            Width = 900;
            Height = 670;
            MinWidth = 780;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Background = BgWindow;
            Foreground = TextMain;
            FontFamily = new FontFamily("Segoe UI");

            ImageSource winIco = Program.LoadAppWindowIcon();
            if (winIco != null) Icon = winIco;

            SourceInitialized += delegate { EnableDarkTitleBar(); };
            InstallResources();
            RebuildAllUi();
            PositionOnFallbackMonitor();

            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _refreshTimer.Tick += delegate { RefreshLiveStatus(); };
            _refreshTimer.Start();

            Action onPosSaved = delegate { Dispatcher.BeginInvoke(new Action(RebuildWidgetsManagerList)); };
            if (_overlay != null) _overlay.LayoutPositionsSaved += onPosSaved;

            Closed += delegate
            {
                if (_refreshTimer != null) _refreshTimer.Stop();
                if (_overlay != null) _overlay.LayoutPositionsSaved -= onPosSaved;
                if (!_closingViaAction && _isDirty)
                {
                    // Closing via X without clicking OK/Apply discards unapplied changes
                    RevertToSnapshot(false);
                }
            };
        }

        private void CaptureSnapshot()
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                _savedSnapshotJson = ser.Serialize(_config);
            }
            catch { _savedSnapshotJson = null; }
        }

        private void RevertToSnapshot(bool notifyOverlay)
        {
            if (string.IsNullOrEmpty(_savedSnapshotJson)) return;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                AppConfig old = ser.Deserialize<AppConfig>(_savedSnapshotJson);
                if (old == null) return;
                old.Sanitize();

                // Copy key properties back into shared _config instance
                _config.Language = old.Language;
                _config.SnowblindMonitorDevice = old.SnowblindMonitorDevice;
                _config.FallbackMonitorDevice = old.FallbackMonitorDevice;
                _config.EnableDisplayColor = old.EnableDisplayColor;
                _config.DisplayBrightness = old.DisplayBrightness;
                _config.DisplayContrast = old.DisplayContrast;
                _config.DisplayGamma = old.DisplayGamma;
                _config.EnableAntiNightLight = old.EnableAntiNightLight;
                _config.AntiNightLightAutoOnly = old.AntiNightLightAutoOnly;
                _config.AntiNightLightStrength = old.AntiNightLightStrength;
                _config.EnableWindowBlocker = old.EnableWindowBlocker;
                _config.WhitelistedProcesses = old.WhitelistedProcesses;
                _config.EnableMouseBarrier = old.EnableMouseBarrier;
                _config.MouseUnlockKey = old.MouseUnlockKey;
                _config.ShowUnlockIndicator = old.ShowUnlockIndicator;
                _config.EnableCursorHighlight = old.EnableCursorHighlight;
                _config.CursorHighlightStyle = old.CursorHighlightStyle;
                _config.CursorHighlightSize = old.CursorHighlightSize;
                _config.OverlayVisible = old.OverlayVisible;
                _config.Theme = old.Theme;
                _config.ThemeSettings = old.ThemeSettings;
                _config.EnableCustomCss = old.EnableCustomCss;
                _config.CustomCssFile = old.CustomCssFile;
                _config.CustomCssInline = old.CustomCssInline;
                _config.SidebarAlwaysShowPlaylists = old.SidebarAlwaysShowPlaylists;
                _config.UiScale = old.UiScale;
                _config.OverlayOpacity = old.OverlayOpacity;
                _config.ShowAlbumArt = old.ShowAlbumArt;
                _config.AlwaysOnTop = old.AlwaysOnTop;
                _config.CoverTaskbar = old.CoverTaskbar;
                _config.NoActivateOverlay = old.NoActivateOverlay;
                _config.Widgets = old.Widgets;
                _config.ClockShowSeconds = old.ClockShowSeconds;
                _config.ClockShowDate = old.ClockShowDate;
                _config.HwShowCpu = old.HwShowCpu;
                _config.HwShowGpu = old.HwShowGpu;
                _config.HwShowRam = old.HwShowRam;
                _config.HwShowVram = old.HwShowVram;
                _config.AudioVizAutoBars = old.AudioVizAutoBars;
                _config.AudioVizBars = old.AudioVizBars;
                _config.AudioVizStyle = old.AudioVizStyle;
                _config.AudioVizTransparentBg = old.AudioVizTransparentBg;
                _config.AudioVizPeakAccent = old.AudioVizPeakAccent;
                _config.AudioVizPeakColorHex = old.AudioVizPeakColorHex;
                _config.CustomNoteTitle = old.CustomNoteTitle;
                _config.CustomNoteBody = old.CustomNoteBody;
                _config.HaUrl = old.HaUrl;
                _config.HaToken = old.HaToken;
                _config.HaEntities = old.HaEntities;
                _config.HaTileColumns = old.HaTileColumns;
                _config.WebSocketPort = old.WebSocketPort;
                _config.StartWithWindows = old.StartWithWindows;
                _config.CheckUpdatesOnStartup = old.CheckUpdatesOnStartup;

                Loc.Language = _config.Language;
                if (notifyOverlay && _onConfigChanged != null) _onConfigChanged();
            }
            catch { }
        }

        public void RefreshCssStatusFromOutside()
        {
            UpdateCssStatusLabel();
        }

        public void ShowUpdateNotification(UpdateCheckResult result)
        {
            if (result == null) return;
            _lastUpdateResult = result;
            ApplyUpdateResultToUi(result);
            if (result.UpdateAvailable) SwitchPage("about");
        }

        private void RebuildAllUi()
        {
            _loading = true;
            _navButtons.Clear();
            _navIndicators.Clear();
            _navIcons.Clear();
            _pages.Clear();
            _themeCards.Clear();
            _customThemeCards.Clear();

            Title = "panelTrigger — " + (Loc.IsEnglish ? "Settings" : "Nastavení");
            BuildUi();
            LoadValues();
            SwitchPage(_currentPageKey);
        }

        private void EnableDarkTitleBar()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int dark = 1;
                DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            }
            catch { }
        }

        private void InstallResources()
        {
            Resources[typeof(ScrollBar)] = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ScrollBar'>
    <Setter Property='Width' Value='6'/>
    <Setter Property='MinWidth' Value='6'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
                <Track x:Name='PART_Track' IsDirectionReversed='True'>
                    <Track.Thumb>
                        <Thumb>
                            <Thumb.Template>
                                <ControlTemplate TargetType='Thumb'>
                                    <Border CornerRadius='3' Background='#38FFFFFF' Margin='1,2,0,2'/>
                                </ControlTemplate>
                            </Thumb.Template>
                        </Thumb>
                    </Track.Thumb>
                </Track>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>");

            Resources[typeof(CheckBox)] = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='CheckBox'>
    <Setter Property='Foreground' Value='#EEEEF2'/>
    <Setter Property='FontSize' Value='12.5'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='CheckBox'>
                <Grid Background='Transparent'>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width='Auto'/>
                        <ColumnDefinition Width='*'/>
                    </Grid.ColumnDefinitions>
                    <Border x:Name='Track' Width='34' Height='18' CornerRadius='9' Background='#2E2E36' BorderBrush='#44444F' BorderThickness='1' VerticalAlignment='Center'>
                        <Ellipse x:Name='Knob' Width='12' Height='12' Fill='#A4A4B2' HorizontalAlignment='Left' Margin='2,0,0,0'/>
                    </Border>
                    <ContentPresenter x:Name='Cp' Grid.Column='1' Margin='9,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='True'/>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property='Content' Value='{x:Null}'>
                        <Setter TargetName='Cp' Property='Margin' Value='0'/>
                    </Trigger>
                    <Trigger Property='IsChecked' Value='True'>
                        <Setter TargetName='Track' Property='Background' Value='#E8E8EE'/>
                        <Setter TargetName='Track' Property='BorderBrush' Value='#E8E8EE'/>
                        <Setter TargetName='Knob' Property='Fill' Value='#141418'/>
                        <Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/>
                        <Setter TargetName='Knob' Property='Margin' Value='0,0,2,0'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>");

            Resources[typeof(Slider)] = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='Slider'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='IsMoveToPointEnabled' Value='True'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='Slider'>
                <Grid Height='18' Background='Transparent' VerticalAlignment='Center'>
                    <Border Height='3' CornerRadius='1.5' Background='#34343E' VerticalAlignment='Center'/>
                    <Track x:Name='PART_Track' VerticalAlignment='Center'>
                        <Track.DecreaseRepeatButton>
                            <RepeatButton Command='Slider.DecreaseLarge'>
                                <RepeatButton.Template>
                                    <ControlTemplate TargetType='RepeatButton'>
                                        <Border Height='3' CornerRadius='1.5' Background='#D8D8E2' VerticalAlignment='Center'/>
                                    </ControlTemplate>
                                </RepeatButton.Template>
                            </RepeatButton>
                        </Track.DecreaseRepeatButton>
                        <Track.IncreaseRepeatButton>
                            <RepeatButton Command='Slider.IncreaseLarge'>
                                <RepeatButton.Template>
                                    <ControlTemplate TargetType='RepeatButton'>
                                        <Border Height='18' Background='Transparent'/>
                                    </ControlTemplate>
                                </RepeatButton.Template>
                            </RepeatButton>
                        </Track.IncreaseRepeatButton>
                        <Track.Thumb>
                            <Thumb Width='12' Height='12'>
                                <Thumb.Template>
                                    <ControlTemplate TargetType='Thumb'>
                                        <Ellipse Fill='#F4F4F8' Stroke='#141418' StrokeThickness='1.5'/>
                                    </ControlTemplate>
                                </Thumb.Template>
                            </Thumb>
                        </Track.Thumb>
                    </Track>
                </Grid>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>");

            Resources[typeof(ComboBox)] = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ComboBox'>
    <Setter Property='Foreground' Value='#EEEEF2'/>
    <Setter Property='Background' Value='#26262C'/>
    <Setter Property='BorderBrush' Value='#3A3A44'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='FontSize' Value='12'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ComboBox'>
                <Grid>
                    <ToggleButton Focusable='False'
                                  IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'
                                  ClickMode='Press'>
                        <ToggleButton.Template>
                            <ControlTemplate TargetType='ToggleButton'>
                                <Border Background='#26262C' BorderBrush='#3A3A44' BorderThickness='1' CornerRadius='5'>
                                    <Path Data='M7,10L12,15L17,10Z' Fill='#90909C' Width='10' Height='10' Stretch='Uniform'
                                          HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,7,0'/>
                                </Border>
                            </ControlTemplate>
                        </ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}'
                                      ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'
                                      Margin='9,5,24,5' VerticalAlignment='Center' HorizontalAlignment='Left'/>
                    <Popup Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
                        <Border Background='#222228' BorderBrush='#444450' BorderThickness='1' CornerRadius='6' Margin='0,2,0,0' MinWidth='{TemplateBinding ActualWidth}'>
                            <ScrollViewer MaxHeight='220'>
                                <ItemsPresenter/>
                            </ScrollViewer>
                        </Border>
                    </Popup>
                </Grid>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>");

            Resources[typeof(ComboBoxItem)] = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='#EEEEF2'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Padding' Value='9,6,9,6'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
        <Setter.Value>
            <ControlTemplate TargetType='ComboBoxItem'>
                <Border x:Name='bd' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' CornerRadius='4' Margin='2,1,2,1'>
                    <ContentPresenter/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsHighlighted' Value='True'>
                        <Setter TargetName='bd' Property='Background' Value='#32323C'/>
                    </Trigger>
                    <Trigger Property='IsSelected' Value='True'>
                        <Setter TargetName='bd' Property='Background' Value='#3E3E4A'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>");
        }

        private void PositionOnFallbackMonitor()
        {
            MonitorEntry snow = MonitorHelper.ResolveSnowblindMonitor(_config);
            MonitorEntry fb = MonitorHelper.ResolveFallbackMonitor(_config, snow);
            if (fb != null)
            {
                double scale = fb.DpiScale > 0 ? fb.DpiScale : 1.0;
                double w = fb.WorkArea.Width / scale;
                double h = fb.WorkArea.Height / scale;
                Left = (fb.WorkArea.Left / scale) + Math.Max(20, (w - Width) / 2.0);
                Top = (fb.WorkArea.Top / scale) + Math.Max(20, (h - Height) / 2.0);
            }
        }

        private void BuildUi()
        {
            DockPanel outer = new DockPanel { LastChildFill = true };

            // === BOTTOM DIALOG ACTION BAR (OK / Apply / Cancel) ===
            Border footerBar = new Border
            {
                Background = BgFooter,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 10, 18, 10)
            };
            DockPanel.SetDock(footerBar, Dock.Bottom);

            DockPanel footerDp = new DockPanel { LastChildFill = true };
            StackPanel actionBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(actionBtns, Dock.Right);

            Button btnOk = MakeButton(Loc.T("app.ok"), true);
            btnOk.MinWidth = 84;
            btnOk.Margin = new Thickness(0, 0, 8, 0);
            btnOk.Click += delegate
            {
                _closingViaAction = true;
                ApplyAndCommit(false);
                Close();
            };

            _btnFooterApply = MakeButton(Loc.T("app.apply"), false);
            _btnFooterApply.MinWidth = 84;
            _btnFooterApply.Margin = new Thickness(0, 0, 8, 0);
            _btnFooterApply.IsEnabled = false;
            _btnFooterApply.Opacity = 0.55;
            _btnFooterApply.Click += delegate
            {
                ApplyAndCommit(true);
            };

            Button btnCancel = MakeButton(Loc.T("app.cancel"), false);
            btnCancel.MinWidth = 80;
            btnCancel.Click += delegate
            {
                _closingViaAction = true;
                if (_isDirty) RevertToSnapshot(false);
                Close();
            };

            actionBtns.Children.Add(btnOk);
            actionBtns.Children.Add(_btnFooterApply);
            actionBtns.Children.Add(btnCancel);
            footerDp.Children.Add(actionBtns);

            _lblFooterStatus = new TextBlock
            {
                Text = "panelTrigger v" + UpdateManager.CurrentVersion + "  •  by " + UpdateManager.Author,
                FontSize = 11.5,
                Foreground = TextMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerDp.Children.Add(_lblFooterStatus);
            footerBar.Child = footerDp;
            outer.Children.Add(footerBar);

            // === MAIN BODY: LEFT SIDEBAR + RIGHT CONTENT ===
            Grid mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left Sidebar Rail
            Border rail = new Border
            {
                Background = BgRail,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(10, 16, 10, 12)
            };
            Grid.SetColumn(rail, 0);

            StackPanel railStack = new StackPanel();

            // Clean Brand Header with App Icon
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 6, 16), VerticalAlignment = VerticalAlignment.Center };
            ImageSource icoSrc = Icon ?? Program.LoadAppWindowIcon();
            if (icoSrc != null)
            {
                brandRow.Children.Add(new Image
                {
                    Source = icoSrc,
                    Width = 24,
                    Height = 24,
                    Margin = new Thickness(0, 0, 9, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
            StackPanel brandTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandTxt.Children.Add(new TextBlock { Text = "panelTrigger", FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = TextMain });
            brandTxt.Children.Add(new TextBlock { Text = "by " + UpdateManager.Author, FontSize = 10.5, Foreground = TextMuted });
            brandRow.Children.Add(brandTxt);
            railStack.Children.Add(brandRow);

            // Clean 8-tab navigation with monochrome vector icons
            AddNavItem(railStack, "general", Loc.T("nav.general"), VectorIcons.NavGeneral);
            AddNavItem(railStack, "appearance", Loc.T("nav.appearance"), VectorIcons.NavTheme);
            AddNavItem(railStack, "css", Loc.T("nav.css"), VectorIcons.NavCode);
            AddNavItem(railStack, "grid", Loc.T("nav.widgets"), VectorIcons.NavWidgets);
            AddNavItem(railStack, "homeassistant", Loc.T("nav.homeassistant"), VectorIcons.Home);
            AddNavItem(railStack, "displays", Loc.T("nav.displays"), VectorIcons.NavDisplay);
            AddNavItem(railStack, "protection", Loc.T("nav.protection"), VectorIcons.NavShield);
            AddNavItem(railStack, "about", Loc.T("nav.about"), VectorIcons.NavInfo);

            rail.Child = railStack;
            mainGrid.Children.Add(rail);

            // Right Content Area
            Grid rightCol = new Grid { Margin = new Thickness(24, 18, 20, 14) };
            Grid.SetColumn(rightCol, 1);

            _pages["general"] = BuildGeneralPage();
            _pages["appearance"] = BuildThemeAndBordersPage();
            _pages["css"] = BuildCustomCssPage();
            _pages["grid"] = BuildGridPage();
            _pages["homeassistant"] = BuildHomeAssistantPage();
            _pages["displays"] = BuildDisplaysPage();
            _pages["protection"] = BuildProtectionPage();
            _pages["about"] = BuildConnectionAndAboutPage();

            _pageHost = new ContentPresenter();
            rightCol.Children.Add(_pageHost);
            mainGrid.Children.Add(rightCol);

            outer.Children.Add(mainGrid);
            Content = outer;
        }

        private void AddNavItem(StackPanel parent, string key, string label, string iconPath)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border indicator = new Border
            {
                Width = 2.5,
                Height = 14,
                CornerRadius = new CornerRadius(1.2),
                Background = TextMain,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Hidden
            };
            Grid.SetColumn(indicator, 0);
            g.Children.Add(indicator);

            System.Windows.Shapes.Path ico = VectorIcons.Create(iconPath, 14, TextMuted);
            ico.Margin = new Thickness(0, 0, 9, 0);
            Grid.SetColumn(ico, 1);
            g.Children.Add(ico);

            TextBlock tb = new TextBlock { Text = label, FontSize = 12.5, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(tb, 2);
            g.Children.Add(tb);

            Button btn = new Button
            {
                Content = g,
                Tag = key,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(6, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            ApplyButtonTemplate(btn, 6, BgHover);
            btn.Click += delegate { SwitchPage(key); };

            _navButtons[key] = btn;
            _navIndicators[key] = indicator;
            _navIcons[key] = ico;
            parent.Children.Add(btn);
        }

        private void SwitchPage(string key)
        {
            if (!_pages.ContainsKey(key)) key = "appearance";
            _currentPageKey = key;
            _pageHost.Content = _pages[key];
            foreach (KeyValuePair<string, Button> kv in _navButtons)
            {
                bool active = (kv.Key == key);
                kv.Value.Background = active ? BgControl : Brushes.Transparent;
                _navIndicators[kv.Key].Visibility = active ? Visibility.Visible : Visibility.Hidden;
                _navIcons[kv.Key].Fill = active ? TextMain : TextMuted;
                Grid g = kv.Value.Content as Grid;
                if (g != null && g.Children.Count > 2 && g.Children[2] is TextBlock)
                {
                    TextBlock tb = (TextBlock)g.Children[2];
                    tb.Foreground = active ? TextMain : TextMuted;
                    tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }
        }

        // === PAGE 1: GENERAL ===
        private UIElement BuildGeneralPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("app_page.general_title")));

            sp.Children.Add(GroupLabel(Loc.T("app_page.lang_group")));
            StackPanel gLang = BeginGroup(sp);
            _cbLanguage = new ComboBox { Width = 180 };
            _cbLanguage.Items.Add(new ComboBoxItem { Tag = "cs", Content = "Čeština (Czech)" });
            _cbLanguage.Items.Add(new ComboBoxItem { Tag = "en", Content = "English" });
            _cbLanguage.SelectionChanged += delegate
            {
                if (_loading) return;
                MarkDirty();
            };
            AddControlRow(gLang, Loc.T("app_page.lang_label"), _cbLanguage, true);

            // Simple Custom Preset Manager
            sp.Children.Add(GroupLabel(Loc.T("preset.group")));
            StackPanel gPre = BeginGroup(sp);

            StackPanel saveRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _txtPresetName = MakeTextBox();
            _txtPresetName.Width = 175;
            _txtPresetName.Margin = new Thickness(0, 0, 6, 0);
            Button btnSavePre = MakeButton(Loc.T("preset.save_btn"), true);
            btnSavePre.Click += delegate { SaveUserPreset(); };
            saveRow.Children.Add(_txtPresetName);
            saveRow.Children.Add(btnSavePre);
            AddControlRow(gPre, Loc.T("preset.save_label"), saveRow);

            StackPanel loadRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _cbUserPresets = new ComboBox { Width = 165, Margin = new Thickness(0, 0, 6, 0) };
            Button btnLoadPre = MakeButton(Loc.T("preset.load_btn"), true);
            btnLoadPre.Margin = new Thickness(0, 0, 5, 0);
            btnLoadPre.Click += delegate { LoadSelectedUserPreset(); };
            Button btnDelPre = MakeButton(Loc.T("preset.delete_btn"), false);
            btnDelPre.Margin = new Thickness(0, 0, 5, 0);
            btnDelPre.Click += delegate { DeleteSelectedUserPreset(); };
            Button btnDirPre = MakeButton(Loc.T("preset.folder_btn"), false);
            btnDirPre.Click += delegate
            {
                try
                {
                    if (!Directory.Exists(PresetManager.PresetsDirectory)) Directory.CreateDirectory(PresetManager.PresetsDirectory);
                    Process.Start("explorer.exe", "\"" + PresetManager.PresetsDirectory + "\"");
                }
                catch { }
            };
            loadRow.Children.Add(_cbUserPresets);
            loadRow.Children.Add(btnLoadPre);
            loadRow.Children.Add(btnDelPre);
            loadRow.Children.Add(btnDirPre);
            AddControlRow(gPre, Loc.T("preset.manage_label"), loadRow);

            _lblPresetStatus = new TextBlock { Text = "", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(12, 6, 12, 8), Visibility = Visibility.Collapsed };
            gPre.Children.Add(_lblPresetStatus);

            sp.Children.Add(GroupLabel(Loc.T("app_page.global_group")));
            StackPanel gOv = BeginGroup(sp);

            _chkOverlayVisible = AddSwitchRow(gOv, Loc.T("app_page.overlay_visible"));
            _chkShowArt = AddSwitchRow(gOv, Loc.T("app_page.show_art"));
            _chkSidebarPlaylists = AddSwitchRow(gOv, Loc.T("app_page.sidebar_playlists"));
            _chkAlwaysOnTop = AddSwitchRow(gOv, Loc.T("app_page.always_on_top"));
            _chkCoverTaskbar = AddSwitchRow(gOv, Loc.T("app_page.cover_taskbar"));
            _chkNoActivate = AddSwitchRow(gOv, Loc.T("app_page.no_activate"), true);

            sp.Children.Add(GroupLabel(Loc.T("conn_page.sys_group")));
            StackPanel gSys = BeginGroup(sp);
            _chkStartup = AddSwitchRow(gSys, Loc.T("conn_page.startup"), true);

            return WrapScroll(sp);
        }

        // === PAGE 2: THEME & BORDERS (CLEAN, DEDICATED + LIVE PREVIEW) ===
        private UIElement BuildThemeAndBordersPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("app_page.title")));

            // Amber notice banner when Custom CSS is active
            _cssOverrideBanner = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(34, 224, 162, 54)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 224, 162, 54)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(0, 0, 0, 12),
                Visibility = Visibility.Collapsed
            };
            DockPanel cssWarnDp = new DockPanel { LastChildFill = true };
            Button btnDisableCss = MakeButton(Loc.T("app_page.css_disable_btn"), true);
            btnDisableCss.Padding = new Thickness(10, 4, 10, 4);
            btnDisableCss.Click += delegate
            {
                _config.EnableCustomCss = false;
                if (_chkCssEnable != null) _chkCssEnable.IsChecked = false;
                MarkDirty();
            };
            DockPanel.SetDock(btnDisableCss, Dock.Right);
            cssWarnDp.Children.Add(btnDisableCss);
            cssWarnDp.Children.Add(new TextBlock
            {
                Text = Loc.T("app_page.css_override_banner"),
                FontSize = 12,
                Foreground = StatusAmber,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 10, 0)
            });
            _cssOverrideBanner.Child = cssWarnDp;
            sp.Children.Add(_cssOverrideBanner);

            // Theme selector grid
            sp.Children.Add(GroupLabel(Loc.T("app_page.theme_group")));
            WrapPanel themeWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            foreach (ThemeDefinition td in ThemeCatalog.All)
            {
                Border card = BuildThemeCard(td);
                _themeCards[td.Id] = card;
                themeWrap.Children.Add(card);
            }
            sp.Children.Add(themeWrap);

            // Custom Themes section (auto-populated from custom\*.json presets!)
            sp.Children.Add(GroupLabel(Loc.T("app_page.custom_themes_group")));
            _customThemesWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            sp.Children.Add(_customThemesWrap);

            // Live Mini Preview Card (shows exact border thickness, color, opacity, corner radius & fill!)
            Border previewStage = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 14, 16, 14),
                Margin = new Thickness(0, 0, 0, 14),
                Background = new LinearGradientBrush(Color.FromRgb(230, 233, 238), Color.FromRgb(42, 46, 56), 0.0)
            };
            _previewCard = new Border
            {
                MaxWidth = 340,
                HorizontalAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(14, 10, 14, 10),
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(2)
            };
            DockPanel prevDp = new DockPanel { LastChildFill = true };
            _previewAccentPill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 5, 10, 5),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0)
            };
            _previewPillTxt = new TextBlock { Text = "Play", FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            _previewAccentPill.Child = _previewPillTxt;
            DockPanel.SetDock(_previewAccentPill, Dock.Right);
            prevDp.Children.Add(_previewAccentPill);

            StackPanel prevTxt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _previewTitle = new TextBlock { Text = Loc.T("app_page.preview_label"), FontSize = 13, FontWeight = FontWeights.SemiBold };
            _previewSub = new TextBlock { Text = Loc.T("app_page.preview_sub"), FontSize = 11, Margin = new Thickness(0, 2, 0, 0) };
            prevTxt.Children.Add(_previewTitle);
            prevTxt.Children.Add(_previewSub);
            prevDp.Children.Add(prevTxt);
            _previewCard.Child = prevDp;
            previewStage.Child = _previewCard;
            sp.Children.Add(previewStage);

            // Group A: Card Borders & Shape (front and center!)
            _lblBordersGroupHeader = GroupLabel(Loc.F("app_page.borders_group", ThemeCatalog.Get(_config.Theme).LocalizedName));
            sp.Children.Add(_lblBordersGroupHeader);
            StackPanel gBorders = BeginGroup(sp);

            _slBorderWidth = new Slider { Minimum = 0.0, Maximum = 8.0, TickFrequency = 0.5, IsSnapToTickEnabled = true, Width = 185 };
            _lblBorderWidth = AddSliderRow(gBorders, Loc.T("app_page.border_width"), _slBorderWidth, "1.5 px");
            _slBorderWidth.ValueChanged += delegate
            {
                _lblBorderWidth.Text = _slBorderWidth.Value.ToString("0.0", CultureInfo.InvariantCulture) + " px";
                if (!_loading)
                {
                    // If user drags border width > 0 while border opacity was near 0, make it visible!
                    if (_slBorderWidth.Value > 0 && _slBorderOpacity.Value < 0.20)
                    {
                        _loading = true;
                        _slBorderOpacity.Value = 0.90;
                        _lblBorderOpacity.Text = "90 %";
                        _loading = false;
                    }
                    MarkDirty();
                }
            };

            _txtBorderColor = MakeColorPickerRow(gBorders, Loc.T("app_page.border_color"),
                new string[] { "", "#FFFFFF", "#000000", "#00E5FF", "#FF3056", "#18E87E", "#A855F7" }, true);

            _slBorderOpacity = new Slider { Minimum = 0.0, Maximum = 1.0, TickFrequency = 0.05, IsSnapToTickEnabled = true, Width = 185 };
            _lblBorderOpacity = AddSliderRow(gBorders, Loc.T("app_page.border_opacity"), _slBorderOpacity, "80 %");
            _slBorderOpacity.ValueChanged += delegate
            {
                _lblBorderOpacity.Text = Math.Round(_slBorderOpacity.Value * 100) + " %";
                if (!_loading) MarkDirty();
            };

            _slThemeRadius = new Slider { Minimum = 0, Maximum = 36, TickFrequency = 2, IsSnapToTickEnabled = true, Width = 185 };
            _lblThemeRadius = AddSliderRow(gBorders, Loc.T("app_page.corner_radius"), _slThemeRadius, "14 px");
            _slThemeRadius.ValueChanged += delegate
            {
                _lblThemeRadius.Text = Math.Round(_slThemeRadius.Value) + " px";
                if (!_loading) MarkDirty();
            };

            _slScale = new Slider { Minimum = 0.75, Maximum = 1.85, TickFrequency = 0.05, IsSnapToTickEnabled = true, Width = 185 };
            _lblScale = AddSliderRow(gBorders, Loc.T("app_page.ui_scale"), _slScale, "100 %");
            _slScale.ValueChanged += delegate
            {
                _lblScale.Text = Math.Round(_slScale.Value * 100) + " %";
                if (!_loading) MarkDirty();
            };

            _slOverlayOpacity = new Slider { Minimum = 0.35, Maximum = 1.0, TickFrequency = 0.05, IsSnapToTickEnabled = true, Width = 185 };
            _lblOverlayOpacity = AddSliderRow(gBorders, Loc.T("app_page.overlay_opacity"), _slOverlayOpacity, "100 %", true);
            _slOverlayOpacity.ValueChanged += delegate
            {
                _lblOverlayOpacity.Text = Math.Round(_slOverlayOpacity.Value * 100) + " %";
                if (!_loading) MarkDirty();
            };

            // Group B: Background, Colors & Glow
            _lblColorsGroupHeader = GroupLabel(Loc.F("app_page.colors_group", ThemeCatalog.Get(_config.Theme).LocalizedName));
            sp.Children.Add(_lblColorsGroupHeader);
            StackPanel gColors = BeginGroup(sp);

            _slThemeCardOpacity = new Slider { Minimum = 0.0, Maximum = 1.0, TickFrequency = 0.02, IsSnapToTickEnabled = true, Width = 185 };
            _lblThemeCardOpacity = AddSliderRow(gColors, Loc.T("app_page.card_opacity"), _slThemeCardOpacity, "95 %");
            _slThemeCardOpacity.ValueChanged += delegate
            {
                _lblThemeCardOpacity.Text = Math.Round(_slThemeCardOpacity.Value * 100) + " %";
                if (!_loading) MarkDirty();
            };

            _slThemePadding = new Slider { Minimum = 4, Maximum = 24, TickFrequency = 1, IsSnapToTickEnabled = true, Width = 185 };
            _lblThemePadding = AddSliderRow(gColors, Loc.T("app_page.card_padding"), _slThemePadding, "11 px");
            _slThemePadding.ValueChanged += delegate
            {
                _lblThemePadding.Text = Math.Round(_slThemePadding.Value) + " px";
                if (!_loading) MarkDirty();
            };

            _txtThemeBgColor = MakeColorPickerRow(gColors, Loc.T("app_page.card_bg_color"), new string[] { "", "#0E0F14", "#000000", "#FFFFFF", "#101828", "#180A12" }, false);
            _txtThemeAccentColor = MakeColorPickerRow(gColors, Loc.T("app_page.accent_color"), new string[] { "", "#FFFFFF", "#000000", "#00E5FF", "#FF3056", "#18E87E", "#F59E0B" }, false);
            _txtThemeTextColor = MakeColorPickerRow(gColors, Loc.T("app_page.text_color"), new string[] { "", "#F8F9FC", "#000000", "#00E5FF", "#E0FFE8" }, false);

            _cbThemeTextWeight = new ComboBox { Width = 185 };
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "", Content = Loc.T("weight.Default") });
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "Light", Content = Loc.T("weight.Light") });
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "Normal", Content = Loc.T("weight.Normal") });
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "Medium", Content = Loc.T("weight.Medium") });
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "SemiBold", Content = Loc.T("weight.SemiBold") });
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "Bold", Content = Loc.T("weight.Bold") });
            _cbThemeTextWeight.Items.Add(new ComboBoxItem { Tag = "ExtraBold", Content = Loc.T("weight.ExtraBold") });
            _cbThemeTextWeight.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gColors, Loc.T("app_page.text_weight"), _cbThemeTextWeight);

            _chkThemeShadow = AddSwitchRow(gColors, Loc.T("app_page.shadow_enable"));

            _slThemeShadowBlur = new Slider { Minimum = 0, Maximum = 36, TickFrequency = 2, IsSnapToTickEnabled = true, Width = 185 };
            _lblThemeShadowBlur = AddSliderRow(gColors, Loc.T("app_page.shadow_blur"), _slThemeShadowBlur, "12 px");
            _slThemeShadowBlur.ValueChanged += delegate
            {
                _lblThemeShadowBlur.Text = Math.Round(_slThemeShadowBlur.Value) + " px";
                if (!_loading) MarkDirty();
            };

            StackPanel quickSaveRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _txtQuickCustomName = MakeTextBox();
            _txtQuickCustomName.Width = 140;
            _txtQuickCustomName.Margin = new Thickness(0, 0, 6, 0);
            Button btnQuickSave = MakeButton(Loc.T("preset.save_btn"), true);
            btnQuickSave.Click += delegate
            {
                string nm = (_txtQuickCustomName.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(nm)) return;
                CollectUiIntoConfig();
                string saved;
                if (PresetManager.SavePreset(nm, _config, out saved))
                {
                    _selectedCustomThemeName = saved;
                    PopulateUserPresetsCombo(saved);
                    RebuildCustomThemeCards();
                    FlashFooterStatus(Loc.F("preset.saved_msg", saved));
                }
            };
            quickSaveRow.Children.Add(_txtQuickCustomName);
            quickSaveRow.Children.Add(btnQuickSave);
            AddControlRow(gColors, Loc.T("app_page.save_custom_row"), quickSaveRow);

            Button btnResetTheme = MakeButton(Loc.T("app_page.theme_reset"), false);
            btnResetTheme.Click += delegate
            {
                _selectedCustomThemeName = "";
                _config.ResetThemeSettings(_config.Theme);
                LoadActiveThemeControls();
                UpdateThemeHighlights();
                MarkDirty();
            };
            AddControlRow(gColors, Loc.T("app_page.theme_reset_row"), btnResetTheme, true);

            return WrapScroll(sp);
        }

        // === PAGE 3: CUSTOM CSS (DEDICATED CLEAN TAB) ===
        private UIElement BuildCustomCssPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("app_page.css_title")));

            sp.Children.Add(GroupLabel(Loc.T("app_page.css_group")));
            StackPanel gCss = BeginGroup(sp);

            _chkCssEnable = AddSwitchRow(gCss, Loc.T("app_page.css_enable"));

            _cbCssFile = new ComboBox { Width = 240 };
            _cbCssFile.SelectionChanged += delegate { if (!_loading) { MarkDirty(); UpdateCssStatusLabel(); } };
            AddControlRow(gCss, Loc.T("app_page.css_file"), _cbCssFile);

            WrapPanel cssBtns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            Button btnOpenThemes = MakeButton(Loc.T("app_page.css_open_folder"), true);
            btnOpenThemes.Margin = new Thickness(0, 0, 6, 0);
            btnOpenThemes.Click += delegate
            {
                try
                {
                    if (!Directory.Exists(_themesDir)) Directory.CreateDirectory(_themesDir);
                    Process.Start("explorer.exe", "\"" + _themesDir + "\"");
                }
                catch { }
            };
            Button btnReloadCss = MakeButton(Loc.T("app_page.css_reload"), false);
            btnReloadCss.Margin = new Thickness(0, 0, 6, 0);
            btnReloadCss.Click += delegate
            {
                PopulateCssFilesCombo();
                MarkDirty();
                UpdateCssStatusLabel();
            };
            Button btnGuideCz = MakeButton(Loc.T("app_page.css_guide_cz"), false);
            btnGuideCz.Margin = new Thickness(0, 0, 6, 0);
            btnGuideCz.Click += delegate { OpenGuideFile("CUSTOM_CSS_CZ.md"); };

            Button btnGuideEn = MakeButton(Loc.T("app_page.css_guide_en"), false);
            btnGuideEn.Click += delegate { OpenGuideFile("CUSTOM_CSS_EN.md"); };

            cssBtns.Children.Add(btnOpenThemes);
            cssBtns.Children.Add(btnReloadCss);
            cssBtns.Children.Add(btnGuideCz);
            cssBtns.Children.Add(btnGuideEn);
            AddControlRow(gCss, Loc.T("app_page.css_actions"), cssBtns, true);

            sp.Children.Add(GroupLabel(Loc.T("app_page.css_inline_label")));
            StackPanel gEd = BeginGroup(sp);
            StackPanel inlineWrap = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };

            _txtCssInline = MakeTextBox();
            _txtCssInline.FontFamily = new FontFamily("Consolas");
            _txtCssInline.FontSize = 12;
            _txtCssInline.AcceptsReturn = true;
            _txtCssInline.TextWrapping = TextWrapping.NoWrap;
            _txtCssInline.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _txtCssInline.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _txtCssInline.Height = 220;
            _txtCssInline.TextChanged += delegate { if (!_loading) { MarkDirty(); UpdateCssStatusLabel(); } };
            inlineWrap.Children.Add(_txtCssInline);

            _lblCssStatus = new TextBlock { Text = "", FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 8, 0, 0) };
            inlineWrap.Children.Add(_lblCssStatus);
            gEd.Children.Add(inlineWrap);

            return WrapScroll(sp);
        }

        private TextBox MakeColorPickerRow(StackPanel group, string label, string[] quickHexes, bool isBorderColor)
        {
            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBox tb = MakeTextBox();
            tb.Width = 86;
            tb.FontFamily = new FontFamily("Consolas");
            tb.Margin = new Thickness(0, 0, 6, 0);

            Action onValidColorPicked = delegate
            {
                if (_loading) return;
                string txt = (tb.Text ?? "").Trim();
                if (isBorderColor && txt.Length > 0)
                {
                    // Auto-ensure border is clearly visible (100% opacity, >= 2px) when user picks a custom border color!
                    bool prev = _loading;
                    _loading = true;
                    if (_slBorderOpacity.Value < 0.75)
                    {
                        _slBorderOpacity.Value = 1.0;
                        _lblBorderOpacity.Text = "100 %";
                    }
                    if (_slBorderWidth.Value < 0.5)
                    {
                        _slBorderWidth.Value = 2.0;
                        _lblBorderWidth.Text = "2.0 px";
                    }
                    _loading = prev;
                }
                MarkDirty();
            };

            tb.LostFocus += delegate { onValidColorPicked(); };
            tb.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) onValidColorPicked(); };
            tb.TextChanged += delegate
            {
                if (_loading) return;
                string txt = (tb.Text ?? "").Trim();
                Color dummy;
                if (txt.Length == 0 || (txt.StartsWith("#") && (txt.Length == 4 || txt.Length == 7 || txt.Length == 9) && CustomCssSheet.TryParseColor(txt, out dummy)))
                {
                    onValidColorPicked();
                }
            };
            right.Children.Add(tb);

            foreach (string hex in quickHexes)
            {
                string hCopy = hex;
                Border sw = new Border
                {
                    Width = 19,
                    Height = 19,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(2, 0, 0, 0),
                    BorderBrush = LineBrush,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = string.IsNullOrEmpty(hCopy) ? Loc.T("app.reset") : hCopy
                };
                if (string.IsNullOrEmpty(hCopy))
                {
                    sw.Background = BgControl;
                    sw.Child = new TextBlock { Text = "×", FontSize = 11, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1, 0, 0) };
                }
                else
                {
                    Color col;
                    sw.Background = CustomCssSheet.TryParseColor(hCopy, out col) ? (Brush)new SolidColorBrush(col) : BgControl;
                }
                sw.MouseLeftButtonUp += delegate
                {
                    bool prev = _loading;
                    _loading = true;
                    tb.Text = hCopy;
                    _loading = prev;
                    onValidColorPicked();
                };
                right.Children.Add(sw);
            }

            AddControlRow(group, label, right);
            return tb;
        }

        private void UpdateLivePreviewCard()
        {
            if (_previewCard == null) return;
            ThemeDefinition td = ThemeCatalog.Get(_config.Theme);
            ThemeOverrideConfig ts = _config.GetThemeSettings(td.Id);

            Color bgCol = td.PanelBaseColor;
            Color tmp;
            if (!string.IsNullOrWhiteSpace(ts.CardBgHex) && CustomCssSheet.TryParseColor(ts.CardBgHex, out tmp)) bgCol = tmp;
            byte bgA = (byte)Math.Round(Math.Max(0, Math.Min(1, ts.CardOpacity)) * 255.0);

            Color borderCol = td.Hairline;
            if (!string.IsNullOrWhiteSpace(ts.BorderColorHex) && CustomCssSheet.TryParseColor(ts.BorderColorHex, out tmp)) borderCol = tmp;
            byte bA = (byte)Math.Round(Math.Max(0, Math.Min(1, ts.BorderOpacity)) * 255.0);

            Color fgCol = td.FgPrimary;
            Color fgSec = td.FgSecondary;
            if (!string.IsNullOrWhiteSpace(ts.TextColorHex) && CustomCssSheet.TryParseColor(ts.TextColorHex, out tmp))
            {
                fgCol = tmp;
                fgSec = Color.FromArgb(180, tmp.R, tmp.G, tmp.B);
            }

            Color accCol = td.Accent;
            Color accFg = td.AccentFg;
            if (!string.IsNullOrWhiteSpace(ts.AccentColorHex) && CustomCssSheet.TryParseColor(ts.AccentColorHex, out tmp))
            {
                accCol = tmp;
                double luma = 0.299 * accCol.R + 0.587 * accCol.G + 0.114 * accCol.B;
                accFg = luma > 155 ? Color.FromRgb(14, 15, 20) : Color.FromRgb(255, 255, 255);
            }

            _previewCard.Background = new SolidColorBrush(Color.FromArgb(bgA, bgCol.R, bgCol.G, bgCol.B));
            _previewCard.BorderBrush = new SolidColorBrush(Color.FromArgb(bA, borderCol.R, borderCol.G, borderCol.B));
            _previewCard.BorderThickness = new Thickness(Math.Max(0, Math.Min(8, ts.BorderThickness)));
            _previewCard.CornerRadius = new CornerRadius(Math.Max(0, Math.Min(36, ts.CornerRadius)));
            _previewCard.Padding = new Thickness(ts.CardPadding, Math.Max(4, ts.CardPadding - 2), ts.CardPadding, Math.Max(4, ts.CardPadding - 2));
            _previewTitle.Foreground = new SolidColorBrush(fgCol);
            _previewSub.Foreground = new SolidColorBrush(fgSec);
            _previewAccentPill.Background = new SolidColorBrush(accCol);
            _previewPillTxt.Foreground = new SolidColorBrush(accFg);

            if (!string.IsNullOrEmpty(ts.TextWeight))
            {
                FontWeight fw = CustomCssSheet.ParseFontWeight(ts.TextWeight);
                _previewTitle.FontWeight = fw;
                _previewSub.FontWeight = fw;
                _previewPillTxt.FontWeight = fw;
            }
            else
            {
                _previewTitle.FontWeight = FontWeights.SemiBold;
                _previewSub.FontWeight = FontWeights.Normal;
                _previewPillTxt.FontWeight = FontWeights.SemiBold;
            }
        }

        private void OpenGuideFile(string fileName)
        {
            try
            {
                string p1 = System.IO.Path.Combine(_baseDir, fileName);
                string p2 = System.IO.Path.Combine(_themesDir, fileName);
                string target = File.Exists(p1) ? p1 : (File.Exists(p2) ? p2 : null);
                if (target != null)
                {
                    Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                }
                else if (Directory.Exists(_baseDir))
                {
                    Process.Start("explorer.exe", "\"" + _baseDir + "\"");
                }
            }
            catch { }
        }

        private void PopulateCssFilesCombo()
        {
            if (_cbCssFile == null) return;
            bool prevLoad = _loading;
            _loading = true;
            _cbCssFile.Items.Clear();
            _cbCssFile.Items.Add(new ComboBoxItem { Tag = "", Content = Loc.T("app_page.css_none_inline") });
            foreach (string file in CustomCssSheet.ListThemeCssFiles(_themesDir))
            {
                _cbCssFile.Items.Add(new ComboBoxItem { Tag = file, Content = file });
            }
            SelectComboTag(_cbCssFile, _config.CustomCssFile ?? "");
            _loading = prevLoad;
        }

        private void UpdateCssStatusLabel()
        {
            if (_lblCssStatus == null) return;
            if (!_config.EnableCustomCss)
            {
                _lblCssStatus.Text = Loc.T("app_page.css_status_off");
                _lblCssStatus.Foreground = TextMuted;
                return;
            }
            CustomCssSheet sheet = (_overlay != null && _overlay.ActiveCssSheet != null)
                ? _overlay.ActiveCssSheet
                : CustomCssSheet.Parse(CustomCssSheet.CombineAndLoad(_themesDir, _config.CustomCssFile, _config.CustomCssInline));
            if (sheet.HasContent)
            {
                _lblCssStatus.Text = Loc.F("app_page.css_status_ok", sheet.Rules.Count, sheet.Variables.Count);
                _lblCssStatus.Foreground = StatusGreen;
            }
            else
            {
                _lblCssStatus.Text = Loc.T("app_page.css_status_empty");
                _lblCssStatus.Foreground = StatusAmber;
            }
        }

        private void LoadActiveThemeControls()
        {
            bool prev = _loading;
            _loading = true;

            ThemeDefinition td = ThemeCatalog.Get(_config.Theme);
            ThemeOverrideConfig ts = _config.GetThemeSettings(td.Id);

            if (_lblBordersGroupHeader != null) _lblBordersGroupHeader.Text = Loc.F("app_page.borders_group", td.LocalizedName);
            if (_lblColorsGroupHeader != null) _lblColorsGroupHeader.Text = Loc.F("app_page.colors_group", td.LocalizedName);
            if (_cssOverrideBanner != null) _cssOverrideBanner.Visibility = _config.EnableCustomCss ? Visibility.Visible : Visibility.Collapsed;

            _slBorderWidth.Value = ts.BorderThickness;
            _lblBorderWidth.Text = ts.BorderThickness.ToString("0.0", CultureInfo.InvariantCulture) + " px";

            _slBorderOpacity.Value = ts.BorderOpacity;
            _lblBorderOpacity.Text = Math.Round(ts.BorderOpacity * 100) + " %";

            _txtBorderColor.Text = ts.BorderColorHex ?? "";

            _slThemeRadius.Value = ts.CornerRadius;
            _lblThemeRadius.Text = Math.Round(ts.CornerRadius) + " px";

            _slThemePadding.Value = ts.CardPadding;
            _lblThemePadding.Text = Math.Round(ts.CardPadding) + " px";

            _slThemeCardOpacity.Value = ts.CardOpacity;
            _lblThemeCardOpacity.Text = Math.Round(ts.CardOpacity * 100) + " %";

            _txtThemeBgColor.Text = ts.CardBgHex ?? "";
            _txtThemeAccentColor.Text = ts.AccentColorHex ?? "";
            _txtThemeTextColor.Text = ts.TextColorHex ?? "";
            SelectComboTag(_cbThemeTextWeight, ts.TextWeight ?? "");

            _chkThemeShadow.IsChecked = ts.EnableShadow;
            _slThemeShadowBlur.Value = ts.ShadowBlur;
            _lblThemeShadowBlur.Text = Math.Round(ts.ShadowBlur) + " px";

            UpdateLivePreviewCard();
            _loading = prev;
        }

        private Border BuildThemeCard(ThemeDefinition td)
        {
            Border b = new Border
            {
                Width = 152,
                Background = BgGroup,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(0, 0, 7, 7),
                Cursor = Cursors.Hand
            };

            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border dot = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(td.SwatchBg),
                BorderBrush = new SolidColorBrush(td.SwatchAccent),
                BorderThickness = new Thickness(2),
                Margin = new Thickness(0, 0, 8, 0)
            };
            row.Children.Add(dot);
            row.Children.Add(new TextBlock { Text = td.LocalizedName, FontSize = 12, Foreground = TextMain, VerticalAlignment = VerticalAlignment.Center });
            b.Child = row;

            b.MouseLeftButtonUp += delegate
            {
                CollectUiIntoConfig();
                _selectedCustomThemeName = "";
                _config.Theme = td.Id;
                _editingThemeId = td.Id;
                if (_config.EnableCustomCss)
                {
                    _config.EnableCustomCss = false;
                    if (_chkCssEnable != null)
                    {
                        bool prev = _loading;
                        _loading = true;
                        _chkCssEnable.IsChecked = false;
                        _loading = prev;
                    }
                }
                UpdateThemeHighlights();
                LoadActiveThemeControls();
                MarkDirty();
            };
            return b;
        }

        private void RebuildCustomThemeCards()
        {
            if (_customThemesWrap == null) return;
            _customThemesWrap.Children.Clear();
            _customThemeCards.Clear();

            List<CustomThemeEntry> customs = PresetManager.ListCustomThemes();
            if (customs.Count == 0)
            {
                _customThemesWrap.Children.Add(new TextBlock
                {
                    Text = Loc.T("app_page.custom_themes_empty"),
                    FontSize = 11.5,
                    Foreground = TextMuted,
                    Margin = new Thickness(2, 0, 0, 4)
                });
                return;
            }

            foreach (CustomThemeEntry ce in customs)
            {
                CustomThemeEntry entry = ce;
                Border b = new Border
                {
                    MinWidth = 148,
                    Background = BgGroup,
                    BorderBrush = LineBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(9, 8, 10, 8),
                    Margin = new Thickness(0, 0, 7, 7),
                    Cursor = Cursors.Hand
                };

                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                Border dot = new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(entry.SwatchBg),
                    BorderBrush = new SolidColorBrush(entry.SwatchBorder),
                    BorderThickness = new Thickness(2),
                    Margin = new Thickness(0, 0, 8, 0)
                };
                row.Children.Add(dot);
                row.Children.Add(new TextBlock
                {
                    Text = entry.UsesCustomCss ? (entry.Name + " (CSS)") : entry.Name,
                    FontSize = 12,
                    Foreground = TextMain,
                    VerticalAlignment = VerticalAlignment.Center
                });
                b.Child = row;

                b.MouseLeftButtonUp += delegate
                {
                    if (PresetManager.ApplyPresetThemeOnly(entry.Name, _config))
                    {
                        _selectedCustomThemeName = entry.Name;
                        _editingThemeId = _config.Theme;
                        bool prev = _loading;
                        _loading = true;
                        if (_chkCssEnable != null) _chkCssEnable.IsChecked = _config.EnableCustomCss;
                        if (_cbCssFile != null) SelectComboTag(_cbCssFile, _config.CustomCssFile ?? "");
                        if (_txtCssInline != null) _txtCssInline.Text = _config.CustomCssInline ?? "";
                        if (_slScale != null) { _slScale.Value = _config.UiScale; _lblScale.Text = Math.Round(_config.UiScale * 100) + " %"; }
                        if (_slOverlayOpacity != null) { _slOverlayOpacity.Value = _config.OverlayOpacity; _lblOverlayOpacity.Text = Math.Round(_config.OverlayOpacity * 100) + " %"; }
                        _loading = prev;
                        UpdateThemeHighlights();
                        LoadActiveThemeControls();
                        MarkDirty();
                    }
                };

                _customThemeCards[entry.Name] = b;
                _customThemesWrap.Children.Add(b);
            }

            UpdateThemeHighlights();
        }

        private void UpdateThemeHighlights()
        {
            foreach (KeyValuePair<string, Border> kv in _themeCards)
            {
                bool sel = string.IsNullOrEmpty(_selectedCustomThemeName) &&
                    string.Equals(kv.Key, _config.Theme, StringComparison.OrdinalIgnoreCase);
                kv.Value.BorderBrush = sel ? TextMain : LineBrush;
                kv.Value.Background = sel ? BgControl : BgGroup;
            }
            foreach (KeyValuePair<string, Border> kv in _customThemeCards)
            {
                bool sel = !string.IsNullOrEmpty(_selectedCustomThemeName) &&
                    string.Equals(kv.Key, _selectedCustomThemeName, StringComparison.OrdinalIgnoreCase);
                kv.Value.BorderBrush = sel ? TextMain : LineBrush;
                kv.Value.Background = sel ? BgControl : BgGroup;
            }
        }

        // === PAGE 4: WIDGETS & LAYOUT ===
        private UIElement BuildGridPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("wid_page.title")));

            sp.Children.Add(GroupLabel(Loc.T("wid_page.layout_group")));
            StackPanel gTop = BeginGroup(sp);

            _btnToggleEditMode = MakeButton(Loc.T("wid_page.edit_start"), true);
            _btnToggleEditMode.Click += delegate
            {
                if (_overlay != null)
                {
                    _overlay.SetEditMode(!_overlay.EditMode);
                    UpdateEditModeButtonText();
                }
            };
            AddControlRow(gTop, Loc.T("wid_page.edit_hint"), _btnToggleEditMode);

            WrapPanel presets = new WrapPanel();
            AddPresetBtn(presets, "Minimal", "MinimalLeft");
            AddPresetBtn(presets, "Gamer HUD", "GamerHUD");
            AddPresetBtn(presets, "HA Dashboard", "HaDashboard");
            AddPresetBtn(presets, Loc.T("wid_page.preset_bottom"), "BottomBar");
            AddControlRow(gTop, Loc.T("wid_page.presets"), presets, true);

            sp.Children.Add(GroupLabel(Loc.T("wid_page.active_group")));
            StackPanel gW = BeginGroup(sp);
            _widgetsListPanel = new StackPanel();
            gW.Children.Add(_widgetsListPanel);

            sp.Children.Add(GroupLabel(Loc.T("wid_page.hw_clock_group")));
            StackPanel gHw = BeginGroup(sp);
            _chkHwCpu = AddSwitchRow(gHw, Loc.T("wid_page.hw_cpu"));
            _chkHwGpu = AddSwitchRow(gHw, Loc.T("wid_page.hw_gpu"));
            _chkHwRam = AddSwitchRow(gHw, Loc.T("wid_page.hw_ram"));
            _chkHwVram = AddSwitchRow(gHw, Loc.T("wid_page.hw_vram"));
            _chkClockSec = AddSwitchRow(gHw, Loc.T("wid_page.clock_sec"));
            _chkClockDate = AddSwitchRow(gHw, Loc.T("wid_page.clock_date"), true);

            sp.Children.Add(GroupLabel(Loc.T("wid_page.viz_group")));
            StackPanel gViz = BeginGroup(sp);
            _cbVizStyle = new ComboBox { Width = 175 };
            _cbVizStyle.Items.Add(new ComboBoxItem { Tag = "BottomBars", Content = Loc.T("wid_page.viz_style_bars") });
            _cbVizStyle.Items.Add(new ComboBoxItem { Tag = "CenterWave", Content = Loc.T("wid_page.viz_style_wave") });
            _cbVizStyle.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gViz, Loc.T("wid_page.viz_style"), _cbVizStyle);

            _chkVizAutoBars = AddSwitchRow(gViz, Loc.T("wid_page.viz_auto"));

            _slVizBars = new Slider { Minimum = 8, Maximum = 128, TickFrequency = 2, IsSnapToTickEnabled = true, Width = 180 };
            _lblVizBars = AddSliderRow(gViz, Loc.T("wid_page.viz_manual"), _slVizBars, "36");
            _slVizBars.ValueChanged += delegate { _lblVizBars.Text = ((int)Math.Round(_slVizBars.Value)).ToString(); if (!_loading) MarkDirty(); };

            _chkVizPeakAccent = AddSwitchRow(gViz, Loc.T("wid_page.viz_peak_accent"));
            _txtVizPeakColor = MakeColorPickerRow(gViz, Loc.T("wid_page.viz_peak_color"),
                new string[] { "#FF3056", "#00E5FF", "#FF6B00", "#18E87E", "#A855F7", "#F59E0B", "#FFFFFF" }, false);

            _chkVizTransparent = AddSwitchRow(gViz, Loc.T("wid_page.viz_transparent"), true);

            sp.Children.Add(GroupLabel(Loc.T("wid_page.note_group")));
            StackPanel gNote = BeginGroup(sp);
            _txtNoteTitle = MakeTextBox();
            _txtNoteTitle.Width = 240;
            _txtNoteTitle.TextChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gNote, Loc.T("wid_page.note_title"), _txtNoteTitle);

            _txtNoteBody = MakeTextBox();
            _txtNoteBody.Width = 240;
            _txtNoteBody.TextChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gNote, Loc.T("wid_page.note_body"), _txtNoteBody, true);

            return WrapScroll(sp);
        }

        private void AddPresetBtn(WrapPanel parent, string label, string presetId)
        {
            Button b = MakeButton(label, false);
            b.Padding = new Thickness(10, 5, 10, 5);
            b.Margin = new Thickness(0, 0, 5, 0);
            b.Click += delegate
            {
                if (_overlay != null && _overlay.EditMode) _overlay.SetEditMode(false);
                double cw = _overlay != null ? _overlay.CanvasWidth : 1200;
                double ch = _overlay != null ? _overlay.CanvasHeight : 900;
                _config.ApplyPreset(presetId, cw, ch);
                RebuildWidgetsManagerList();
                UpdateEditModeButtonText();
                MarkDirty();
            };
            parent.Children.Add(b);
        }

        private void RebuildWidgetsManagerList()
        {
            if (_widgetsListPanel == null) return;
            _widgetsListPanel.Children.Clear();

            for (int i = 0; i < _config.Widgets.Count; i++)
            {
                WidgetItemConfig item = _config.Widgets[i];
                bool isLast = (i == _config.Widgets.Count - 1);

                Border rowBorder = new Border
                {
                    BorderBrush = LineBrush,
                    BorderThickness = new Thickness(0, 0, 0, isLast ? 0 : 1),
                    Padding = new Thickness(12, 8, 12, 8)
                };

                DockPanel dp = new DockPanel { LastChildFill = true };

                TextBlock dims = new TextBlock
                {
                    Text = string.Format("{0:0} × {1:0} px", item.Width, item.Height),
                    FontSize = 11.5,
                    Foreground = TextMuted,
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(dims, Dock.Right);
                dp.Children.Add(dims);

                string title = Loc.T("widget." + item.Id);
                CheckBox toggle = new CheckBox { Content = title, IsChecked = item.Enabled, VerticalAlignment = VerticalAlignment.Center };
                toggle.Checked += delegate { item.Enabled = true; MarkDirty(); };
                toggle.Unchecked += delegate { item.Enabled = false; MarkDirty(); };
                dp.Children.Add(toggle);

                rowBorder.Child = dp;
                _widgetsListPanel.Children.Add(rowBorder);
            }
        }

        private void UpdateEditModeButtonText()
        {
            if (_btnToggleEditMode == null || _overlay == null) return;
            _btnToggleEditMode.Content = _overlay.EditMode ? Loc.T("wid_page.edit_stop") : Loc.T("wid_page.edit_start");
        }

        // === PAGE 5: HOME ASSISTANT ===
        private UIElement BuildHomeAssistantPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("ha_page.title")));

            sp.Children.Add(GroupLabel(Loc.T("ha_page.conn_group")));
            StackPanel gConn = BeginGroup(sp);

            _chkHaEnabled = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            _chkHaEnabled.Checked += delegate { if (_loading) return; WidgetItemConfig w = _config.GetWidget("HomeAssistant"); if (w != null) w.Enabled = true; MarkDirty(); RebuildWidgetsManagerList(); };
            _chkHaEnabled.Unchecked += delegate { if (_loading) return; WidgetItemConfig w = _config.GetWidget("HomeAssistant"); if (w != null) w.Enabled = false; MarkDirty(); RebuildWidgetsManagerList(); };
            AddControlRow(gConn, Loc.T("ha_page.enable"), _chkHaEnabled);

            _txtHaUrl = MakeTextBox();
            _txtHaUrl.Width = 250;
            _txtHaUrl.TextChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gConn, Loc.T("ha_page.url"), _txtHaUrl);

            _txtHaToken = MakeTextBox();
            _txtHaToken.Width = 250;
            _txtHaToken.TextChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gConn, Loc.T("ha_page.token"), _txtHaToken);

            _cbHaCols = new ComboBox { Width = 140 };
            _cbHaCols.Items.Add(new ComboBoxItem { Tag = "0", Content = Loc.T("ha_page.cols_auto") });
            _cbHaCols.Items.Add(new ComboBoxItem { Tag = "1", Content = Loc.T("ha_page.cols_1") });
            _cbHaCols.Items.Add(new ComboBoxItem { Tag = "2", Content = Loc.T("ha_page.cols_2") });
            _cbHaCols.Items.Add(new ComboBoxItem { Tag = "3", Content = Loc.T("ha_page.cols_3") });
            _cbHaCols.Items.Add(new ComboBoxItem { Tag = "4", Content = Loc.T("ha_page.cols_4") });
            _cbHaCols.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gConn, Loc.T("ha_page.cols"), _cbHaCols);

            StackPanel loadRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _lblHaStatus = new TextBlock { Text = "", FontSize = 11.5, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            Button btnLoad = MakeButton(Loc.T("ha_page.load_btn"), true);
            btnLoad.Click += delegate { LoadEntitiesFromHaAsync(); };
            loadRow.Children.Add(_lblHaStatus);
            loadRow.Children.Add(btnLoad);
            AddControlRow(gConn, Loc.T("ha_page.sync"), loadRow, true);

            sp.Children.Add(GroupLabel(Loc.T("ha_page.tiles_group")));
            StackPanel gEnt = BeginGroup(sp);
            StackPanel entInner = new StackPanel { Margin = new Thickness(12, 10, 12, 10) };

            _txtHaSearch = MakeTextBox();
            _txtHaSearch.Margin = new Thickness(0, 0, 0, 8);
            _txtHaSearch.ToolTip = Loc.T("ha_page.search_tip");
            _txtHaSearch.TextChanged += delegate { RebuildHaEntitiesPicker(); };
            entInner.Children.Add(_txtHaSearch);

            ScrollViewer sv = new ScrollViewer { Height = 210, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _haEntitiesPickerPanel = new StackPanel();
            sv.Content = _haEntitiesPickerPanel;
            entInner.Children.Add(sv);
            gEnt.Children.Add(entInner);

            return WrapScroll(sp);
        }

        private void LoadEntitiesFromHaAsync()
        {
            CollectUiIntoConfig();
            string url = _config.HaUrl;
            string token = _config.HaToken;
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(token))
            {
                _lblHaStatus.Text = Loc.T("ha_page.fill_url");
                _lblHaStatus.Foreground = StatusAmber;
                return;
            }
            _lblHaStatus.Text = Loc.T("ha_page.connecting");
            _lblHaStatus.Foreground = TextMuted;

            Task.Run(delegate
            {
                try
                {
                    List<HaEntityState> all = HomeAssistantClient.FetchAllStatesSync(url, token);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _loadedHaEntities = all;
                        _lblHaStatus.Text = Loc.F("ha_page.count_fmt", all.Count);
                        _lblHaStatus.Foreground = StatusGreen;
                        RebuildHaEntitiesPicker();
                    }));
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _lblHaStatus.Text = ex.Message;
                        _lblHaStatus.Foreground = StatusRed;
                    }));
                }
            });
        }

        private void RebuildHaEntitiesPicker()
        {
            if (_haEntitiesPickerPanel == null) return;
            _haEntitiesPickerPanel.Children.Clear();

            string filter = (_txtHaSearch != null ? _txtHaSearch.Text : "").Trim().ToLowerInvariant();
            HashSet<string> selectedSet = new HashSet<string>(_config.HaEntities, StringComparer.OrdinalIgnoreCase);

            if (_loadedHaEntities.Count == 0)
            {
                foreach (string savedId in _config.HaEntities)
                {
                    string idCopy = savedId;
                    CheckBox cb = new CheckBox { Content = savedId, IsChecked = true, Margin = new Thickness(0, 0, 0, 6) };
                    cb.Unchecked += delegate
                    {
                        _config.HaEntities.RemoveAll(delegate(string x) { return string.Equals(x, idCopy, StringComparison.OrdinalIgnoreCase); });
                        MarkDirty();
                    };
                    _haEntitiesPickerPanel.Children.Add(cb);
                }
                if (_config.HaEntities.Count == 0)
                {
                    _haEntitiesPickerPanel.Children.Add(new TextBlock { Text = Loc.T("ha_page.empty_hint"), FontSize = 11.5, Foreground = TextMuted });
                }
                return;
            }

            List<HaEntityState> ordered = new List<HaEntityState>(_loadedHaEntities);
            ordered.Sort(delegate(HaEntityState a, HaEntityState b)
            {
                bool sa = selectedSet.Contains(a.EntityId);
                bool sb = selectedSet.Contains(b.EntityId);
                if (sa != sb) return sa ? -1 : 1;
                return string.Compare(a.FriendlyName, b.FriendlyName, StringComparison.OrdinalIgnoreCase);
            });

            int shown = 0;
            foreach (HaEntityState ent in ordered)
            {
                if (!string.IsNullOrEmpty(filter) &&
                    !ent.FriendlyName.ToLowerInvariant().Contains(filter) &&
                    !ent.EntityId.ToLowerInvariant().Contains(filter)) continue;
                if (shown >= 120) break;
                shown++;

                HaEntityState item = ent;
                bool isSel = selectedSet.Contains(item.EntityId);
                Border row = new Border
                {
                    Background = isSel ? BgControl : Brushes.Transparent,
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(6, 4, 8, 4),
                    Margin = new Thickness(0, 0, 0, 2)
                };

                DockPanel dp = new DockPanel { LastChildFill = true };
                TextBlock val = new TextBlock { Text = item.DisplayValue, FontSize = 11, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(val, Dock.Right);
                dp.Children.Add(val);

                CheckBox cb = new CheckBox { Content = string.Format("{0}  ({1})", item.FriendlyName, item.EntityId), IsChecked = isSel, VerticalAlignment = VerticalAlignment.Center };
                cb.Checked += delegate
                {
                    if (!_config.HaEntities.Exists(delegate(string x) { return string.Equals(x, item.EntityId, StringComparison.OrdinalIgnoreCase); }))
                        _config.HaEntities.Add(item.EntityId);
                    MarkDirty();
                };
                cb.Unchecked += delegate
                {
                    _config.HaEntities.RemoveAll(delegate(string x) { return string.Equals(x, item.EntityId, StringComparison.OrdinalIgnoreCase); });
                    MarkDirty();
                };
                dp.Children.Add(cb);
                row.Child = dp;
                _haEntitiesPickerPanel.Children.Add(row);
            }
        }

        // === PAGE 6: DISPLAYS ===
        private UIElement BuildDisplaysPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("disp_page.title")));

            sp.Children.Add(GroupLabel(Loc.T("disp_page.select_group")));
            StackPanel g = BeginGroup(sp);
            _cbSnowblind = new ComboBox { Width = 250 };
            _cbSnowblind.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(g, Loc.T("disp_page.snowblind"), _cbSnowblind);

            _cbFallback = new ComboBox { Width = 250 };
            _cbFallback.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(g, Loc.T("disp_page.fallback"), _cbFallback);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal };
            Button btnId = MakeButton(Loc.T("disp_page.identify"), true);
            btnId.Margin = new Thickness(0, 0, 6, 0);
            btnId.Click += delegate { IdentifyMonitors(); };
            Button btnRel = MakeButton(Loc.T("disp_page.refresh"), false);
            btnRel.Click += delegate { PopulateMonitors(); };
            btns.Children.Add(btnId);
            btns.Children.Add(btnRel);
            AddControlRow(g, Loc.T("disp_page.actions"), btns, true);

            sp.Children.Add(GroupLabel(Loc.T("disp_page.color_group")));
            StackPanel gCol = BeginGroup(sp);
            _chkColorEnable = AddSwitchRow(gCol, Loc.T("disp_page.color_enable"));

            _slBright = new Slider { Minimum = -50, Maximum = 50, TickFrequency = 2, IsSnapToTickEnabled = true, Width = 190 };
            _lblBright = AddSliderRow(gCol, Loc.T("disp_page.brightness"), _slBright, "+10 %");
            _slBright.ValueChanged += delegate { _lblBright.Text = FormatSignedPct(_slBright.Value); if (!_loading) MarkDirty(); };

            _slContrast = new Slider { Minimum = -50, Maximum = 100, TickFrequency = 2, IsSnapToTickEnabled = true, Width = 190 };
            _lblContrast = AddSliderRow(gCol, Loc.T("disp_page.contrast"), _slContrast, "+32 %");
            _slContrast.ValueChanged += delegate { _lblContrast.Text = FormatSignedPct(_slContrast.Value); if (!_loading) MarkDirty(); };

            _slGamma = new Slider { Minimum = 0.50, Maximum = 2.50, TickFrequency = 0.05, IsSnapToTickEnabled = true, Width = 190 };
            _lblGamma = AddSliderRow(gCol, Loc.T("disp_page.gamma"), _slGamma, "1.25");
            _slGamma.ValueChanged += delegate { _lblGamma.Text = _slGamma.Value.ToString("0.00", CultureInfo.InvariantCulture); if (!_loading) MarkDirty(); };

            StackPanel colPresets = new StackPanel { Orientation = Orientation.Horizontal };
            Button btnOpt = MakeButton(Loc.T("disp_page.preset_opt"), true);
            btnOpt.Margin = new Thickness(0, 0, 6, 0);
            btnOpt.Click += delegate
            {
                _config.ApplySnowblindOptimalColor();
                _loading = true;
                _chkColorEnable.IsChecked = _config.EnableDisplayColor;
                _slBright.Value = _config.DisplayBrightness; _lblBright.Text = FormatSignedPct(_config.DisplayBrightness);
                _slContrast.Value = _config.DisplayContrast; _lblContrast.Text = FormatSignedPct(_config.DisplayContrast);
                _slGamma.Value = _config.DisplayGamma; _lblGamma.Text = _config.DisplayGamma.ToString("0.00", CultureInfo.InvariantCulture);
                _loading = false;
                MarkDirty();
            };
            Button btnResetCol = MakeButton(Loc.T("disp_page.preset_reset"), false);
            btnResetCol.Click += delegate
            {
                _config.ResetDisplayColor();
                _loading = true;
                _chkColorEnable.IsChecked = false;
                _slBright.Value = 0; _lblBright.Text = "0 %";
                _slContrast.Value = 0; _lblContrast.Text = "0 %";
                _slGamma.Value = 1.0; _lblGamma.Text = "1.00";
                _loading = false;
                MarkDirty();
            };
            colPresets.Children.Add(btnOpt);
            colPresets.Children.Add(btnResetCol);
            AddControlRow(gCol, Loc.T("disp_page.preset_row"), colPresets, true);

            sp.Children.Add(GroupLabel(Loc.T("disp_page.nl_group")));
            StackPanel gNl = BeginGroup(sp);

            _lblNlState = new TextBlock { Text = "—", FontSize = 12, Foreground = TextMuted, VerticalAlignment = VerticalAlignment.Center };
            AddControlRow(gNl, Loc.T("disp_page.nl_status"), _lblNlState);

            _chkAntiNl = AddSwitchRow(gNl, Loc.T("disp_page.nl_enable"));
            _chkAntiNlAuto = AddSwitchRow(gNl, Loc.T("disp_page.nl_auto"));

            _slAntiNlStrength = new Slider { Minimum = 0, Maximum = 100, TickFrequency = 5, IsSnapToTickEnabled = true, Width = 190 };
            _lblAntiNlStrength = AddSliderRow(gNl, Loc.T("disp_page.nl_strength"), _slAntiNlStrength, "70 %", true);
            _slAntiNlStrength.ValueChanged += delegate { _lblAntiNlStrength.Text = Math.Round(_slAntiNlStrength.Value) + " %"; if (!_loading) MarkDirty(); };

            return WrapScroll(sp);
        }

        private static string FormatSignedPct(double v)
        {
            int n = (int)Math.Round(v);
            return n > 0 ? ("+" + n + " %") : (n + " %");
        }

        // === PAGE 7: MOUSE & WINDOWS ===
        private UIElement BuildProtectionPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("prot_page.title")));

            sp.Children.Add(GroupLabel(Loc.T("prot_page.mouse_group")));
            StackPanel gM = BeginGroup(sp);
            _chkMouseBarrier = AddSwitchRow(gM, Loc.T("prot_page.barrier"));

            _cbUnlockKey = new ComboBox { Width = 120 };
            _cbUnlockKey.Items.Add("Alt");
            _cbUnlockKey.Items.Add("Ctrl");
            _cbUnlockKey.Items.Add("Shift");
            _cbUnlockKey.Items.Add("AltCtrl");
            _cbUnlockKey.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gM, Loc.T("prot_page.unlock_key"), _cbUnlockKey);

            _chkShowUnlock = AddSwitchRow(gM, Loc.T("prot_page.unlock_pill"));
            _chkCursorHighlight = AddSwitchRow(gM, Loc.T("prot_page.inv_cursor"));

            _cbCursorStyle = new ComboBox { Width = 225 };
            _cbCursorStyle.Items.Add(new ComboBoxItem { Tag = "ContrastRing", Content = Loc.T("prot_page.cursor_ring") });
            _cbCursorStyle.Items.Add(new ComboBoxItem { Tag = "Spotlight", Content = Loc.T("prot_page.cursor_halo") });
            _cbCursorStyle.Items.Add(new ComboBoxItem { Tag = "Crosshair", Content = Loc.T("prot_page.cursor_cross") });
            _cbCursorStyle.SelectionChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gM, Loc.T("prot_page.cursor_style"), _cbCursorStyle);

            _slCursorSize = new Slider { Minimum = 32, Maximum = 96, TickFrequency = 4, IsSnapToTickEnabled = true, Width = 180 };
            _lblCursorSize = AddSliderRow(gM, Loc.T("prot_page.cursor_size"), _slCursorSize, "44 px", true);
            _slCursorSize.ValueChanged += delegate { _lblCursorSize.Text = Math.Round(_slCursorSize.Value) + " px"; if (!_loading) MarkDirty(); };

            sp.Children.Add(GroupLabel(Loc.T("prot_page.win_group")));
            StackPanel gW = BeginGroup(sp);
            _chkBlockWindows = AddSwitchRow(gW, Loc.T("prot_page.block_win"));

            _txtWhitelist = MakeTextBox();
            _txtWhitelist.Width = 260;
            _txtWhitelist.TextChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gW, Loc.T("prot_page.whitelist"), _txtWhitelist);

            StackPanel logInner = new StackPanel { Margin = new Thickness(12, 8, 12, 10) };
            _lblBlockedStats = new TextBlock { Text = Loc.F("prot_page.blocked_count", 0), FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 5) };
            _lstRecentBlocked = new ListBox { Height = 82, Background = BgControl, Foreground = TextMain, BorderBrush = LineBrush, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 6) };
            Button btnAddWl = MakeButton(Loc.T("prot_page.add_wl"), false);
            btnAddWl.HorizontalAlignment = HorizontalAlignment.Left;
            btnAddWl.Click += delegate
            {
                string sel = _lstRecentBlocked.SelectedItem as string;
                if (string.IsNullOrEmpty(sel)) return;
                int p1 = sel.IndexOf(']');
                int p2 = sel.IndexOf(" — ");
                if (p1 >= 0 && p2 > p1)
                {
                    string proc = sel.Substring(p1 + 1, p2 - p1 - 1).Trim();
                    if (!string.IsNullOrEmpty(proc) && !_txtWhitelist.Text.ToLowerInvariant().Contains(proc.ToLowerInvariant()))
                    {
                        _txtWhitelist.Text = string.IsNullOrWhiteSpace(_txtWhitelist.Text) ? proc : (_txtWhitelist.Text.Trim() + ", " + proc);
                        MarkDirty();
                    }
                }
            };
            logInner.Children.Add(_lblBlockedStats);
            logInner.Children.Add(_lstRecentBlocked);
            logInner.Children.Add(btnAddWl);
            gW.Children.Add(logInner);

            return WrapScroll(sp);
        }

        // === PAGE 8: CONNECTION & ABOUT ===
        private UIElement BuildConnectionAndAboutPage()
        {
            StackPanel sp = new StackPanel();
            sp.Children.Add(PageTitle(Loc.T("nav.about")));

            sp.Children.Add(GroupLabel(Loc.T("conn_page.chrome_group")));
            StackPanel gC = BeginGroup(sp);

            StackPanel stPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _connDot = new Ellipse { Width = 8, Height = 8, Fill = StatusRed, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            _lblConnStatus = new TextBlock { Text = Loc.T("conn_page.disconnected"), FontSize = 12, Foreground = TextMain };
            stPanel.Children.Add(_connDot);
            stPanel.Children.Add(_lblConnStatus);
            AddControlRow(gC, Loc.T("conn_page.ext_status"), stPanel);

            StackPanel extBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button btnExt = MakeButton(Loc.T("conn_page.ext_folder"), true);
            btnExt.Margin = new Thickness(0, 0, 6, 0);
            btnExt.Click += delegate { try { if (Directory.Exists(_extensionDir)) Process.Start("explorer.exe", "\"" + _extensionDir + "\""); } catch { } };
            Button btnYtm = MakeButton("YouTube Music", false);
            btnYtm.Click += delegate { try { Process.Start("https://music.youtube.com"); } catch { } };
            extBtns.Children.Add(btnExt);
            extBtns.Children.Add(btnYtm);
            AddControlRow(gC, Loc.T("conn_page.ext_hint"), extBtns);

            _txtPort = MakeTextBox();
            _txtPort.Width = 90;
            _txtPort.TextChanged += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(gC, Loc.T("conn_page.ws_port"), _txtPort, true);

            sp.Children.Add(GroupLabel(Loc.T("about_page.title")));
            StackPanel gInfo = BeginGroup(sp);
            AddControlRow(gInfo, Loc.T("about_page.app"), new TextBlock { Text = UpdateManager.AppName + "  v" + UpdateManager.CurrentVersion, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = TextMain });
            AddControlRow(gInfo, Loc.T("about_page.author"), new TextBlock { Text = "by " + UpdateManager.Author, FontSize = 12.5, Foreground = TextMain });
            AddControlRow(gInfo, Loc.T("about_page.web"), MakeLinkButton("bojler.org", UpdateManager.WebsiteUrl));
            AddControlRow(gInfo, Loc.T("about_page.repo"), MakeLinkButton("github.com/Jendys777/panelTrigger", UpdateManager.RepoUrl), true);

            sp.Children.Add(GroupLabel(Loc.T("about_page.upd_group")));
            StackPanel gUp = BeginGroup(sp);

            _chkAutoUpdate = AddSwitchRow(gUp, Loc.T("about_page.upd_auto"));

            StackPanel upActions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnCheckUpdate = MakeButton(Loc.T("about_page.upd_check"), true);
            _btnCheckUpdate.Click += delegate { RunUpdateCheckAsync(); };

            _btnInstallUpdate = MakeButton(Loc.T("about_page.upd_install"), true);
            _btnInstallUpdate.Margin = new Thickness(6, 0, 0, 0);
            _btnInstallUpdate.Visibility = Visibility.Collapsed;
            _btnInstallUpdate.Click += delegate { RunInstallUpdateAsync(); };

            _btnOpenRelease = MakeButton("GitHub Releases", false);
            _btnOpenRelease.Margin = new Thickness(6, 0, 0, 0);
            _btnOpenRelease.Click += delegate
            {
                string url = (_lastUpdateResult != null && !string.IsNullOrEmpty(_lastUpdateResult.ReleasePageUrl))
                    ? _lastUpdateResult.ReleasePageUrl
                    : (UpdateManager.RepoUrl + "/releases");
                try { Process.Start(url); } catch { }
            };

            upActions.Children.Add(_btnCheckUpdate);
            upActions.Children.Add(_btnInstallUpdate);
            upActions.Children.Add(_btnOpenRelease);
            AddControlRow(gUp, Loc.T("about_page.upd_mgr"), upActions);

            StackPanel notesWrap = new StackPanel { Margin = new Thickness(12, 8, 12, 10) };
            _lblUpdateStatus = new TextBlock { Text = Loc.F("about_page.upd_cur", UpdateManager.CurrentVersion), FontSize = 12, Foreground = TextMuted };
            _lblReleaseNotes = new TextBlock { Text = "", FontSize = 11.5, Foreground = TextMuted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
            notesWrap.Children.Add(_lblUpdateStatus);
            notesWrap.Children.Add(_lblReleaseNotes);
            gUp.Children.Add(notesWrap);

            return WrapScroll(sp);
        }

        private void RunUpdateCheckAsync()
        {
            _btnCheckUpdate.IsEnabled = false;
            _lblUpdateStatus.Text = Loc.T("about_page.upd_checking");
            _lblUpdateStatus.Foreground = TextMuted;

            Task.Run(delegate
            {
                UpdateCheckResult res = UpdateManager.CheckForUpdatesSync();
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _btnCheckUpdate.IsEnabled = true;
                    _lastUpdateResult = res;
                    ApplyUpdateResultToUi(res);
                }));
            });
        }

        private void ApplyUpdateResultToUi(UpdateCheckResult res)
        {
            if (res == null) return;
            if (!res.Success)
            {
                _lblUpdateStatus.Text = Loc.F("about_page.upd_failed", res.ErrorMessage);
                _lblUpdateStatus.Foreground = StatusRed;
                _btnInstallUpdate.Visibility = Visibility.Collapsed;
                _lblReleaseNotes.Visibility = Visibility.Collapsed;
                return;
            }

            if (res.UpdateAvailable)
            {
                _lblUpdateStatus.Text = Loc.F("about_page.upd_avail", res.LatestVersion, res.CurrentVersion);
                _lblUpdateStatus.Foreground = StatusGreen;
                _btnInstallUpdate.Visibility = !string.IsNullOrEmpty(res.DownloadExeUrl) ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                _lblUpdateStatus.Text = Loc.F("about_page.upd_latest", res.CurrentVersion);
                _lblUpdateStatus.Foreground = TextMain;
                _btnInstallUpdate.Visibility = Visibility.Collapsed;
            }

            if (!string.IsNullOrWhiteSpace(res.ReleaseNotes))
            {
                _lblReleaseNotes.Text = res.ReleaseNotes.Trim();
                _lblReleaseNotes.Visibility = Visibility.Visible;
            }
            else
            {
                _lblReleaseNotes.Visibility = Visibility.Collapsed;
            }
        }

        private void RunInstallUpdateAsync()
        {
            if (_lastUpdateResult == null || string.IsNullOrEmpty(_lastUpdateResult.DownloadExeUrl)) return;
            _btnInstallUpdate.IsEnabled = false;
            _lblUpdateStatus.Text = Loc.T("about_page.upd_downloading");
            _lblUpdateStatus.Foreground = StatusAmber;

            UpdateManager.DownloadAndInstallUpdateAsync(_lastUpdateResult.DownloadExeUrl).ContinueWith(delegate(Task<string> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    string res = t.Result;
                    if (res == "OK")
                    {
                        _lblUpdateStatus.Text = Loc.T("about_page.upd_restarting");
                        _lblUpdateStatus.Foreground = StatusGreen;
                        Application.Current.Shutdown();
                    }
                    else
                    {
                        _btnInstallUpdate.IsEnabled = true;
                        _lblUpdateStatus.Text = res;
                        _lblUpdateStatus.Foreground = StatusRed;
                    }
                }));
            });
        }

        // --- STRUCTURED NATIVE UI BUILDERS ---

        private static ScrollViewer WrapScroll(UIElement content)
        {
            return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 8, 0) };
        }

        private static TextBlock PageTitle(string title)
        {
            return new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = TextMain, Margin = new Thickness(0, 0, 0, 14) };
        }

        private static TextBlock GroupLabel(string text)
        {
            return new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = TextMuted, Margin = new Thickness(2, 2, 0, 6) };
        }

        private static StackPanel BeginGroup(StackPanel parent)
        {
            Border b = new Border
            {
                Background = BgGroup,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Margin = new Thickness(0, 0, 0, 14)
            };
            StackPanel sp = new StackPanel();
            b.Child = sp;
            parent.Children.Add(b);
            return sp;
        }

        private static void AddControlRow(StackPanel group, string label, UIElement control, bool isLast = false)
        {
            Border row = new Border
            {
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(0, 0, 0, isLast ? 0 : 1),
                Padding = new Thickness(12, 9, 12, 9)
            };
            DockPanel dp = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(control, Dock.Right);
            dp.Children.Add(control);
            dp.Children.Add(new TextBlock { Text = label, FontSize = 12.5, Foreground = TextMain, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
            row.Child = dp;
            group.Children.Add(row);
        }

        private CheckBox AddSwitchRow(StackPanel group, string label, bool isLast = false)
        {
            CheckBox cb = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
            cb.Checked += delegate { if (!_loading) MarkDirty(); };
            cb.Unchecked += delegate { if (!_loading) MarkDirty(); };
            AddControlRow(group, label, cb, isLast);
            return cb;
        }

        private static TextBlock AddSliderRow(StackPanel group, string label, Slider slider, string initialVal, bool isLast = false)
        {
            StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock valTxt = new TextBlock { Text = initialVal, FontSize = 12, Foreground = TextMuted, Width = 52, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            right.Children.Add(valTxt);
            right.Children.Add(slider);
            AddControlRow(group, label, right, isLast);
            return valTxt;
        }

        private static TextBox MakeTextBox()
        {
            return new TextBox
            {
                Background = BgControl,
                Foreground = TextMain,
                CaretBrush = TextMain,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 12
            };
        }

        private static Button MakeButton(string text, bool primary)
        {
            Button b = new Button
            {
                Content = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Background = primary ? PrimaryBtnBg : BgControl,
                Foreground = primary ? PrimaryBtnFg : TextMain,
                BorderBrush = primary ? PrimaryBtnBg : LineBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(13, 6, 13, 6),
                Cursor = Cursors.Hand
            };
            ApplyButtonTemplate(b, 5, primary ? new SolidColorBrush(Color.FromRgb(214, 214, 224)) : BgHover);
            return b;
        }

        private static Button MakeLinkButton(string text, string url)
        {
            Button b = new Button
            {
                Content = text,
                FontSize = 12.5,
                Foreground = TextMain,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Cursor = Cursors.Hand
            };
            TextBlock tb = new TextBlock { Text = text, TextDecorations = TextDecorations.Underline, Foreground = TextMain };
            b.Content = tb;
            ApplyButtonTemplate(b, 3, Brushes.Transparent);
            b.Click += delegate { try { Process.Start(url); } catch { } };
            return b;
        }

        private static void ApplyButtonTemplate(Button btn, double radius, Brush hoverBg)
        {
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Button.HorizontalContentAlignmentProperty));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger h = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            h.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            tpl.Triggers.Add(h);

            Trigger p = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            p.Setters.Add(new Setter(UIElement.OpacityProperty, 0.75));
            tpl.Triggers.Add(p);

            btn.Template = tpl;
        }

        // --- LOAD / SAVE ---

        private void PopulateMonitors()
        {
            _loading = true;
            _monitors = MonitorHelper.GetMonitors();
            _cbSnowblind.Items.Clear();
            _cbFallback.Items.Clear();

            MonitorEntry resolvedSnow = MonitorHelper.ResolveSnowblindMonitor(_config);
            MonitorEntry resolvedFb = MonitorHelper.ResolveFallbackMonitor(_config, resolvedSnow);

            int snowIdx = 0, fbIdx = 0;
            for (int i = 0; i < _monitors.Count; i++)
            {
                MonitorEntry m = _monitors[i];
                _cbSnowblind.Items.Add(m);
                _cbFallback.Items.Add(m);
                if (resolvedSnow != null && m.DeviceName == resolvedSnow.DeviceName) snowIdx = i;
                if (resolvedFb != null && m.DeviceName == resolvedFb.DeviceName) fbIdx = i;
            }
            if (_monitors.Count > 0)
            {
                _cbSnowblind.SelectedIndex = snowIdx;
                _cbFallback.SelectedIndex = fbIdx;
            }
            _loading = false;
        }

        private void LoadValues()
        {
            _loading = true;
            PopulateMonitors();
            _loading = true;

            SelectComboTag(_cbLanguage, _config.Language ?? "cs");
            PopulateUserPresetsCombo(null);
            RebuildCustomThemeCards();
            UpdateThemeHighlights();
            LoadActiveThemeControls();

            _chkCssEnable.IsChecked = _config.EnableCustomCss;
            PopulateCssFilesCombo();
            _txtCssInline.Text = _config.CustomCssInline ?? "";

            _chkOverlayVisible.IsChecked = _config.OverlayVisible;
            _chkShowArt.IsChecked = _config.ShowAlbumArt;
            _chkSidebarPlaylists.IsChecked = _config.SidebarAlwaysShowPlaylists;
            _chkAlwaysOnTop.IsChecked = _config.AlwaysOnTop;
            _chkCoverTaskbar.IsChecked = _config.CoverTaskbar;
            _chkNoActivate.IsChecked = _config.NoActivateOverlay;

            _slScale.Value = _config.UiScale;
            _lblScale.Text = Math.Round(_config.UiScale * 100) + " %";
            _slOverlayOpacity.Value = _config.OverlayOpacity;
            _lblOverlayOpacity.Text = Math.Round(_config.OverlayOpacity * 100) + " %";

            _chkColorEnable.IsChecked = _config.EnableDisplayColor;
            _slBright.Value = _config.DisplayBrightness;
            _lblBright.Text = FormatSignedPct(_config.DisplayBrightness);
            _slContrast.Value = _config.DisplayContrast;
            _lblContrast.Text = FormatSignedPct(_config.DisplayContrast);
            _slGamma.Value = _config.DisplayGamma;
            _lblGamma.Text = _config.DisplayGamma.ToString("0.00", CultureInfo.InvariantCulture);
            _chkAntiNl.IsChecked = _config.EnableAntiNightLight;
            _chkAntiNlAuto.IsChecked = _config.AntiNightLightAutoOnly;
            _slAntiNlStrength.Value = _config.AntiNightLightStrength;
            _lblAntiNlStrength.Text = Math.Round(_config.AntiNightLightStrength) + " %";

            RebuildWidgetsManagerList();
            UpdateEditModeButtonText();

            _chkHwCpu.IsChecked = _config.HwShowCpu;
            _chkHwGpu.IsChecked = _config.HwShowGpu;
            _chkHwRam.IsChecked = _config.HwShowRam;
            _chkHwVram.IsChecked = _config.HwShowVram;
            _chkClockSec.IsChecked = _config.ClockShowSeconds;
            _chkClockDate.IsChecked = _config.ClockShowDate;

            SelectComboTag(_cbVizStyle, _config.AudioVizStyle);
            _chkVizAutoBars.IsChecked = (_config.AudioVizAutoBars != false);
            _slVizBars.Value = _config.AudioVizBars;
            _lblVizBars.Text = _config.AudioVizBars.ToString();
            _chkVizPeakAccent.IsChecked = _config.AudioVizPeakAccent;
            _txtVizPeakColor.Text = _config.AudioVizPeakColorHex ?? "#FF3056";
            _chkVizTransparent.IsChecked = _config.AudioVizTransparentBg;
            _txtNoteTitle.Text = _config.CustomNoteTitle ?? "";
            _txtNoteBody.Text = _config.CustomNoteBody ?? "";

            _chkHaEnabled.IsChecked = _config.IsWidgetEnabled("HomeAssistant");
            _txtHaUrl.Text = _config.HaUrl ?? "http://10.0.0.28:8123";
            _txtHaToken.Text = _config.HaToken ?? "";
            SelectComboTag(_cbHaCols, _config.HaTileColumns.ToString());
            RebuildHaEntitiesPicker();

            _chkMouseBarrier.IsChecked = _config.EnableMouseBarrier;
            _cbUnlockKey.SelectedItem = _config.MouseUnlockKey;
            if (_cbUnlockKey.SelectedIndex < 0) _cbUnlockKey.SelectedIndex = 0;
            _chkShowUnlock.IsChecked = _config.ShowUnlockIndicator;
            _chkCursorHighlight.IsChecked = _config.EnableCursorHighlight;
            SelectComboTag(_cbCursorStyle, _config.CursorHighlightStyle);
            _slCursorSize.Value = _config.CursorHighlightSize;
            _lblCursorSize.Text = Math.Round(_config.CursorHighlightSize) + " px";

            _chkBlockWindows.IsChecked = _config.EnableWindowBlocker;
            _txtWhitelist.Text = string.Join(", ", _config.WhitelistedProcesses.ToArray());

            _txtPort.Text = _config.WebSocketPort.ToString();
            _chkStartup.IsChecked = _config.StartWithWindows;
            _chkAutoUpdate.IsChecked = _config.CheckUpdatesOnStartup;

            _loading = false;
            UpdateLivePreviewCard();
            UpdateCssStatusLabel();
            RefreshLiveStatus();
        }

        private void PopulateUserPresetsCombo(string selectName)
        {
            if (_cbUserPresets == null) return;
            _cbUserPresets.Items.Clear();
            List<string> names = PresetManager.ListPresetNames();
            if (names.Count == 0)
            {
                _cbUserPresets.Items.Add(new ComboBoxItem { Tag = "", Content = Loc.T("preset.empty") });
                _cbUserPresets.SelectedIndex = 0;
                return;
            }
            foreach (string n in names)
            {
                _cbUserPresets.Items.Add(new ComboBoxItem { Tag = n, Content = n });
            }
            if (!string.IsNullOrEmpty(selectName))
                SelectComboTag(_cbUserPresets, selectName);
            else
                _cbUserPresets.SelectedIndex = 0;
        }

        private void ShowPresetStatus(string text, Brush color)
        {
            if (_lblPresetStatus == null) return;
            _lblPresetStatus.Text = text;
            _lblPresetStatus.Foreground = color;
            _lblPresetStatus.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void SaveUserPreset()
        {
            string rawName = (_txtPresetName != null ? _txtPresetName.Text : "").Trim();
            if (string.IsNullOrWhiteSpace(rawName))
            {
                ShowPresetStatus(Loc.T("preset.name_required"), StatusAmber);
                return;
            }
            CollectUiIntoConfig();
            string saved;
            if (PresetManager.SavePreset(rawName, _config, out saved))
            {
                _selectedCustomThemeName = saved;
                PopulateUserPresetsCombo(saved);
                RebuildCustomThemeCards();
                ShowPresetStatus(Loc.F("preset.saved_msg", saved), StatusGreen);
            }
        }

        private void LoadSelectedUserPreset()
        {
            string sel = GetSelectedTag(_cbUserPresets, "");
            if (string.IsNullOrEmpty(sel)) return;
            if (PresetManager.LoadPresetIntoConfig(sel, _config))
            {
                _selectedCustomThemeName = sel;
                _editingThemeId = _config.Theme;
                LoadValues();
                PopulateUserPresetsCombo(sel);
                RebuildCustomThemeCards();
                if (_txtPresetName != null) _txtPresetName.Text = sel;
                MarkDirty();
                ShowPresetStatus(Loc.F("preset.loaded_msg", sel), StatusGreen);
            }
        }

        private void DeleteSelectedUserPreset()
        {
            string sel = GetSelectedTag(_cbUserPresets, "");
            if (string.IsNullOrEmpty(sel)) return;
            if (PresetManager.DeletePreset(sel))
            {
                if (string.Equals(_selectedCustomThemeName, sel, StringComparison.OrdinalIgnoreCase))
                    _selectedCustomThemeName = "";
                PopulateUserPresetsCombo(null);
                RebuildCustomThemeCards();
                ShowPresetStatus(Loc.F("preset.deleted_msg", sel), TextMuted);
            }
        }

        private static void SelectComboTag(ComboBox cb, string tag)
        {
            foreach (object obj in cb.Items)
            {
                ComboBoxItem item = obj as ComboBoxItem;
                if (item != null && string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                {
                    cb.SelectedItem = item;
                    return;
                }
            }
            if (cb.Items.Count > 0) cb.SelectedIndex = 0;
        }

        private static string GetSelectedTag(ComboBox cb, string fallback)
        {
            ComboBoxItem item = cb.SelectedItem as ComboBoxItem;
            return (item != null && item.Tag != null) ? item.Tag.ToString() : fallback;
        }

        private void MarkDirty()
        {
            CollectUiIntoConfig();
            _isDirty = true;
            if (_btnFooterApply != null)
            {
                _btnFooterApply.IsEnabled = true;
                _btnFooterApply.Opacity = 1.0;
            }
            if (_lblFooterStatus != null)
            {
                _lblFooterStatus.Text = Loc.T("app.unsaved");
                _lblFooterStatus.Foreground = StatusAmber;
            }
            if (_cssOverrideBanner != null)
                _cssOverrideBanner.Visibility = _config.EnableCustomCss ? Visibility.Visible : Visibility.Collapsed;
            UpdateLivePreviewCard();
            UpdateCssStatusLabel();
        }

        private void ApplyAndCommit(bool keepOpen)
        {
            string prevLang = Loc.Language;
            CollectUiIntoConfig();

            Loc.Language = _config.Language;
            _config.Save();
            if (_onConfigChanged != null) _onConfigChanged();

            CaptureSnapshot();
            _isDirty = false;

            if (keepOpen)
            {
                if (!string.Equals(prevLang, _config.Language, StringComparison.OrdinalIgnoreCase))
                {
                    RebuildAllUi();
                }
                if (_btnFooterApply != null)
                {
                    _btnFooterApply.IsEnabled = false;
                    _btnFooterApply.Opacity = 0.55;
                }
                if (_cssOverrideBanner != null)
                    _cssOverrideBanner.Visibility = _config.EnableCustomCss ? Visibility.Visible : Visibility.Collapsed;
                UpdateLivePreviewCard();
                UpdateCssStatusLabel();
                FlashFooterStatus(Loc.T("app.applied"));
            }
        }

        private void CollectUiIntoConfig()
        {
            _config.Language = GetSelectedTag(_cbLanguage, _config.Language ?? "cs");

            if (_cbSnowblind.SelectedItem is MonitorEntry) _config.SnowblindMonitorDevice = ((MonitorEntry)_cbSnowblind.SelectedItem).DeviceName;
            if (_cbFallback.SelectedItem is MonitorEntry) _config.FallbackMonitorDevice = ((MonitorEntry)_cbFallback.SelectedItem).DeviceName;

            // Collect Per-Theme overrides into the active theme's config slot (in-memory only until Apply/OK)
            ThemeOverrideConfig ts = _config.GetThemeSettings(_editingThemeId ?? _config.Theme);
            ts.BorderThickness = _slBorderWidth.Value;
            ts.BorderOpacity = _slBorderOpacity.Value;
            ts.BorderColorHex = (_txtBorderColor.Text ?? "").Trim();
            ts.CornerRadius = _slThemeRadius.Value;
            ts.CardPadding = _slThemePadding.Value;
            ts.CardOpacity = _slThemeCardOpacity.Value;
            ts.CardBgHex = (_txtThemeBgColor.Text ?? "").Trim();
            ts.AccentColorHex = (_txtThemeAccentColor.Text ?? "").Trim();
            ts.TextColorHex = (_txtThemeTextColor.Text ?? "").Trim();
            ts.TextWeight = GetSelectedTag(_cbThemeTextWeight, "");
            ts.EnableShadow = _chkThemeShadow.IsChecked == true;
            ts.ShadowBlur = _slThemeShadowBlur.Value;

            // Collect Custom CSS
            _config.EnableCustomCss = _chkCssEnable.IsChecked == true;
            _config.CustomCssFile = GetSelectedTag(_cbCssFile, "");
            _config.CustomCssInline = _txtCssInline.Text ?? "";

            _config.OverlayVisible = _chkOverlayVisible.IsChecked == true;
            _config.ShowAlbumArt = _chkShowArt.IsChecked == true;
            _config.SidebarAlwaysShowPlaylists = _chkSidebarPlaylists.IsChecked == true;
            _config.AlwaysOnTop = _chkAlwaysOnTop.IsChecked == true;
            _config.CoverTaskbar = _chkCoverTaskbar.IsChecked == true;
            _config.NoActivateOverlay = _chkNoActivate.IsChecked == true;
            _config.UiScale = _slScale.Value;
            _config.OverlayOpacity = _slOverlayOpacity.Value;

            _config.EnableDisplayColor = _chkColorEnable.IsChecked == true;
            _config.DisplayBrightness = _slBright.Value;
            _config.DisplayContrast = _slContrast.Value;
            _config.DisplayGamma = _slGamma.Value;
            _config.EnableAntiNightLight = _chkAntiNl.IsChecked == true;
            _config.AntiNightLightAutoOnly = _chkAntiNlAuto.IsChecked == true;
            _config.AntiNightLightStrength = _slAntiNlStrength.Value;

            _config.HwShowCpu = _chkHwCpu.IsChecked == true;
            _config.HwShowGpu = _chkHwGpu.IsChecked == true;
            _config.HwShowRam = _chkHwRam.IsChecked == true;
            _config.HwShowVram = _chkHwVram.IsChecked == true;
            _config.ClockShowSeconds = _chkClockSec.IsChecked == true;
            _config.ClockShowDate = _chkClockDate.IsChecked == true;
            _config.AudioVizStyle = GetSelectedTag(_cbVizStyle, "BottomBars");
            _config.AudioVizAutoBars = _chkVizAutoBars.IsChecked == true;
            _config.AudioVizBars = (int)Math.Round(_slVizBars.Value);
            _config.AudioVizPeakAccent = _chkVizPeakAccent.IsChecked == true;
            _config.AudioVizPeakColorHex = (_txtVizPeakColor.Text ?? "#FF3056").Trim();
            _config.AudioVizTransparentBg = _chkVizTransparent.IsChecked == true;
            _config.CustomNoteTitle = _txtNoteTitle.Text ?? "";
            _config.CustomNoteBody = _txtNoteBody.Text ?? "";

            _config.HaUrl = _txtHaUrl.Text ?? "http://10.0.0.28:8123";
            _config.HaToken = _txtHaToken.Text ?? "";
            int haCols;
            if (int.TryParse(GetSelectedTag(_cbHaCols, "0"), out haCols)) _config.HaTileColumns = haCols;

            _config.EnableMouseBarrier = _chkMouseBarrier.IsChecked == true;
            _config.MouseUnlockKey = _cbUnlockKey.SelectedItem != null ? _cbUnlockKey.SelectedItem.ToString() : "Alt";
            _config.ShowUnlockIndicator = _chkShowUnlock.IsChecked == true;
            _config.EnableCursorHighlight = _chkCursorHighlight.IsChecked == true;
            _config.CursorHighlightStyle = GetSelectedTag(_cbCursorStyle, "ContrastRing");
            _config.CursorHighlightSize = _slCursorSize.Value;

            _config.EnableWindowBlocker = _chkBlockWindows.IsChecked == true;
            List<string> wl = new List<string>();
            if (!string.IsNullOrWhiteSpace(_txtWhitelist.Text))
            {
                foreach (string part in _txtWhitelist.Text.Split(new char[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string trimmed = part.Trim();
                    if (!string.IsNullOrEmpty(trimmed)) wl.Add(trimmed);
                }
            }
            _config.WhitelistedProcesses = wl;

            int port;
            if (int.TryParse(_txtPort.Text.Trim(), out port) && port >= 1024 && port <= 65535) _config.WebSocketPort = port;
            _config.StartWithWindows = _chkStartup.IsChecked == true;
            _config.CheckUpdatesOnStartup = _chkAutoUpdate.IsChecked == true;
        }

        private void FlashFooterStatus(string msg)
        {
            if (_lblFooterStatus == null) return;
            string orig = "panelTrigger v" + UpdateManager.CurrentVersion + "  •  by " + UpdateManager.Author;
            _lblFooterStatus.Text = msg;
            _lblFooterStatus.Foreground = StatusGreen;
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            t.Tick += delegate
            {
                t.Stop();
                _lblFooterStatus.Text = orig;
                _lblFooterStatus.Foreground = TextMuted;
            };
            t.Start();
        }

        private void RefreshLiveStatus()
        {
            UpdateEditModeButtonText();

            bool nlOn = DisplayColorManager.DetectWindowsNightLight();
            _lblNlState.Text = nlOn ? Loc.T("disp_page.nl_on") : Loc.T("disp_page.nl_off");
            _lblNlState.Foreground = nlOn ? StatusAmber : TextMuted;

            if (_bridge != null && _bridge.IsConnected)
            {
                if (_bridge.CurrentState.HasTab)
                {
                    _connDot.Fill = StatusGreen;
                    _lblConnStatus.Text = Loc.T("conn_page.connected_tab");
                }
                else
                {
                    _connDot.Fill = StatusAmber;
                    _lblConnStatus.Text = Loc.T("conn_page.connected_wait");
                }
            }
            else
            {
                _connDot.Fill = StatusRed;
                _lblConnStatus.Text = Loc.T("conn_page.disconnected");
            }

            if (_blocker != null)
            {
                _lblBlockedStats.Text = Loc.F("prot_page.blocked_count", _blocker.BlockedCount);
                if (_lstRecentBlocked.Items.Count != _blocker.RecentBlocked.Count)
                {
                    _lstRecentBlocked.Items.Clear();
                    foreach (BlockedWindowEvent ev in _blocker.RecentBlocked)
                    {
                        _lstRecentBlocked.Items.Add(string.Format("[{0:HH:mm:ss}] {1} — {2}", ev.Timestamp, ev.ProcessName, ev.WindowTitle));
                    }
                }
            }
        }

        private void IdentifyMonitors()
        {
            List<MonitorEntry> mons = MonitorHelper.GetMonitors();
            List<Window> flashes = new List<Window>();

            foreach (MonitorEntry m in mons)
            {
                double scale = m.DpiScale > 0 ? m.DpiScale : 1.0;
                Window w = new Window
                {
                    WindowStyle = WindowStyle.None,
                    AllowsTransparency = true,
                    Background = Brushes.Transparent,
                    Topmost = true,
                    ShowInTaskbar = false,
                    Width = 220,
                    Height = 140,
                    Left = (m.Bounds.Left / scale) + ((m.Bounds.Width / scale) - 220) / 2.0,
                    Top = (m.Bounds.Top / scale) + ((m.Bounds.Height / scale) - 140) / 2.0
                };

                Border b = new Border { Background = new SolidColorBrush(Color.FromArgb(240, 20, 20, 22)), BorderBrush = TextMain, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(12) };
                StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = m.Index.ToString(), FontSize = 56, FontWeight = FontWeights.SemiBold, Foreground = TextMain, HorizontalAlignment = HorizontalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = string.Format("{0}×{1}{2}", m.Bounds.Width, m.Bounds.Height, m.IsPrimary ? (" (" + Loc.T("app.primary_tag") + ")") : ""), FontSize = 13, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Center });
                b.Child = sp;
                w.Content = b;
                w.Show();
                flashes.Add(w);
            }

            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            t.Tick += delegate { t.Stop(); foreach (Window w in flashes) { try { w.Close(); } catch { } } };
            t.Start();
        }
    }
}
