# panelTrigger — Návod pro tvorbu Custom CSS motivů (CZ)

`panelTrigger` podporuje vlastní CSS styly, kterými můžeš detailně upravit okraje, barvy, přechody (`linear-gradient`), zaoblení jednotlivých rohů, písma, stíny/záři i stylování konkrétních widgetů zvlášť.

---

## 1. Rychlý start

1. Otevři složku **`themes/`** vedle `panelTrigger.exe` (nebo v aplikaci **Nastavení → Vzhled → Složka themes**).
2. Vytvoř nový soubor s příponou `.css`, například `muj-motiv.css` (nebo zkopíruj jeden z připravených příkladů `example-cyber-glow.css` / `example-snowblind-blueprint.css`).
3. V aplikaci jdi do **Nastavení → Vzhled → Custom CSS**:
   - Zapni **Povolit Custom CSS**.
   - V roletce **Soubor ze složky themes** vyber svůj `.css` soubor (nebo napiš krátký CSS kód přímo do textového pole níže).
4. **Živý náhled (Hot-Reload):** Kdykoliv soubor `.css` upravíš a uložíš (v Poznámkovém bloku, VS Code apod.), `panelTrigger` ho automaticky do ~0,2 s znovu načte přímo na panelu bez restartu.

---

## 2. Globální proměnné (`:root`)

Nejrychlejší cesta k celému vlastnímu motivu je blok `:root`. Všechny proměnné můžeš navíc použít jinde pomocí `var(--nazev)`.

| Proměnná | Význam | Příklad hodnoty |
|---|---|---|
| `--bg` | Pozadí všech karet (barva nebo gradient) | `rgba(14, 15, 20, 0.85)` |
| `--border-color` | Barva okraje karet | `rgba(0, 229, 255, 0.8)` |
| `--border-width` | Tloušťka okraje karet | `2px` |
| `--border-radius` | Zaoblení rohů karet | `14px` |
| `--padding` | Vnitřní odsazení karet | `10px 14px` |
| `--accent` | Hlavní barva akcentu (tlačítko Play, sloupce, posuvníky) | `#00E5FF` |
| `--accent-fg` | Barva ikony/textu na akcentním tlačítku | `#081018` |
| `--text` | Hlavní barva textu | `#FFFFFF` |
| `--text-muted` | Vedlejší / tlumená barva textu | `rgba(220, 230, 240, 0.72)` |
| `--pill-bg` | Pozadí pilulek a dlaždic | `rgba(255, 255, 255, 0.12)` |
| `--track-bg` | Pozadí dráhy posuvníků a progress barů | `rgba(255, 255, 255, 0.22)` |
| `--hover-bg` | Barva při najetí myší | `rgba(255, 255, 255, 0.18)` |
| `--active-bg` | Pozadí aktivního řádku / aktivní HA dlaždice | `rgba(0, 229, 255, 0.25)` |
| `--font-family` | Výchozí písmo v celém overlayi | `"Consolas"` nebo `"Segoe UI"` |
| `--font-weight` | Globální tloušťka textu (`light`, `normal`, `semibold`, `bold`, `extrabold`) | `bold` |
| `--shadow-color` | Barva stínu / záře kolem karet | `rgba(0, 229, 255, 0.5)` |
| `--shadow-blur` | Rozmazání stínu / záře | `16px` |

---

## 3. Dostupné CSS selektory

### Karty a kontejnery
| Selektor | Co styluje |
|---|---|
| `.panel-card` (také `.card`, `.widget`) | Všechny widgetové karty na panelu |
| `.widget-music` | Karta hudebního přehrávače |
| `.widget-clock` | Karta hodin |
| `.widget-hardware` | Karta HW monitoringu (CPU/GPU/RAM) |
| `.widget-network` | Karta síťového provozu |
| `.widget-audioviz` | Karta audio vizualizéru |
| `.widget-storage` | Karta disků & uptime |
| `.widget-ha` | Karta Home Assistant dashboardu |
| `.widget-note` | Karta vlastního textu |
| `.flyout` | Vysouvací boční panel playlistů a fronty |
| `.status-pill` | Plovoucí štítky (odemčení myši, přesunuté okno) |

