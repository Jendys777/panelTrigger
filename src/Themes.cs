using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace SnowblindMusic
{
    public class ThemeDefinition
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public bool IsDark { get; set; }

        public Color PanelBaseColor { get; set; }
        public double MinOpacityFloor { get; set; }
        public Color FgPrimary { get; set; }
        public Color FgSecondary { get; set; }
        public Color Accent { get; set; }
        public Color AccentFg { get; set; }
        public Color Hairline { get; set; }
        public Color Hover { get; set; }
        public Color PillBg { get; set; }
        public Color ActiveRow { get; set; }
        public Color TrackBg { get; set; }
        public Color ScrollThumb { get; set; }
        public Color SwatchBg { get; set; }
        public Color SwatchAccent { get; set; }
        public Color SwatchText { get; set; }

        // Per-theme structural defaults
        public double DefaultBorderThickness { get; set; }
        public double DefaultCornerRadius { get; set; }
        public double DefaultCardOpacity { get; set; }
        public double DefaultCardPadding { get; set; }
        public bool DefaultShadow { get; set; }
        public double DefaultShadowBlur { get; set; }

        public string LocalizedName
        {
            get
            {
                string key = "theme." + Id;
                string t = Loc.T(key);
                return (t != key) ? t : DisplayName;
            }
        }
    }

    public static class ThemeCatalog
    {
        private static readonly List<ThemeDefinition> _all = new List<ThemeDefinition>
        {
            new ThemeDefinition
            {
                Id = "DarkGlass",
                DisplayName = "Tmavé sklo",
                Description = "Matně černý minimalismus s ostrými bílými ikonami",
                IsDark = true,
                PanelBaseColor = Color.FromRgb(14, 15, 20),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(248, 249, 252),
                FgSecondary = Color.FromArgb(175, 215, 220, 232),
                Accent = Color.FromRgb(255, 255, 255),
                AccentFg = Color.FromRgb(14, 15, 20),
                Hairline = Color.FromArgb(120, 255, 255, 255),
                Hover = Color.FromArgb(30, 255, 255, 255),
                PillBg = Color.FromArgb(26, 255, 255, 255),
                ActiveRow = Color.FromArgb(46, 255, 255, 255),
                TrackBg = Color.FromArgb(52, 255, 255, 255),
                ScrollThumb = Color.FromArgb(100, 255, 255, 255),
                SwatchBg = Color.FromRgb(18, 19, 26),
                SwatchAccent = Color.FromRgb(255, 255, 255),
                SwatchText = Color.FromRgb(240, 242, 248),
                DefaultBorderThickness = 1.0,
                DefaultCornerRadius = 14,
                DefaultCardOpacity = 0.95,
                DefaultCardPadding = 11,
                DefaultShadow = false,
                DefaultShadowBlur = 12
            },
            new ThemeDefinition
            {
                Id = "SnowblindInk",
                DisplayName = "Snowblind Ink",
                Description = "Černý kontrast na bílém průsvitném podkladu pro LCD",
                IsDark = false,
                PanelBaseColor = Color.FromRgb(255, 255, 255),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(10, 10, 12),
                FgSecondary = Color.FromArgb(185, 28, 28, 34),
                Accent = Color.FromRgb(12, 12, 14),
                AccentFg = Color.FromRgb(255, 255, 255),
                Hairline = Color.FromArgb(200, 0, 0, 0),
                Hover = Color.FromArgb(26, 0, 0, 0),
                PillBg = Color.FromArgb(22, 0, 0, 0),
                ActiveRow = Color.FromArgb(40, 0, 0, 0),
                TrackBg = Color.FromArgb(48, 0, 0, 0),
                ScrollThumb = Color.FromArgb(105, 0, 0, 0),
                SwatchBg = Color.FromRgb(248, 249, 252),
                SwatchAccent = Color.FromRgb(12, 12, 14),
                SwatchText = Color.FromRgb(14, 14, 18),
                DefaultBorderThickness = 1.2,
                DefaultCornerRadius = 14,
                DefaultCardOpacity = 0.78,
                DefaultCardPadding = 11,
                DefaultShadow = false,
                DefaultShadowBlur = 10
            },
            new ThemeDefinition
            {
                Id = "SnowblindPure",
                DisplayName = "Snowblind Pure",
                Description = "Maximálně průhledný obrysový styl nad tapetou",
                IsDark = false,
                PanelBaseColor = Color.FromRgb(255, 255, 255),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(0, 0, 0),
                FgSecondary = Color.FromArgb(210, 16, 16, 20),
                Accent = Color.FromRgb(0, 0, 0),
                AccentFg = Color.FromRgb(255, 255, 255),
                Hairline = Color.FromArgb(215, 0, 0, 0),
                Hover = Color.FromArgb(34, 0, 0, 0),
                PillBg = Color.FromArgb(32, 255, 255, 255),
                ActiveRow = Color.FromArgb(44, 0, 0, 0),
                TrackBg = Color.FromArgb(72, 0, 0, 0),
                ScrollThumb = Color.FromArgb(140, 0, 0, 0),
                SwatchBg = Color.FromRgb(230, 234, 240),
                SwatchAccent = Color.FromRgb(0, 0, 0),
                SwatchText = Color.FromRgb(0, 0, 0),
                DefaultBorderThickness = 1.8,
                DefaultCornerRadius = 12,
                DefaultCardOpacity = 0.16,
                DefaultCardPadding = 11,
                DefaultShadow = false,
                DefaultShadowBlur = 8
            },
            new ThemeDefinition
            {
                Id = "CyberNeon",
                DisplayName = "Cyber Cyan",
                Description = "Temný obsidian s ostrým tyrkysovým neonem",
                IsDark = true,
                PanelBaseColor = Color.FromRgb(8, 13, 20),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(235, 250, 255),
                FgSecondary = Color.FromArgb(180, 145, 205, 222),
                Accent = Color.FromRgb(0, 229, 255),
                AccentFg = Color.FromRgb(6, 14, 22),
                Hairline = Color.FromArgb(120, 0, 229, 255),
                Hover = Color.FromArgb(32, 0, 229, 255),
                PillBg = Color.FromArgb(28, 0, 229, 255),
                ActiveRow = Color.FromArgb(52, 0, 229, 255),
                TrackBg = Color.FromArgb(50, 0, 229, 255),
                ScrollThumb = Color.FromArgb(135, 0, 229, 255),
                SwatchBg = Color.FromRgb(8, 16, 26),
                SwatchAccent = Color.FromRgb(0, 229, 255),
                SwatchText = Color.FromRgb(220, 248, 255),
                DefaultBorderThickness = 1.4,
                DefaultCornerRadius = 10,
                DefaultCardOpacity = 0.95,
                DefaultCardPadding = 11,
                DefaultShadow = false,
                DefaultShadowBlur = 12
            },
            new ThemeDefinition
            {
                Id = "CrimsonPulse",
                DisplayName = "Crimson Red",
                Description = "Stealth černá s herním karmínovým akcentem",
                IsDark = true,
                PanelBaseColor = Color.FromRgb(16, 10, 13),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(252, 244, 246),
                FgSecondary = Color.FromArgb(175, 220, 178, 188),
                Accent = Color.FromRgb(255, 48, 86),
                AccentFg = Color.FromRgb(255, 255, 255),
                Hairline = Color.FromArgb(115, 255, 48, 86),
                Hover = Color.FromArgb(34, 255, 48, 86),
                PillBg = Color.FromArgb(28, 255, 48, 86),
                ActiveRow = Color.FromArgb(54, 255, 48, 86),
                TrackBg = Color.FromArgb(54, 255, 48, 86),
                ScrollThumb = Color.FromArgb(135, 255, 48, 86),
                SwatchBg = Color.FromRgb(22, 12, 16),
                SwatchAccent = Color.FromRgb(255, 48, 86),
                SwatchText = Color.FromRgb(252, 238, 242),
                DefaultBorderThickness = 1.4,
                DefaultCornerRadius = 12,
                DefaultCardOpacity = 0.95,
                DefaultCardPadding = 11,
                DefaultShadow = false,
                DefaultShadowBlur = 12
            },
            new ThemeDefinition
            {
                Id = "EmeraldMatrix",
                DisplayName = "Matrix Green",
                Description = "Tmavý terminál se smaragdovým akcentem",
                IsDark = true,
                PanelBaseColor = Color.FromRgb(8, 17, 12),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(234, 255, 242),
                FgSecondary = Color.FromArgb(175, 148, 214, 174),
                Accent = Color.FromRgb(24, 232, 126),
                AccentFg = Color.FromRgb(6, 18, 11),
                Hairline = Color.FromArgb(110, 24, 232, 126),
                Hover = Color.FromArgb(30, 24, 232, 126),
                PillBg = Color.FromArgb(26, 24, 232, 126),
                ActiveRow = Color.FromArgb(48, 24, 232, 126),
                TrackBg = Color.FromArgb(48, 24, 232, 126),
                ScrollThumb = Color.FromArgb(130, 24, 232, 126),
                SwatchBg = Color.FromRgb(10, 22, 15),
                SwatchAccent = Color.FromRgb(24, 232, 126),
                SwatchText = Color.FromRgb(224, 255, 236),
                DefaultBorderThickness = 1.2,
                DefaultCornerRadius = 8,
                DefaultCardOpacity = 0.95,
                DefaultCardPadding = 11,
                DefaultShadow = false,
                DefaultShadowBlur = 12
            },
            new ThemeDefinition
            {
                Id = "FrostMinimal",
                DisplayName = "Ledové sklo",
                Description = "Jemné světlé sklo s královsky modrým akcentem",
                IsDark = false,
                PanelBaseColor = Color.FromRgb(244, 247, 252),
                MinOpacityFloor = 0.0,
                FgPrimary = Color.FromRgb(18, 24, 38),
                FgSecondary = Color.FromArgb(180, 62, 74, 98),
                Accent = Color.FromRgb(37, 99, 235),
                AccentFg = Color.FromRgb(255, 255, 255),
                Hairline = Color.FromArgb(150, 37, 99, 235),
                Hover = Color.FromArgb(24, 37, 99, 235),
                PillBg = Color.FromArgb(22, 37, 99, 235),
                ActiveRow = Color.FromArgb(38, 37, 99, 235),
                TrackBg = Color.FromArgb(48, 37, 99, 235),
                ScrollThumb = Color.FromArgb(115, 37, 99, 235),
                SwatchBg = Color.FromRgb(236, 242, 252),
                SwatchAccent = Color.FromRgb(37, 99, 235),
                SwatchText = Color.FromRgb(20, 28, 46),
                DefaultBorderThickness = 1.0,
                DefaultCornerRadius = 16,
                DefaultCardOpacity = 0.80,
                DefaultCardPadding = 12,
                DefaultShadow = false,
                DefaultShadowBlur = 12
            }
        };

        public static List<ThemeDefinition> All
        {
            get { return _all; }
        }

        public static ThemeDefinition Get(string id)
        {
            if (id == "SnowblindGlass") id = "SnowblindInk";
            foreach (ThemeDefinition t in _all)
            {
                if (string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return t;
                }
            }
            return _all[0];
        }
    }
}
