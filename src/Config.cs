using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace SnowblindMusic
{
    public class WidgetItemConfig
    {
        public string Id { get; set; } // "Music", "Clock", "Hardware", "Network", "AudioViz", "Storage", "HomeAssistant", "CustomNote"
        public bool Enabled { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; } // 0 = auto natural height
        public bool FreeV3Initialized { get; set; }

        public WidgetItemConfig()
        {
            Id = "";
            Width = 300;
            Height = 0;
        }
    }

    public class ThemeOverrideConfig
    {
        public string ThemeId { get; set; }
        public double BorderThickness { get; set; } // 0 .. 8 px
        public double BorderOpacity { get; set; }   // 0 .. 1
        public string BorderColorHex { get; set; }  // "" = theme default
        public double CornerRadius { get; set; }    // 0 .. 36 px
        public double CardPadding { get; set; }     // 4 .. 24 px
        public double CardOpacity { get; set; }     // 0 .. 0.98
        public string CardBgHex { get; set; }       // "" = theme default
        public string AccentColorHex { get; set; }  // "" = theme default
        public string TextColorHex { get; set; }    // "" = theme default
        public string TextWeight { get; set; }      // "" = default, "Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold"
        public bool EnableShadow { get; set; }
        public double ShadowBlur { get; set; }      // 0 .. 36 px

        public ThemeOverrideConfig()
        {
            ThemeId = "";
            BorderThickness = 1.0;
            BorderOpacity = 0.35;
            BorderColorHex = "";
            CornerRadius = 14;
            CardPadding = 11;
            CardOpacity = 0.84;
            CardBgHex = "";
            AccentColorHex = "";
            TextColorHex = "";
            TextWeight = "";
            EnableShadow = false;
            ShadowBlur = 12;
        }

        public static ThemeOverrideConfig CreateDefault(ThemeDefinition td)
        {
            if (td == null) td = ThemeCatalog.All[0];
            return new ThemeOverrideConfig
            {
                ThemeId = td.Id,
                BorderThickness = td.DefaultBorderThickness,
                BorderOpacity = Math.Round(td.Hairline.A / 255.0, 2),
                BorderColorHex = "",
                CornerRadius = td.DefaultCornerRadius,
                CardPadding = td.DefaultCardPadding,
                CardOpacity = td.DefaultCardOpacity,
                CardBgHex = "",
                AccentColorHex = "",
                TextColorHex = "",
                TextWeight = "",
                EnableShadow = td.DefaultShadow,
                ShadowBlur = td.DefaultShadowBlur
            };
        }

        public void Sanitize(ThemeDefinition td)
        {
            if (td == null) td = ThemeCatalog.All[0];
            if (BorderThickness < 0 || BorderThickness > 8) BorderThickness = td.DefaultBorderThickness;
            if (BorderOpacity < 0 || BorderOpacity > 1) BorderOpacity = Math.Round(td.Hairline.A / 255.0, 2);
            if (BorderColorHex == null) BorderColorHex = "";
            if (CornerRadius < 0 || CornerRadius > 36) CornerRadius = td.DefaultCornerRadius;
            if (CardPadding < 4 || CardPadding > 24) CardPadding = td.DefaultCardPadding;
            if (CardOpacity < 0 || CardOpacity > 1.0) CardOpacity = td.DefaultCardOpacity;
            if (CardBgHex == null) CardBgHex = "";
            if (AccentColorHex == null) AccentColorHex = "";
            if (TextColorHex == null) TextColorHex = "";
            if (TextWeight == null) TextWeight = "";
            if (ShadowBlur < 0 || ShadowBlur > 36) ShadowBlur = td.DefaultShadowBlur;
        }
    }

    public class AppConfig
    {
        // Localization
        public string Language { get; set; } // "cs" or "en"

        // Monitor settings
        public string SnowblindMonitorDevice { get; set; }
        public string FallbackMonitorDevice { get; set; }

        // Per-monitor Snowblind Display Calibration & Anti-Night-Light
        public bool EnableDisplayColor { get; set; }
        public double DisplayBrightness { get; set; } // -50 .. +50
        public double DisplayContrast { get; set; }   // -50 .. +100
        public double DisplayGamma { get; set; }      // 0.50 .. 2.50
        public bool EnableAntiNightLight { get; set; }
        public bool AntiNightLightAutoOnly { get; set; }
        public double AntiNightLightStrength { get; set; } // 0 .. 100

        // Window blocker
        public bool EnableWindowBlocker { get; set; }
        public List<string> WhitelistedProcesses { get; set; }

        // Mouse barrier & cursor highlight
        public bool EnableMouseBarrier { get; set; }
        public string MouseUnlockKey { get; set; }
        public bool ShowUnlockIndicator { get; set; }
        public bool EnableCursorHighlight { get; set; }
        public string CursorHighlightStyle { get; set; }
        public double CursorHighlightSize { get; set; }

        // Overlay appearance & behavior
        public bool OverlayVisible { get; set; }
        public string Theme { get; set; }
        public List<ThemeOverrideConfig> ThemeSettings { get; set; }
        public bool EnableCustomCss { get; set; }
        public string CustomCssFile { get; set; }
        public string CustomCssInline { get; set; }
        public bool SidebarAlwaysShowPlaylists { get; set; }
        public double UiScale { get; set; }
        public double CardOpacity { get; set; }
        public double OverlayOpacity { get; set; }
        public double CardCornerRadius { get; set; }
        public bool ShowAlbumArt { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool CoverTaskbar { get; set; }
        public bool NoActivateOverlay { get; set; }

        // Modular Widgets
        public List<WidgetItemConfig> Widgets { get; set; }

        // Per-widget options
        public bool ClockShowSeconds { get; set; }
        public bool ClockShowDate { get; set; }
        public bool HwShowCpu { get; set; }
        public bool HwShowGpu { get; set; }
        public bool HwShowRam { get; set; }
        public bool HwShowVram { get; set; }
        public bool? AudioVizAutoBars { get; set; }
        public int AudioVizBars { get; set; }
        public string AudioVizStyle { get; set; }
        public double AudioVizCornerRadius { get; set; }
        public bool AudioVizTransparentBg { get; set; }
        public bool AudioVizPeakAccent { get; set; }
        public string AudioVizPeakColorHex { get; set; }
        public string CustomNoteTitle { get; set; }
        public string CustomNoteBody { get; set; }

        // Home Assistant Dashboard config
        public string HaUrl { get; set; }
        public string HaToken { get; set; }
        public List<string> HaEntities { get; set; }
        public int HaTileColumns { get; set; }

        // Bridge, System & Updates
        public int WebSocketPort { get; set; }
        public bool StartWithWindows { get; set; }
        public bool CheckUpdatesOnStartup { get; set; }

        public AppConfig()
        {
            Language = "cs";
            SnowblindMonitorDevice = "";
            FallbackMonitorDevice = "";

            EnableDisplayColor = false;
            DisplayBrightness = 10;
            DisplayContrast = 32;
            DisplayGamma = 1.25;
            EnableAntiNightLight = false;
            AntiNightLightAutoOnly = true;
            AntiNightLightStrength = 70;

            EnableWindowBlocker = true;
            WhitelistedProcesses = new List<string>
            {
                "wallpaper32",
                "wallpaper64",
                "ui32",
                "Rainmeter",
                "panelTrigger"
            };

            EnableMouseBarrier = true;
            MouseUnlockKey = "Alt";
            ShowUnlockIndicator = false;
            EnableCursorHighlight = true;
            CursorHighlightStyle = "ContrastRing";
            CursorHighlightSize = 44;

            OverlayVisible = true;
            Theme = "DarkGlass";
            ThemeSettings = new List<ThemeOverrideConfig>();
            EnableCustomCss = false;
            CustomCssFile = "";
            CustomCssInline = "";
            SidebarAlwaysShowPlaylists = false;
            UiScale = 1.0;
            CardOpacity = 0.84;
            OverlayOpacity = 1.0;
            CardCornerRadius = 14;
            ShowAlbumArt = true;
            AlwaysOnTop = true;
            CoverTaskbar = true;
            NoActivateOverlay = true;

            Widgets = CreateDefaultWidgets();

            ClockShowSeconds = false;
            ClockShowDate = true;
            HwShowCpu = true;
            HwShowGpu = true;
            HwShowRam = true;
            HwShowVram = false;
            AudioVizAutoBars = true;
            AudioVizBars = 36;
            AudioVizStyle = "BottomBars";
            AudioVizCornerRadius = 18;
            AudioVizTransparentBg = false;
            AudioVizPeakAccent = false;
            AudioVizPeakColorHex = "#FF3056";
            CustomNoteTitle = "panelTrigger";
            CustomNoteBody = "by bojler";

            HaUrl = "http://10.0.0.28:8123";
            HaToken = "";
            HaEntities = new List<string>();
            HaTileColumns = 0;

            WebSocketPort = 28910;
            StartWithWindows = false;
            CheckUpdatesOnStartup = true;
        }

        public static List<WidgetItemConfig> CreateDefaultWidgets()
        {
            return new List<WidgetItemConfig>
            {
                new WidgetItemConfig { Id = "Music", Enabled = true, X = 16, Y = 16, Width = 310, Height = 156, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "AudioViz", Enabled = false, X = 16, Y = 180, Width = 310, Height = 72, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "Clock", Enabled = true, X = 780, Y = 16, Width = 200, Height = 82, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "Hardware", Enabled = false, X = 740, Y = 106, Width = 240, Height = 160, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "Network", Enabled = false, X = 740, Y = 274, Width = 240, Height = 82, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "Storage", Enabled = false, X = 740, Y = 364, Width = 240, Height = 150, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "HomeAssistant", Enabled = false, X = 340, Y = 16, Width = 340, Height = 280, FreeV3Initialized = true },
                new WidgetItemConfig { Id = "CustomNote", Enabled = false, X = 340, Y = 304, Width = 260, Height = 84, FreeV3Initialized = true }
            };
        }

        public WidgetItemConfig GetWidget(string id)
        {
            if (Widgets == null) Widgets = CreateDefaultWidgets();
            foreach (WidgetItemConfig w in Widgets)
            {
                if (string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase)) return w;
            }
            return null;
        }

        public bool IsWidgetEnabled(string id)
        {
            WidgetItemConfig w = GetWidget(id);
            return w != null && w.Enabled;
        }

        public static string ConfigDirectory
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(appData, "panelTrigger");
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(ConfigDirectory, "config.json"); }
        }

        private static string LegacyConfigPath
        {
            get
            {
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(Path.Combine(appData, "SnowblindMusic"), "config.json");
            }
        }

        public static AppConfig Load()
        {
            try
            {
                string pathToRead = File.Exists(ConfigPath) ? ConfigPath : (File.Exists(LegacyConfigPath) ? LegacyConfigPath : null);
                if (pathToRead != null)
                {
                    string json = File.ReadAllText(pathToRead, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppConfig cfg = ser.Deserialize<AppConfig>(json);
                    if (cfg != null)
                    {
                        cfg.Sanitize();
                        return cfg;
                    }
                }
            }
            catch { }

            AppConfig def = new AppConfig();
            def.Sanitize();
            return def;
        }

        public ThemeOverrideConfig GetThemeSettings(string themeId)
        {
            ThemeDefinition td = ThemeCatalog.Get(themeId);
            if (ThemeSettings == null) ThemeSettings = new List<ThemeOverrideConfig>();
            foreach (ThemeOverrideConfig ts in ThemeSettings)
            {
                if (string.Equals(ts.ThemeId, td.Id, StringComparison.OrdinalIgnoreCase))
                {
                    ts.Sanitize(td);
                    return ts;
                }
            }
            ThemeOverrideConfig created = ThemeOverrideConfig.CreateDefault(td);
            ThemeSettings.Add(created);
            return created;
        }

        public ThemeOverrideConfig ResetThemeSettings(string themeId)
        {
            ThemeDefinition td = ThemeCatalog.Get(themeId);
            if (ThemeSettings == null) ThemeSettings = new List<ThemeOverrideConfig>();
            ThemeSettings.RemoveAll(delegate(ThemeOverrideConfig x)
            {
                return string.Equals(x.ThemeId, td.Id, StringComparison.OrdinalIgnoreCase);
            });
            ThemeOverrideConfig fresh = ThemeOverrideConfig.CreateDefault(td);
            ThemeSettings.Add(fresh);
            return fresh;
        }

        public void Sanitize()
        {
            if (!string.Equals(Language, "en", StringComparison.OrdinalIgnoreCase)) Language = "cs";
            else Language = "en";
            if (ThemeSettings == null) ThemeSettings = new List<ThemeOverrideConfig>();
            if (CustomCssFile == null) CustomCssFile = "";
            if (CustomCssInline == null) CustomCssInline = "";
            if (WhitelistedProcesses == null) WhitelistedProcesses = new List<string>();
            if (string.IsNullOrEmpty(MouseUnlockKey)) MouseUnlockKey = "Alt";
            if (string.IsNullOrEmpty(CursorHighlightStyle)) CursorHighlightStyle = "ContrastRing";
            if (CursorHighlightSize < 24 || CursorHighlightSize > 120) CursorHighlightSize = 44;
            if (string.IsNullOrEmpty(Theme)) Theme = "DarkGlass";
            if (UiScale < 0.65 || UiScale > 2.0) UiScale = 1.0;
            if (CardOpacity < 0.0 || CardOpacity > 1.0) CardOpacity = 0.84;
            if (OverlayOpacity < 0.25 || OverlayOpacity > 1.0) OverlayOpacity = 1.0;
            if (CardCornerRadius < 0 || CardCornerRadius > 36) CardCornerRadius = 14;
            if (!AudioVizAutoBars.HasValue) AudioVizAutoBars = true;
            if (AudioVizBars < 8 || AudioVizBars > 128) AudioVizBars = 36;
            if (string.IsNullOrEmpty(AudioVizStyle)) AudioVizStyle = "BottomBars";
            if (AudioVizCornerRadius < 0 || AudioVizCornerRadius > 48) AudioVizCornerRadius = 18;
            if (string.IsNullOrWhiteSpace(AudioVizPeakColorHex)) AudioVizPeakColorHex = "#FF3056";
            if (CustomNoteTitle == null) CustomNoteTitle = "panelTrigger";
            if (CustomNoteBody == null) CustomNoteBody = "";
            if (string.IsNullOrWhiteSpace(HaUrl)) HaUrl = "http://10.0.0.28:8123";
            if (HaToken == null) HaToken = "";
            if (HaEntities == null) HaEntities = new List<string>();
            if (HaTileColumns < 0 || HaTileColumns > 4) HaTileColumns = 0;
            if (WebSocketPort < 1024 || WebSocketPort > 65535) WebSocketPort = 28910;

            if (DisplayBrightness < -50 || DisplayBrightness > 50) DisplayBrightness = 10;
            if (DisplayContrast < -50 || DisplayContrast > 100) DisplayContrast = 32;
            if (DisplayGamma < 0.45 || DisplayGamma > 2.8) DisplayGamma = 1.25;
            if (AntiNightLightStrength < 0 || AntiNightLightStrength > 100) AntiNightLightStrength = 70;

            List<WidgetItemConfig> defaults = CreateDefaultWidgets();
            if (Widgets == null || Widgets.Count == 0)
            {
                Widgets = defaults;
            }
            else
            {
                foreach (WidgetItemConfig d in defaults)
                {
                    WidgetItemConfig existing = GetWidget(d.Id);
                    if (existing == null)
                    {
                        Widgets.Add(d);
                    }
                    else if (!existing.FreeV3Initialized)
                    {
                        existing.X = d.X;
                        existing.Y = d.Y;
                        existing.Width = d.Width;
                        existing.Height = d.Height;
                        existing.FreeV3Initialized = true;
                    }
                    if (existing != null)
                    {
                        if (existing.Width < 120 || existing.Width > 1600) existing.Width = d.Width;
                        if (existing.Height < 48 || existing.Height > 1200) existing.Height = d.Height;
                    }
                }
            }
        }

        public void ApplySnowblindOptimalColor()
        {
            EnableDisplayColor = true;
            DisplayBrightness = 12;
            DisplayContrast = 38;
            DisplayGamma = 1.30;
        }

        public void ResetDisplayColor()
        {
            EnableDisplayColor = false;
            DisplayBrightness = 0;
            DisplayContrast = 0;
            DisplayGamma = 1.0;
        }

        public void ApplyPreset(string presetName, double canvasW, double canvasH)
        {
            double w = canvasW > 400 ? canvasW : 1200;
            double h = canvasH > 300 ? canvasH : 900;
            double pad = 16;
            double gap = 8;

            if (presetName == "MinimalLeft")
            {
                SetFree("Music", true, pad, pad, 310, 156);
                SetFree("AudioViz", false, pad, pad + 156 + gap, 310, 72);
                SetFree("Clock", true, w - 190 - pad, pad, 190, 82);
                SetFree("Hardware", false, w - 240 - pad, pad + 82 + gap, 240, 160);
                SetFree("Network", false, w - 240 - pad, pad + 250 + gap, 240, 84);
                SetFree("Storage", false, w - 240 - pad, h - 150 - pad, 240, 150);
                SetFree("HomeAssistant", false, pad + 318, pad, 320, 260);
                SetFree("CustomNote", false, pad + 318, h - 84 - pad, 260, 84);
            }
            else if (presetName == "GamerHUD")
            {
                SetFree("Music", true, pad, pad, 310, 156);
                SetFree("AudioViz", true, pad, pad + 156 + gap, 310, 74);
                SetFree("Clock", true, w - 240 - pad, pad, 240, 82);
                SetFree("Hardware", true, w - 240 - pad, pad + 82 + gap, 240, 165);
                SetFree("Network", true, w - 240 - pad, pad + 82 + gap + 165 + gap, 240, 84);
                SetFree("Storage", true, w - 240 - pad, h - 150 - pad, 240, 150);
                SetFree("HomeAssistant", false, pad + 318, pad, 320, 260);
                SetFree("CustomNote", false, pad, h - 80 - pad, 310, 80);
            }
            else if (presetName == "HaDashboard")
            {
                double musicH = 156;
                double vizH = (h < 540) ? 58 : 72;
                double clkH = (h < 540) ? 72 : 82;
                double yViz = pad + musicH + gap;
                double yClk = yViz + vizH + gap;
                double yHw = yClk + clkH + gap;
                double hwH = Math.Max(90, Math.Min(165, h - yHw - pad));

                SetFree("Music", true, pad, pad, 310, musicH);
                SetFree("AudioViz", true, pad, yViz, 310, vizH);
                SetFree("Clock", true, pad, yClk, 310, clkH);
                SetFree("Hardware", true, pad, yHw, 310, hwH);
                double haX = pad + 310 + gap;
                double haW = Math.Max(260, w - haX - pad);
                SetFree("HomeAssistant", true, haX, pad, haW, Math.Min(460, h - pad * 2));
                SetFree("Network", false, w - 240 - pad, h - 84 - pad, 240, 84);
                SetFree("Storage", false, haX, h - 150 - pad, 240, 150);
                SetFree("CustomNote", false, haX, h - 80 - pad, 260, 80);
            }
            else if (presetName == "BottomBar")
            {
                double musicW = Math.Min(640, w - 300);
                SetFree("Music", true, pad, h - 108 - pad, musicW, 108);
                SetFree("AudioViz", true, pad + musicW + gap, h - 108 - pad, Math.Max(180, w - musicW - pad * 2 - gap), 108);
                SetFree("Clock", true, w - 200 - pad, pad, 200, 82);
                SetFree("Hardware", true, pad, pad, 240, 165);
                SetFree("HomeAssistant", false, pad + 248, pad, 320, 240);
                SetFree("Network", false, w - 240 - pad, pad + 90, 240, 84);
                SetFree("Storage", false, pad, pad + 173, 240, 150);
                SetFree("CustomNote", false, (w - 260) / 2.0, pad, 260, 78);
            }
        }

        private void SetFree(string id, bool enabled, double x, double y, double w, double h)
        {
            WidgetItemConfig item = GetWidget(id);
            if (item == null) return;
            item.Enabled = enabled;
            item.X = Math.Max(0, Math.Round(x));
            item.Y = Math.Max(0, Math.Round(y));
            item.Width = Math.Max(130, Math.Round(w));
            item.Height = Math.Max(56, Math.Round(h));
            item.FreeV3Initialized = true;
        }

        public void Save()
        {
            try
            {
                Sanitize();
                if (!Directory.Exists(ConfigDirectory)) Directory.CreateDirectory(ConfigDirectory);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string json = ser.Serialize(this);
                File.WriteAllText(ConfigPath, json, Encoding.UTF8);
            }
            catch { }
        }

        public void ApplyStartupRegistry(string exePath)
        {
            const string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
            const string valueName = "panelTrigger";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runKeyPath, true))
                {
                    if (key == null) return;
                    if (key.GetValue("SnowblindMusic") != null) key.DeleteValue("SnowblindMusic", false);

                    if (StartWithWindows && !string.IsNullOrEmpty(exePath))
                        key.SetValue(valueName, "\"" + exePath + "\"");
                    else if (key.GetValue(valueName) != null)
                        key.DeleteValue(valueName, false);
                }
            }
            catch { }
        }
    }
}