### Vnitřní prvky a typografie
| Selektor | Co styluje |
|---|---|
| `.clock-time` | Velký čas v hodinách (`color`, `font-family`, `font-size`, `font-weight`) |
| `.clock-date` | Datum pod hodinami |
| `.music-title` | Název aktuální skladby |
| `.music-artist` | Interpret skladby |
| `.note-title` | Nadpis ve widgetu Vlastní text |
| `.note-body` | Tělo textu ve widgetu Vlastní text |
| `.viz-bar` | Jednotlivé sloupce vizualizéru (`background`, `border-radius`, `opacity`) |
| `.ha-tile` | Neaktivní dlaždice v Home Assistant dashboardu |
| `.ha-tile.active` | Zapnutá / aktivní dlaždice v Home Assistant dashboardu |

---

## 4. Podporované CSS vlastnosti a formáty hodnot

| Vlastnost | Příklady |
|---|---|
| `background` / `background-color` | `#0E0F14`, `#00E5FF80`, `rgba(10, 14, 24, 0.85)`, `transparent`, `linear-gradient(135deg, #09101E, #1D0B2B)` |
| `border` | `2px solid #00E5FF`, `1.5px solid rgba(255,255,255,0.4)`, `none` |
| `border-width` | `2px` nebo `2px 2px 2px 6px` (nahoře, vpravo, dole, vlevo — např. tlustý levý pruh!) |
| `border-top-width`, `border-right-width`, `border-bottom-width`, `border-left-width` | `4px` |
| `border-color` | `#FFFFFF`, `rgba(0, 0, 0, 0.9)`, `linear-gradient(90deg, #FF3AA0, #00E5FF)` |
| `border-radius` | `14px` nebo 4 rohy `18px 4px 18px 4px` (levý horní, pravý horní, pravý dolní, levý dolní) |
| `padding` | `12px`, `10px 14px` nebo `8px 12px 8px 14px` |
| `box-shadow` | `0 0 18px rgba(0, 229, 255, 0.45)`, `0 4px 14px rgba(0,0,0,0.6)`, `none` |
| `color` | `#FFFFFF`, `rgba(255, 255, 255, 0.8)` |
| `opacity` | `0.0` až `1.0` |
| `font-family` | `"Consolas"`, `"Cascadia Mono"`, `"Segoe UI"` |
| `font-size` | `38px` (rozsah 7–96 px) |
| `font-weight` | `thin`, `light`, `normal`, `medium`, `semibold`, `bold` nebo `100`–`900` |

> **Poznámka k barvám v hex:** Podporovány jsou formáty `#RGB`, `#RGBA`, `#RRGGBB` i standardní CSS `#RRGGBBAA` (poslední dva znaky jsou průhlednost).

---

## 5. Tipy pro průhlednou Snowblind bočnici

- **Bílá = průhledná, černá = neprůhledná:** Na Snowblind LCD panelu se nejsnáze čtou buď **černé/tmavé karty s ostrým bílým textem**, nebo **vysoce průhledné karty (`rgba(255, 255, 255, 0.15)`) s tlustým černým okrajem (`border: 2.5px solid #000`)**.
- **Výrazný levý okraj:** Zkus `border-width: 1px 1px 1px 4px;` — vypadá minimalisticky a skvěle oddělí widget od tapety.
- **Zkombinuj soubor + rychlé úpravy:** Pokud vybereš `.css` soubor a současně napíšeš pár řádků do pole *Vlastní CSS kód* v Nastavení, inline kód se aplikuje jako poslední a snadno přepíše jen vybrané detaily.

---

## 6. Kompletní příklad — Minimální bílý okraj s akcentem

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
