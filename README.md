# panelTrigger

**by bojler** · [bojler.org](https://bojler.org) · [GitHub Releases](https://github.com/Jendys777/panelTrigger/releases)

Lehký, nativní modulární HUD / overlay pro průhledné bočnice (**PC Snowblind LCD**) a sekundární Windows displeje — navržený pro bezproblémový chod s **Wallpaper Engine**, **YouTube Music (Chrome)**, **Home Assistant** a reálným **WASAPI FFT audio vizualizérem**.

> *Lightweight native Windows modular HUD/overlay built for transparent PC Snowblind LCD side panels and secondary displays, featuring YouTube Music control, Home Assistant tile dashboard, WASAPI FFT visualizer, per-monitor color calibration, Custom CSS hot-reload, and a hardware inverting mouse cursor.*

---

## Hlavní funkce / Features

- **Volné magnetické rozložení (OBS / Figma styl)** — přetáhni libovolný widget kamkoli na displeji s magnetickým přichycením k okrajům i ostatním widgetům (`Shift` vypíná snap), změň velikost za pravý dolní roh; editační lišta automaticky uhýbá a lze ji přepnout nahoru/dolů.
- **YouTube Music (Chrome Bridge)** — kompaktní přehrávač s plynulým scrollováním dlouhých názvů skladeb, ovládáním hlasitosti, lajkováním a vysouvacím bočním panelem pro **Playlisty, skladby i Frontu**.
- **WASAPI Loopback FFT Audio Vizualizér** — reálné logaritmické spektrum (8–128 čárek nebo *Auto* podle šířky), režim *Sloupce zdola* / *Symetrická vlna*, **barevné vršky (Peak Accent)** a automatické přepojení při změně sluchátek/reproduktorů.
- **Home Assistant Dashboard** — adaptivní dlaždicový dashboard senzorů i ovladatelných světel, spínačů, scén a skriptů.
- **Hardware, Síť, Disky & Uptime, Hodiny, Vlastní text** — nativní senzory (NVIDIA NVML, Win32, WMI) s minimální zátěží CPU.
- **7 motivů + vlastní nastavení pro každý motiv** — samostatné okraje (tloušťka, krytí, barva), zaoblení rohů, odsazení, krytí pozadí (až 100 %), vlastní barvy, **tloušťka textu** (`Light`–`ExtraBold`) a stín/záře + živý náhled karty.
- **Vlastní presety (`custom\`)** — ukládání a načítání kompletních konfigurací do složky `custom\`, přičemž každý uložený preset se automaticky zobrazí i jako volitelný motiv v sekci **Vlastní (Custom)**.
- **Custom CSS + živý Hot-Reload** — vlastní `.css` soubory ve složce `themes\` s podporou `:root` proměnných, `linear-gradient(...)`, 4stranného `border-width`, 4rohého `border-radius`, `box-shadow` i stylování jednotlivých widgetů.
  - Český návod: [CUSTOM_CSS_CZ.md](CUSTOM_CSS_CZ.md)
  - English guide: [CUSTOM_CSS_EN.md](CUSTOM_CSS_EN.md)
- **Kalibrace barev Snowblind panelu & Anti-Night-Light** — per-monitor jas, kontrast a gamma (jako NVIDIA Control Panel) + automatické potlačení žlutého nádechu Windows Nočního osvětlení pouze na Snowblind displeji.
- **Hardwarový invertující kurzor & ochrana displeje** — nativní Win32 XOR kurzor s kroužkem přímo na šipce (0 ms zpoždění, invertuje pixely pod sebou), bariéra přejezdu myši s klávesou `Alt` a blokování cizích oken s whitelistem.
- **Přepínání jazyka (Čeština / English)** — okamžité přepnutí celého rozhraní v **Nastavení → Obecné**.
- **Vestavěný Update Manager** — automatická kontrola a 1-click aktualizace z GitHub Releases.

---

## Rychlá instalace / Quick Start

1. Stáhni nejnovější **`panelTrigger-v1.0.0.zip`** ze sekce [Releases](https://github.com/Jendys777/panelTrigger/releases) a rozbal ho do libovolné složky (např. `C:\panelTrigger`).
2. Spusť **`panelTrigger.exe`** (ikona se objeví v oznamovací oblasti u hodin).
3. Pro ovládání YouTube Music v Chrome:
   - Otevři `chrome://extensions`
   - Zapni **Režim pro vývojáře (Developer mode)**
   - Klikni na **Načíst rozbalené (Load unpacked)** a vyber složku **`chrome-extension`**.
4. Otevři `music.youtube.com` a v **Nastavení** (`OK` / `Apply` / `Cancel`) si vyber cílový Snowblind monitor a vzhled.

---

## Kompilace ze zdrojového kódu / Build from Source

Nevyžaduje .NET SDK ani Node.js — kompiluje se nativním Windows `.NET Framework 4.8` kompilátorem (`csc.exe`):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Výstupem je samostatný `panelTrigger.exe` se zabudovanou ikonkou. Případně můžeš spustit `install-to-C.bat` pro zkopírování a kompilaci přímo do `C:\panelTrigger`.

---

## Struktura projektu / Project Structure

```text
panelTrigger/
├── src/                  # C# / WPF zdrojové kódy + app.ico + app.manifest
├── chrome-extension/     # Chrome MV3 doplněk pro YouTube Music
├── themes/               # Ukázkové Custom CSS motivy
├── custom/               # Uložené uživatelské presety & vlastní motivy (.json)
├── build.ps1             # Nativní build skript (csc.exe)
├── install-to-C.bat      # Rychlá lokální instalace do C:\panelTrigger
├── CUSTOM_CSS_CZ.md      # Návod pro Custom CSS (CZ)
└── CUSTOM_CSS_EN.md      # Custom CSS guide (EN)
```
