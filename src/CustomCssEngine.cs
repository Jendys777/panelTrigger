using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace SnowblindMusic
{
    public class CssRule
    {
        public string Selector { get; set; }
        public Dictionary<string, string> Declarations { get; set; }

        public CssRule(string selector)
        {
            Selector = (selector ?? "").Trim().ToLowerInvariant();
            Declarations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public class CustomCssSheet
    {
        public Dictionary<string, string> Variables { get; private set; }
        public List<CssRule> Rules { get; private set; }
        public bool HasContent { get { return Variables.Count > 0 || Rules.Count > 0; } }

        public CustomCssSheet()
        {
            Variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Rules = new List<CssRule>();
        }

        public static CustomCssSheet Parse(string cssText)
        {
            CustomCssSheet sheet = new CustomCssSheet();
            if (string.IsNullOrWhiteSpace(cssText)) return sheet;

            // Strip /* ... */ comments
            string cleaned = Regex.Replace(cssText, @"/\*[\s\S]*?\*/", "");

            int idx = 0;
            int len = cleaned.Length;
            while (idx < len)
            {
                int braceOpen = cleaned.IndexOf('{', idx);
                if (braceOpen < 0) break;
                int braceClose = cleaned.IndexOf('}', braceOpen + 1);
                if (braceClose < 0) break;

                string selectorPart = cleaned.Substring(idx, braceOpen - idx).Trim();
                string bodyPart = cleaned.Substring(braceOpen + 1, braceClose - braceOpen - 1).Trim();
                idx = braceClose + 1;

                if (string.IsNullOrWhiteSpace(selectorPart) || string.IsNullOrWhiteSpace(bodyPart)) continue;

                Dictionary<string, string> decls = ParseDeclarations(bodyPart);
                if (decls.Count == 0) continue;

                string[] selectors = selectorPart.Split(',');
                foreach (string rawSel in selectors)
                {
                    string sel = rawSel.Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(sel)) continue;

                    if (sel == ":root")
                    {
                        foreach (KeyValuePair<string, string> kv in decls)
                        {
                            if (kv.Key.StartsWith("--")) sheet.Variables[kv.Key] = kv.Value;
                        }
                    }
                    else
                    {
                        CssRule rule = new CssRule(sel);
                        foreach (KeyValuePair<string, string> kv in decls)
                        {
                            if (kv.Key.StartsWith("--")) sheet.Variables[kv.Key] = kv.Value;
                            else rule.Declarations[kv.Key] = kv.Value;
                        }
                        if (rule.Declarations.Count > 0) sheet.Rules.Add(rule);
                    }
                }
            }

            return sheet;
        }

        private static Dictionary<string, string> ParseDeclarations(string body)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // Split by ';' while ignoring semicolons inside parentheses
            List<string> statements = new List<string>();
            int depth = 0;
            int start = 0;
            for (int i = 0; i < body.Length; i++)
            {
                char c = body[i];
                if (c == '(') depth++;
                else if (c == ')' && depth > 0) depth--;
                else if (c == ';' && depth == 0)
                {
                    statements.Add(body.Substring(start, i - start));
                    start = i + 1;
                }
            }
            if (start < body.Length) statements.Add(body.Substring(start));

            foreach (string stmt in statements)
            {
                int colon = stmt.IndexOf(':');
                if (colon <= 0) continue;
                string prop = stmt.Substring(0, colon).Trim().ToLowerInvariant();
                string val = stmt.Substring(colon + 1).Trim();
                if (val.EndsWith("!important", StringComparison.OrdinalIgnoreCase))
                {
                    val = val.Substring(0, val.Length - 10).Trim();
                }
                if (!string.IsNullOrEmpty(prop) && !string.IsNullOrEmpty(val))
                {
                    dict[prop] = val;
                }
            }
            return dict;
        }

        public string ResolveValue(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string val = raw.Trim();
            // Resolve var(--name) or var(--name, fallback) up to 4 nested passes
            for (int pass = 0; pass < 4 && val.IndexOf("var(", StringComparison.OrdinalIgnoreCase) >= 0; pass++)
            {
                val = Regex.Replace(val, @"var\(\s*(--[a-zA-Z0-9_-]+)\s*(?:,\s*([^)]+))?\)", delegate(Match m)
                {
                    string varName = m.Groups[1].Value;
                    string resolved;
                    if (Variables.TryGetValue(varName, out resolved)) return resolved;
                    return m.Groups[2].Success ? m.Groups[2].Value.Trim() : "";
                }, RegexOptions.IgnoreCase);
            }
            return val.Trim();
        }

        public string GetVariable(string name)
        {
            string val;
            if (Variables.TryGetValue(name, out val)) return ResolveValue(val);
            return null;
        }

        public Dictionary<string, string> GetMergedProperties(params string[] selectors)
        {
            Dictionary<string, string> merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (selectors == null || selectors.Length == 0) return merged;

            foreach (string targetSel in selectors)
            {
                if (string.IsNullOrEmpty(targetSel)) continue;
                string norm = targetSel.Trim().ToLowerInvariant();
                foreach (CssRule r in Rules)
                {
                    if (r.Selector == norm)
                    {
                        foreach (KeyValuePair<string, string> kv in r.Declarations)
                        {
                            merged[kv.Key] = ResolveValue(kv.Value);
                        }
                    }
                }
            }
            return merged;
        }

        // --- Value Parsers ---

        public static bool TryParseColor(string input, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(input)) return false;
            string s = input.Trim();

            if (string.Equals(s, "transparent", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "none", StringComparison.OrdinalIgnoreCase))
            {
                color = Colors.Transparent;
                return true;
            }

            // Hex formats: #RGB, #RGBA, #RRGGBB, #RRGGBBAA (CSS order) or #AARRGGBB (WPF if user passes 8-digit)
            if (s.StartsWith("#"))
            {
                string hex = s.Substring(1);
                try
                {
                    if (hex.Length == 3)
                    {
                        byte r = Convert.ToByte(new string(hex[0], 2), 16);
                        byte g = Convert.ToByte(new string(hex[1], 2), 16);
                        byte b = Convert.ToByte(new string(hex[2], 2), 16);
                        color = Color.FromRgb(r, g, b);
                        return true;
                    }
                    if (hex.Length == 4)
                    {
                        byte r = Convert.ToByte(new string(hex[0], 2), 16);
                        byte g = Convert.ToByte(new string(hex[1], 2), 16);
                        byte b = Convert.ToByte(new string(hex[2], 2), 16);
                        byte a = Convert.ToByte(new string(hex[3], 2), 16);
                        color = Color.FromArgb(a, r, g, b);
                        return true;
                    }
                    if (hex.Length == 6)
                    {
                        byte r = Convert.ToByte(hex.Substring(0, 2), 16);
                        byte g = Convert.ToByte(hex.Substring(2, 2), 16);
                        byte b = Convert.ToByte(hex.Substring(4, 2), 16);
                        color = Color.FromRgb(r, g, b);
                        return true;
                    }
                    if (hex.Length == 8)
                    {
                        // Standard CSS #RRGGBBAA
                        byte r = Convert.ToByte(hex.Substring(0, 2), 16);
                        byte g = Convert.ToByte(hex.Substring(2, 2), 16);
                        byte b = Convert.ToByte(hex.Substring(4, 2), 16);
                        byte a = Convert.ToByte(hex.Substring(6, 2), 16);
                        color = Color.FromArgb(a, r, g, b);
                        return true;
                    }
                }
                catch { return false; }
            }

            // rgb(r, g, b) or rgba(r, g, b, a)
            Match mRgba = Regex.Match(s, @"^rgba?\(\s*([0-9.]+%?)\s*,\s*([0-9.]+%?)\s*,\s*([0-9.]+%?)(?:\s*,\s*([0-9.]+%?))?\s*\)$", RegexOptions.IgnoreCase);
            if (mRgba.Success)
            {
                byte r = ParseRgbChannel(mRgba.Groups[1].Value);
                byte g = ParseRgbChannel(mRgba.Groups[2].Value);
                byte b = ParseRgbChannel(mRgba.Groups[3].Value);
                byte a = 255;
                if (mRgba.Groups[4].Success)
                {
                    string aStr = mRgba.Groups[4].Value.Trim();
                    double aVal;
                    if (aStr.EndsWith("%"))
                    {
                        if (double.TryParse(aStr.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out aVal))
                            a = (byte)Math.Max(0, Math.Min(255, Math.Round(aVal / 100.0 * 255.0)));
                    }
                    else if (double.TryParse(aStr, NumberStyles.Float, CultureInfo.InvariantCulture, out aVal))
                    {
                        if (aVal <= 1.0) a = (byte)Math.Max(0, Math.Min(255, Math.Round(aVal * 255.0)));
                        else a = (byte)Math.Max(0, Math.Min(255, Math.Round(aVal)));
                    }
                }
                color = Color.FromArgb(a, r, g, b);
                return true;
            }

            // Named WPF/CSS colors
            try
            {
                object obj = ColorConverter.ConvertFromString(s);
                if (obj is Color)
                {
                    color = (Color)obj;
                    return true;
                }
            }
            catch { }

            return false;
        }

        private static byte ParseRgbChannel(string token)
        {
            string t = token.Trim();
            double v;
            if (t.EndsWith("%"))
            {
                if (double.TryParse(t.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                    return (byte)Math.Max(0, Math.Min(255, Math.Round(v / 100.0 * 255.0)));
            }
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return (byte)Math.Max(0, Math.Min(255, Math.Round(v)));
            return 0;
        }

        public static Brush ParseBrush(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string s = input.Trim();

            // Support CSS linear-gradient(angle, color1, color2, ...)
            if (s.StartsWith("linear-gradient(", StringComparison.OrdinalIgnoreCase) && s.EndsWith(")"))
            {
                string inner = s.Substring(16, s.Length - 17).Trim();
                List<string> args = SplitTopLevelArgs(inner);
                if (args.Count >= 2)
                {
                    double angleDeg = 180.0; // CSS default top-to-bottom
                    int startIdx = 0;
                    string first = args[0].Trim().ToLowerInvariant();
                    if (first.EndsWith("deg"))
                    {
                        double deg;
                        if (double.TryParse(first.Replace("deg", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out deg))
                        {
                            angleDeg = deg;
                            startIdx = 1;
                        }
                    }
                    else if (first == "to right") { angleDeg = 90; startIdx = 1; }
                    else if (first == "to left") { angleDeg = 270; startIdx = 1; }
                    else if (first == "to top") { angleDeg = 0; startIdx = 1; }
                    else if (first == "to bottom") { angleDeg = 180; startIdx = 1; }
                    else if (first == "to bottom right") { angleDeg = 135; startIdx = 1; }
                    else if (first == "to top right") { angleDeg = 45; startIdx = 1; }

                    List<Color> colors = new List<Color>();
                    for (int i = startIdx; i < args.Count; i++)
                    {
                        // Strip optional percentage stop like "#000 40%"
                        string cPart = args[i].Trim();
                        Color col;
                        if (!TryParseColor(cPart, out col))
                        {
                            int lastSpace = cPart.LastIndexOf(' ');
                            if (lastSpace > 0) TryParseColor(cPart.Substring(0, lastSpace).Trim(), out col);
                        }
                        if (col != Colors.Transparent || cPart.IndexOf("transparent", StringComparison.OrdinalIgnoreCase) >= 0)
                            colors.Add(col);
                    }

                    if (colors.Count >= 2)
                    {
                        // Convert CSS bearing (0=up, 90=right, 180=down) to WPF StartPoint/EndPoint
                        double rad = (angleDeg - 90.0) * Math.PI / 180.0;
                        double dx = Math.Cos(rad) * 0.5;
                        double dy = Math.Sin(rad) * 0.5;
                        LinearGradientBrush lgb = new LinearGradientBrush
                        {
                            StartPoint = new Point(0.5 - dx, 0.5 - dy),
                            EndPoint = new Point(0.5 + dx, 0.5 + dy)
                        };
                        for (int i = 0; i < colors.Count; i++)
                        {
                            double offset = (double)i / (colors.Count - 1);
                            lgb.GradientStops.Add(new GradientStop(colors[i], offset));
                        }
                        return lgb;
                    }
                }
            }

            Color solid;
            if (TryParseColor(s, out solid))
            {
                return new SolidColorBrush(solid);
            }
            return null;
        }

        private static List<string> SplitTopLevelArgs(string input)
        {
            List<string> res = new List<string>();
            int depth = 0;
            int start = 0;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '(') depth++;
                else if (c == ')' && depth > 0) depth--;
                else if (c == ',' && depth == 0)
                {
                    res.Add(input.Substring(start, i - start).Trim());
                    start = i + 1;
                }
            }
            if (start < input.Length) res.Add(input.Substring(start).Trim());
            return res;
        }

        public static bool TryParsePx(string input, out double px)
        {
            px = 0;
            if (string.IsNullOrWhiteSpace(input)) return false;
            string s = input.Trim().ToLowerInvariant();
            if (s == "none" || s == "0") { px = 0; return true; }
            if (s.EndsWith("px")) s = s.Substring(0, s.Length - 2).Trim();
            else if (s.EndsWith("pt")) s = s.Substring(0, s.Length - 2).Trim();
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out px);
        }

        public static bool TryParseThickness(string input, out Thickness t)
        {
            t = new Thickness(0);
            if (string.IsNullOrWhiteSpace(input)) return false;
            string[] parts = input.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            List<double> nums = new List<double>();
            foreach (string p in parts)
            {
                double v;
                if (TryParsePx(p, out v)) nums.Add(Math.Max(0, v));
            }
            if (nums.Count == 1) { t = new Thickness(nums[0]); return true; }
            if (nums.Count == 2) { t = new Thickness(nums[1], nums[0], nums[1], nums[0]); return true; } // CSS: top/bottom, left/right
            if (nums.Count == 3) { t = new Thickness(nums[1], nums[0], nums[1], nums[2]); return true; }
            if (nums.Count >= 4) { t = new Thickness(nums[3], nums[0], nums[1], nums[2]); return true; } // CSS: top right bottom left -> WPF: left top right bottom
            return false;
        }

        public static bool TryParseCornerRadius(string input, out CornerRadius cr)
        {
            cr = new CornerRadius(0);
            if (string.IsNullOrWhiteSpace(input)) return false;
            string[] parts = input.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            List<double> nums = new List<double>();
            foreach (string p in parts)
            {
                double v;
                if (TryParsePx(p, out v)) nums.Add(Math.Max(0, v));
            }
            if (nums.Count == 1) { cr = new CornerRadius(nums[0]); return true; }
            if (nums.Count == 2) { cr = new CornerRadius(nums[0], nums[1], nums[0], nums[1]); return true; }
            if (nums.Count >= 4) { cr = new CornerRadius(nums[0], nums[1], nums[2], nums[3]); return true; }
            return false;
        }

        public static DropShadowEffect ParseBoxShadow(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            string s = input.Trim();
            if (string.Equals(s, "none", StringComparison.OrdinalIgnoreCase)) return null;

            // Extract color token (rgba(...) or #hex or named color at end or start)
            Color shadowColor = Color.FromArgb(160, 0, 0, 0);
            string withoutColor = s;

            Match mRgba = Regex.Match(s, @"rgba?\([^)]+\)", RegexOptions.IgnoreCase);
            if (mRgba.Success)
            {
                Color c;
                if (TryParseColor(mRgba.Value, out c)) shadowColor = c;
                withoutColor = s.Replace(mRgba.Value, " ").Trim();
            }
            else
            {
                string[] tokens = s.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                List<string> keep = new List<string>();
                foreach (string tok in tokens)
                {
                    double dummy;
                    Color c;
                    if (!TryParsePx(tok, out dummy) && TryParseColor(tok, out c))
                        shadowColor = c;
                    else
                        keep.Add(tok);
                }
                withoutColor = string.Join(" ", keep.ToArray());
            }

            string[] numToks = withoutColor.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            double offX = 0, offY = 0, blur = 14;
            if (numToks.Length >= 1) TryParsePx(numToks[0], out offX);
            if (numToks.Length >= 2) TryParsePx(numToks[1], out offY);
            if (numToks.Length >= 3) TryParsePx(numToks[2], out blur);

            double depth = Math.Sqrt(offX * offX + offY * offY);
            double dir = depth > 0.01 ? (Math.Atan2(-offY, offX) * 180.0 / Math.PI) : 0.0;
            if (dir < 0) dir += 360.0;

            return new DropShadowEffect
            {
                Color = Color.FromRgb(shadowColor.R, shadowColor.G, shadowColor.B),
                Opacity = shadowColor.A / 255.0,
                BlurRadius = Math.Max(0, Math.Min(48, blur)),
                ShadowDepth = Math.Min(24, depth),
                Direction = dir
            };
        }

        public static void ApplyToBorder(Border card, Dictionary<string, string> props, bool skipBorderForEditMode)
        {
            if (card == null || props == null || props.Count == 0) return;

            string val;
            if (props.TryGetValue("background", out val) || props.TryGetValue("background-color", out val))
            {
                Brush b = ParseBrush(val);
                if (b != null) card.Background = b;
            }

            if (!skipBorderForEditMode)
            {
                if (props.TryGetValue("border", out val))
                {
                    ApplyBorderShorthand(card, val);
                }
                if (props.TryGetValue("border-width", out val))
                {
                    Thickness bt;
                    if (TryParseThickness(val, out bt)) card.BorderThickness = bt;
                }
                double sidePx;
                Thickness curT = card.BorderThickness;
                bool sideChanged = false;
                if (props.TryGetValue("border-left-width", out val) && TryParsePx(val, out sidePx)) { curT.Left = sidePx; sideChanged = true; }
                if (props.TryGetValue("border-top-width", out val) && TryParsePx(val, out sidePx)) { curT.Top = sidePx; sideChanged = true; }
                if (props.TryGetValue("border-right-width", out val) && TryParsePx(val, out sidePx)) { curT.Right = sidePx; sideChanged = true; }
                if (props.TryGetValue("border-bottom-width", out val) && TryParsePx(val, out sidePx)) { curT.Bottom = sidePx; sideChanged = true; }
                if (sideChanged) card.BorderThickness = curT;

                if (props.TryGetValue("border-color", out val))
                {
                    Brush bb = ParseBrush(val);
                    if (bb != null) card.BorderBrush = bb;
                }
            }

            if (props.TryGetValue("border-radius", out val))
            {
                CornerRadius cr;
                if (TryParseCornerRadius(val, out cr)) card.CornerRadius = cr;
            }

            if (props.TryGetValue("padding", out val))
            {
                Thickness pad;
                if (TryParseThickness(val, out pad)) card.Padding = pad;
            }

            if (props.TryGetValue("opacity", out val))
            {
                double op;
                if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out op))
                    card.Opacity = Math.Max(0.0, Math.Min(1.0, op));
            }
            else
            {
                card.Opacity = 1.0;
            }

            if (props.TryGetValue("box-shadow", out val))
            {
                card.Effect = ParseBoxShadow(val);
            }
        }

        public static void ApplyToTextBlock(TextBlock tb, Dictionary<string, string> props)
        {
            if (tb == null || props == null || props.Count == 0) return;
            string val;
            if (props.TryGetValue("color", out val))
            {
                Brush b = ParseBrush(val);
                if (b != null) tb.Foreground = b;
            }
            if (props.TryGetValue("font-size", out val))
            {
                double fs;
                if (TryParsePx(val, out fs) && fs >= 7 && fs <= 96) tb.FontSize = fs;
            }
            if (props.TryGetValue("font-family", out val))
            {
                FontFamily ff = ParseFontFamily(val);
                if (ff != null) tb.FontFamily = ff;
            }
            if (props.TryGetValue("font-weight", out val))
            {
                tb.FontWeight = ParseFontWeight(val);
            }
            if (props.TryGetValue("opacity", out val))
            {
                double op;
                if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out op))
                    tb.Opacity = Math.Max(0.0, Math.Min(1.0, op));
            }
        }

        private static void ApplyBorderShorthand(Border card, string val)
        {
            string s = val.Trim();
            if (string.Equals(s, "none", StringComparison.OrdinalIgnoreCase) || s == "0")
            {
                card.BorderThickness = new Thickness(0);
                card.BorderBrush = Brushes.Transparent;
                return;
            }

            // Pull out rgba(...) if present first
            Match mRgba = Regex.Match(s, @"rgba?\([^)]+\)", RegexOptions.IgnoreCase);
            if (mRgba.Success)
            {
                Brush b = ParseBrush(mRgba.Value);
                if (b != null) card.BorderBrush = b;
                s = s.Replace(mRgba.Value, " ");
            }

            string[] tokens = s.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string tok in tokens)
            {
                string low = tok.ToLowerInvariant();
                if (low == "solid" || low == "dashed" || low == "dotted" || low == "double") continue;
                double px;
                if ((low.EndsWith("px") || low.EndsWith("pt") || low == "0" || char.IsDigit(low[0])) && TryParsePx(tok, out px))
                {
                    card.BorderThickness = new Thickness(Math.Max(0, Math.Min(16, px)));
                }
                else
                {
                    Brush b = ParseBrush(tok);
                    if (b != null) card.BorderBrush = b;
                }
            }
        }

        public static FontFamily ParseFontFamily(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string cleaned = raw.Replace("\"", "").Replace("'", "").Trim();
            if (string.IsNullOrEmpty(cleaned)) return null;
            try
            {
                return new FontFamily(cleaned);
            }
            catch { return null; }
        }

        public static FontWeight ParseFontWeight(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s == "bold" || s == "700") return FontWeights.Bold;
            if (s == "extrabold" || s == "800") return FontWeights.ExtraBold;
            if (s == "black" || s == "900") return FontWeights.Black;
            if (s == "semibold" || s == "600") return FontWeights.SemiBold;
            if (s == "medium" || s == "500") return FontWeights.Medium;
            if (s == "light" || s == "300") return FontWeights.Light;
            if (s == "thin" || s == "100" || s == "200") return FontWeights.Thin;
            return FontWeights.Normal;
        }

        public static string CombineAndLoad(string themesDir, string fileName, string inlineCss)
        {
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                string path = Path.IsPathRooted(fileName) ? fileName : Path.Combine(themesDir ?? "", fileName);
                try
                {
                    if (File.Exists(path))
                    {
                        sb.AppendLine(File.ReadAllText(path, Encoding.UTF8));
                    }
                }
                catch { }
            }
            if (!string.IsNullOrWhiteSpace(inlineCss))
            {
                sb.AppendLine(inlineCss);
            }
            return sb.ToString();
        }

        public static List<string> ListThemeCssFiles(string themesDir)
        {
            List<string> files = new List<string>();
            try
            {
                if (!string.IsNullOrEmpty(themesDir) && Directory.Exists(themesDir))
                {
                    string[] found = Directory.GetFiles(themesDir, "*.css");
                    Array.Sort(found, StringComparer.OrdinalIgnoreCase);
                    foreach (string f in found)
                    {
                        files.Add(Path.GetFileName(f));
                    }
                }
            }
            catch { }
            return files;
        }
    }
}
