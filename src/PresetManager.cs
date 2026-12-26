using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace SnowblindMusic
{
    public class CustomThemeEntry
    {
        public string Name { get; set; }
        public string BaseThemeId { get; set; }
        public Color SwatchBg { get; set; }
        public Color SwatchBorder { get; set; }
        public bool UsesCustomCss { get; set; }
    }

    public class UserPresetData
    {
        public string Name { get; set; }
        public string SavedUtc { get; set; }

        // Theme, Borders & Custom CSS
        public string Theme { get; set; }
        public List<ThemeOverrideConfig> ThemeSettings { get; set; }
        public bool EnableCustomCss { get; set; }
        public string CustomCssFile { get; set; }
        public string CustomCssInline { get; set; }

        // Overlay scale & appearance
        public double UiScale { get; set; }
        public double OverlayOpacity { get; set; }
        public bool ShowAlbumArt { get; set; }
        public bool SidebarAlwaysShowPlaylists { get; set; }
        public bool AlwaysOnTop { get; set; }
        public bool CoverTaskbar { get; set; }
        public bool NoActivateOverlay { get; set; }

        // Layout & Widgets
        public List<WidgetItemConfig> Widgets { get; set; }
        public bool ClockShowSeconds { get; set; }
        public bool ClockShowDate { get; set; }
        public bool HwShowCpu { get; set; }
        public bool HwShowGpu { get; set; }
        public bool HwShowRam { get; set; }
        public bool HwShowVram { get; set; }
        public bool? AudioVizAutoBars { get; set; }
        public int AudioVizBars { get; set; }
        public string AudioVizStyle { get; set; }
        public bool AudioVizTransparentBg { get; set; }
        public bool AudioVizPeakAccent { get; set; }
        public string AudioVizPeakColorHex { get; set; }
        public string CustomNoteTitle { get; set; }
        public string CustomNoteBody { get; set; }
        public int HaTileColumns { get; set; }

        // Display calibration & Anti-Night-Light
        public bool EnableDisplayColor { get; set; }
        public double DisplayBrightness { get; set; }
        public double DisplayContrast { get; set; }
        public double DisplayGamma { get; set; }
        public bool EnableAntiNightLight { get; set; }
        public bool AntiNightLightAutoOnly { get; set; }
        public double AntiNightLightStrength { get; set; }

        // Cursor style
        public bool EnableCursorHighlight { get; set; }
        public string CursorHighlightStyle { get; set; }
        public double CursorHighlightSize { get; set; }
    }

    public static class PresetManager
    {
        public static string CustomBaseDir { get; set; }

        public static string PresetsDirectory
        {
            get
            {
                string root = CustomBaseDir;
                if (string.IsNullOrEmpty(root))
                {
                    try
                    {
                        string loc = Assembly.GetExecutingAssembly().Location;
                        if (!string.IsNullOrEmpty(loc)) root = Path.GetDirectoryName(loc);
                    }
                    catch { }
                }
                if (string.IsNullOrEmpty(root)) root = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(root, "custom");
            }
        }

        public static void EnsureDirectory()
        {
            try
            {
                if (!Directory.Exists(PresetsDirectory)) Directory.CreateDirectory(PresetsDirectory);
            }
            catch { }
        }

        public static List<string> ListPresetNames()
        {
            List<string> list = new List<string>();
            try
            {
                if (!Directory.Exists(PresetsDirectory)) return list;
                string[] files = Directory.GetFiles(PresetsDirectory, "*.json");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                foreach (string f in files)
                {
                    list.Add(Path.GetFileNameWithoutExtension(f));
                }
            }
            catch { }
            return list;
        }

        public static List<CustomThemeEntry> ListCustomThemes()
        {
            List<CustomThemeEntry> res = new List<CustomThemeEntry>();
            try
            {
                if (!Directory.Exists(PresetsDirectory)) return res;
                string[] files = Directory.GetFiles(PresetsDirectory, "*.json");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                JavaScriptSerializer ser = new JavaScriptSerializer();

                foreach (string f in files)
                {
                    try
                    {
                        string json = File.ReadAllText(f, Encoding.UTF8);
                        UserPresetData p = ser.Deserialize<UserPresetData>(json);
                        if (p == null) continue;
                        if (string.IsNullOrEmpty(p.Theme) && !p.EnableCustomCss && (p.ThemeSettings == null || p.ThemeSettings.Count == 0))
                            continue;

                        ThemeDefinition td = ThemeCatalog.Get(p.Theme ?? "DarkGlass");
                        ThemeOverrideConfig ts = FindThemeOverride(p, td.Id);

                        Color bg = td.SwatchBg;
                        Color border = td.SwatchAccent;
                        Color tmp;
                        if (ts != null)
                        {
                            if (!string.IsNullOrWhiteSpace(ts.CardBgHex) && CustomCssSheet.TryParseColor(ts.CardBgHex, out tmp))
                                bg = tmp;
                            if (!string.IsNullOrWhiteSpace(ts.BorderColorHex) && CustomCssSheet.TryParseColor(ts.BorderColorHex, out tmp))
                                border = tmp;
                            else if (!string.IsNullOrWhiteSpace(ts.AccentColorHex) && CustomCssSheet.TryParseColor(ts.AccentColorHex, out tmp))
                                border = tmp;
                        }

                        res.Add(new CustomThemeEntry
                        {
                            Name = Path.GetFileNameWithoutExtension(f),
                            BaseThemeId = td.Id,
                            SwatchBg = bg,
                            SwatchBorder = border,
                            UsesCustomCss = p.EnableCustomCss
                        });
                    }
                    catch { }
                }
            }
            catch { }
            return res;
        }

        private static ThemeOverrideConfig FindThemeOverride(UserPresetData p, string themeId)
        {
            if (p == null || p.ThemeSettings == null) return null;
            foreach (ThemeOverrideConfig ts in p.ThemeSettings)
            {
                if (ts != null && string.Equals(ts.ThemeId, themeId, StringComparison.OrdinalIgnoreCase))
                    return ts;
            }
            return null;
        }

        public static string SanitizePresetName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                s = s.Replace(c, '_');
            }
            if (s.Length > 48) s = s.Substring(0, 48).Trim();
            return s;
        }

        public static string GetPresetPath(string name)
        {
            string safe = SanitizePresetName(name);
            if (string.IsNullOrEmpty(safe)) return null;
            return Path.Combine(PresetsDirectory, safe + ".json");
        }

        public static bool SavePreset(string name, AppConfig cfg, out string savedName)
        {
            savedName = SanitizePresetName(name);
            if (string.IsNullOrEmpty(savedName) || cfg == null) return false;
            try
            {
                EnsureDirectory();
                JavaScriptSerializer ser = new JavaScriptSerializer();

                // Ensure the active theme's current settings are explicitly present in ThemeSettings
                cfg.GetThemeSettings(cfg.Theme);

                List<ThemeOverrideConfig> clonedThemes = ser.Deserialize<List<ThemeOverrideConfig>>(ser.Serialize(cfg.ThemeSettings ?? new List<ThemeOverrideConfig>()));
                List<WidgetItemConfig> clonedWidgets = ser.Deserialize<List<WidgetItemConfig>>(ser.Serialize(cfg.Widgets ?? AppConfig.CreateDefaultWidgets()));

                UserPresetData p = new UserPresetData
                {
                    Name = savedName,
                    SavedUtc = DateTime.UtcNow.ToString("o"),
                    Theme = cfg.Theme,
                    ThemeSettings = clonedThemes,
                    EnableCustomCss = cfg.EnableCustomCss,
                    CustomCssFile = cfg.CustomCssFile,
                    CustomCssInline = cfg.CustomCssInline,
                    UiScale = cfg.UiScale,
                    OverlayOpacity = cfg.OverlayOpacity,
                    ShowAlbumArt = cfg.ShowAlbumArt,
                    SidebarAlwaysShowPlaylists = cfg.SidebarAlwaysShowPlaylists,
                    AlwaysOnTop = cfg.AlwaysOnTop,
                    CoverTaskbar = cfg.CoverTaskbar,
                    NoActivateOverlay = cfg.NoActivateOverlay,
                    Widgets = clonedWidgets,
                    ClockShowSeconds = cfg.ClockShowSeconds,
                    ClockShowDate = cfg.ClockShowDate,
                    HwShowCpu = cfg.HwShowCpu,
                    HwShowGpu = cfg.HwShowGpu,
                    HwShowRam = cfg.HwShowRam,
                    HwShowVram = cfg.HwShowVram,
                    AudioVizAutoBars = cfg.AudioVizAutoBars,
                    AudioVizBars = cfg.AudioVizBars,
                    AudioVizStyle = cfg.AudioVizStyle,
                    AudioVizTransparentBg = cfg.AudioVizTransparentBg,
                    AudioVizPeakAccent = cfg.AudioVizPeakAccent,
                    AudioVizPeakColorHex = cfg.AudioVizPeakColorHex,
                    CustomNoteTitle = cfg.CustomNoteTitle,
                    CustomNoteBody = cfg.CustomNoteBody,
                    HaTileColumns = cfg.HaTileColumns,
                    EnableDisplayColor = cfg.EnableDisplayColor,
                    DisplayBrightness = cfg.DisplayBrightness,
                    DisplayContrast = cfg.DisplayContrast,
                    DisplayGamma = cfg.DisplayGamma,
                    EnableAntiNightLight = cfg.EnableAntiNightLight,
                    AntiNightLightAutoOnly = cfg.AntiNightLightAutoOnly,
                    AntiNightLightStrength = cfg.AntiNightLightStrength,
                    EnableCursorHighlight = cfg.EnableCursorHighlight,
                    CursorHighlightStyle = cfg.CursorHighlightStyle,
                    CursorHighlightSize = cfg.CursorHighlightSize
                };

                string json = ser.Serialize(p);
                File.WriteAllText(GetPresetPath(savedName), json, Encoding.UTF8);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool ApplyPresetThemeOnly(string name, AppConfig cfg)
        {
            if (cfg == null) return false;
            string path = GetPresetPath(name);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                UserPresetData p = ser.Deserialize<UserPresetData>(json);
                if (p == null) return false;

                if (!string.IsNullOrEmpty(p.Theme)) cfg.Theme = p.Theme;
                ThemeDefinition td = ThemeCatalog.Get(cfg.Theme);
                ThemeOverrideConfig src = FindThemeOverride(p, td.Id);
                if (src != null)
                {
                    ThemeOverrideConfig dst = cfg.GetThemeSettings(td.Id);
                    dst.BorderThickness = src.BorderThickness;
                    dst.BorderOpacity = src.BorderOpacity;
                    dst.BorderColorHex = src.BorderColorHex ?? "";
                    dst.CornerRadius = src.CornerRadius;
                    dst.CardPadding = src.CardPadding;
                    dst.CardOpacity = src.CardOpacity;
                    dst.CardBgHex = src.CardBgHex ?? "";
                    dst.AccentColorHex = src.AccentColorHex ?? "";
                    dst.TextColorHex = src.TextColorHex ?? "";
                    dst.TextWeight = src.TextWeight ?? "";
                    dst.EnableShadow = src.EnableShadow;
                    dst.ShadowBlur = src.ShadowBlur;
                    dst.Sanitize(td);
                }

                cfg.EnableCustomCss = p.EnableCustomCss;
                cfg.CustomCssFile = p.CustomCssFile ?? "";
                cfg.CustomCssInline = p.CustomCssInline ?? "";
                if (p.UiScale >= 0.65 && p.UiScale <= 2.0) cfg.UiScale = p.UiScale;
                if (p.OverlayOpacity >= 0.25 && p.OverlayOpacity <= 1.0) cfg.OverlayOpacity = p.OverlayOpacity;

                cfg.Sanitize();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool LoadPresetIntoConfig(string name, AppConfig cfg)
        {
            if (cfg == null) return false;
            string path = GetPresetPath(name);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                UserPresetData p = ser.Deserialize<UserPresetData>(json);
                if (p == null) return false;

                if (!string.IsNullOrEmpty(p.Theme)) cfg.Theme = p.Theme;
                if (p.ThemeSettings != null && p.ThemeSettings.Count > 0) cfg.ThemeSettings = p.ThemeSettings;
                cfg.EnableCustomCss = p.EnableCustomCss;
                cfg.CustomCssFile = p.CustomCssFile ?? "";
                cfg.CustomCssInline = p.CustomCssInline ?? "";

                if (p.UiScale >= 0.65 && p.UiScale <= 2.0) cfg.UiScale = p.UiScale;
                if (p.OverlayOpacity >= 0.25 && p.OverlayOpacity <= 1.0) cfg.OverlayOpacity = p.OverlayOpacity;
                cfg.ShowAlbumArt = p.ShowAlbumArt;
                cfg.SidebarAlwaysShowPlaylists = p.SidebarAlwaysShowPlaylists;
                cfg.AlwaysOnTop = p.AlwaysOnTop;
                cfg.CoverTaskbar = p.CoverTaskbar;
                cfg.NoActivateOverlay = p.NoActivateOverlay;

                if (p.Widgets != null && p.Widgets.Count > 0) cfg.Widgets = p.Widgets;
                cfg.ClockShowSeconds = p.ClockShowSeconds;
                cfg.ClockShowDate = p.ClockShowDate;
                cfg.HwShowCpu = p.HwShowCpu;
                cfg.HwShowGpu = p.HwShowGpu;
                cfg.HwShowRam = p.HwShowRam;
                cfg.HwShowVram = p.HwShowVram;
                cfg.AudioVizAutoBars = p.AudioVizAutoBars;
                cfg.AudioVizBars = p.AudioVizBars;
                cfg.AudioVizStyle = p.AudioVizStyle;
                cfg.AudioVizTransparentBg = p.AudioVizTransparentBg;
                cfg.AudioVizPeakAccent = p.AudioVizPeakAccent;
                if (!string.IsNullOrWhiteSpace(p.AudioVizPeakColorHex)) cfg.AudioVizPeakColorHex = p.AudioVizPeakColorHex;
                cfg.CustomNoteTitle = p.CustomNoteTitle ?? "";
                cfg.CustomNoteBody = p.CustomNoteBody ?? "";
                cfg.HaTileColumns = p.HaTileColumns;

                cfg.EnableDisplayColor = p.EnableDisplayColor;
                cfg.DisplayBrightness = p.DisplayBrightness;
                cfg.DisplayContrast = p.DisplayContrast;
                cfg.DisplayGamma = p.DisplayGamma;
                cfg.EnableAntiNightLight = p.EnableAntiNightLight;
                cfg.AntiNightLightAutoOnly = p.AntiNightLightAutoOnly;
                cfg.AntiNightLightStrength = p.AntiNightLightStrength;

                cfg.EnableCursorHighlight = p.EnableCursorHighlight;
                cfg.CursorHighlightStyle = p.CursorHighlightStyle;
                cfg.CursorHighlightSize = p.CursorHighlightSize;

                cfg.Sanitize();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool DeletePreset(string name)
        {
            string path = GetPresetPath(name);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                File.Delete(path);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
