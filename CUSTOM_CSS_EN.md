# panelTrigger — Custom CSS Theme Guide (EN)

`panelTrigger` includes a native Custom CSS styling engine so you can customize borders, colors, `linear-gradient(...)` backgrounds, asymmetric corner radii, fonts, glow/shadows, and per-widget styles.

---

## 1. Quick Start

1. Open the **`themes/`** folder next to `panelTrigger.exe` (or click **Settings → Appearance → Themes folder**).
2. Create a new `.css` file, for example `my-theme.css` (or copy one of the bundled templates: `example-cyber-glow.css` or `example-snowblind-blueprint.css`).
3. In the app, go to **Settings → Appearance → Custom CSS**:
   - Toggle **Enable Custom CSS** on.
   - Pick your `.css` file from the **Stylesheet from themes folder** dropdown (or type quick rules directly in the inline editor below).
4. **Live Hot-Reload:** Whenever you edit and save a `.css` file in Notepad, VS Code, or any editor, `panelTrigger` automatically reloads it on your Snowblind panel within ~0.2 s without restarting.

---

## 2. Global Variables (`:root`)

The fastest way to theme the entire HUD is using `:root` variables. You can also reference your own custom variables anywhere with `var(--my-var)`.

| Variable | Description | Example |
|---|---|---|
| `--bg` | Background of all widget cards (solid color or gradient) | `rgba(14, 15, 20, 0.85)` |
| `--border-color` | Default card border color | `rgba(0, 229, 255, 0.8)` |
| `--border-width` | Default card border thickness | `2px` |
| `--border-radius` | Default card corner radius | `14px` |
| `--padding` | Inner spacing inside cards | `10px 14px` |
| `--accent` | Primary accent color (Play button, bars, sliders) | `#00E5FF` |
| `--accent-fg` | Icon/text color on top of accent fills | `#081018` |
| `--text` | Primary text color | `#FFFFFF` |
| `--text-muted` | Secondary / muted text color | `rgba(220, 230, 240, 0.72)` |
| `--pill-bg` | Background of pill buttons & inactive tiles | `rgba(255, 255, 255, 0.12)` |
| `--track-bg` | Slider & progress bar track background | `rgba(255, 255, 255, 0.22)` |
| `--hover-bg` | Hover state background | `rgba(255, 255, 255, 0.18)` |
| `--active-bg` | Active queue row / active HA tile fill | `rgba(0, 229, 255, 0.25)` |
| `--font-family` | Base font family across the overlay | `"Consolas"` or `"Segoe UI"` |
| `--font-weight` | Global text thickness (`light`, `normal`, `semibold`, `bold`, `extrabold`) | `bold` |
| `--shadow-color` | Default card shadow / glow color | `rgba(0, 229, 255, 0.5)` |
| `--shadow-blur` | Default shadow / glow blur radius | `16px` |

---

## 3. Supported CSS Selectors

### Cards & Containers
| Selector | Target |
|---|---|
| `.panel-card` (aliases: `.card`, `.widget`) | All widget cards on the panel |
| `.widget-music` | Music Player widget card |
| `.widget-clock` | Clock widget card |
| `.widget-hardware` | Hardware Monitor widget card (CPU/GPU/RAM) |
| `.widget-network` | Network speed widget card |
| `.widget-audioviz` | Audio Visualizer widget card |
| `.widget-storage` | Storage & Uptime widget card |
| `.widget-ha` | Home Assistant Dashboard widget card |
| `.widget-note` | Custom Note widget card |
| `.flyout` | Floating side panel for Playlists & Queue |
| `.status-pill` | Floating status badges (mouse unlock, moved window) |

### Inner Elements & Typography
| Selector | Target |
|---|---|
| `.clock-time` | Main clock digits (`color`, `font-family`, `font-size`, `font-weight`) |
| `.clock-date` | Date text below the clock |
| `.music-title` | Currently playing track title |
| `.music-artist` | Currently playing artist name |
| `.note-title` | Custom Note heading |
| `.note-body` | Custom Note body text |
| `.viz-bar` | Individual visualizer bars (`background`, `border-radius`, `opacity`) |
| `.ha-tile` | Inactive Home Assistant dashboard tile |
| `.ha-tile.active` | Active / turned-on Home Assistant tile |

---

## 4. Supported CSS Properties & Value Formats

| Property | Examples |
|---|---|
| `background` / `background-color` | `#0E0F14`, `#00E5FF80`, `rgba(10, 14, 24, 0.85)`, `transparent`, `linear-gradient(135deg, #09101E, #1D0B2B)` |
| `border` | `2px solid #00E5FF`, `1.5px solid rgba(255,255,255,0.4)`, `none` |
| `border-width` | `2px` or 4-side `2px 2px 2px 6px` (top, right, bottom, left — great for an accent stripe!) |
| `border-top-width`, `border-right-width`, `border-bottom-width`, `border-left-width` | `4px` |
| `border-color` | `#FFFFFF`, `rgba(0, 0, 0, 0.9)`, `linear-gradient(90deg, #FF3AA0, #00E5FF)` |
| `border-radius` | `14px` or 4-corner `18px 4px 18px 4px` (top-left, top-right, bottom-right, bottom-left) |
| `padding` | `12px`, `10px 14px`, or `8px 12px 8px 14px` |
| `box-shadow` | `0 0 18px rgba(0, 229, 255, 0.45)`, `0 4px 14px rgba(0,0,0,0.6)`, `none` |
| `color` | `#FFFFFF`, `rgba(255, 255, 255, 0.8)` |
| `opacity` | `0.0` to `1.0` |
| `font-family` | `"Consolas"`, `"Cascadia Mono"`, `"Segoe UI"` |
| `font-size` | `38px` (range 7–96 px) |
| `font-weight` | `thin`, `light`, `normal`, `medium`, `semibold`, `bold`, or `100`–`900` |

> **Hex color note:** Supports `#RGB`, `#RGBA`, `#RRGGBB`, and standard CSS `#RRGGBBAA` (last two hex digits = alpha).

---

## 5. Tips for Transparent Snowblind LCD Panels

- **White = transparent, Black = opaque:** On a Snowblind side panel, maximum readability comes either from **dark cards with crisp white text**, or **nearly transparent cards (`rgba(255, 255, 255, 0.15)`) framed with thick black borders (`border: 2.5px solid #000`)**.
- **Accent border stripe:** Try `border-width: 1px 1px 1px 4px;` for a clean architectural left edge.
- **Layering file + inline tweaks:** If you pick a `.css` file and also enter rules in the *Inline CSS* box in Settings, the inline CSS is appended last so you can quickly tweak individual properties.

---

## 6. Complete Example — Minimal Accent Border

```css
:root {
  --bg: rgba(12, 12, 16, 0.82);
  --border-color: rgba(255, 255, 255, 0.65);
  --border-width: 1.5px;
  --border-radius: 10px;
  --accent: #FF3056;
  --text: #F5F5F8;
}

.panel-card {
  border-width: 1px 1px 1px 4px;
  border-color: var(--border-color);
}

.widget-clock {
  border-color: var(--accent);
}

.clock-time {
  font-family: "Consolas";
  font-weight: 700;
}

.viz-bar {
  background: linear-gradient(180deg, #FF3056, #FFFFFF);
  border-radius: 2px;
}
```
