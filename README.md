# TaskbarSpeedo

A simple, lightweight taskbar network‑speed monitor for **Windows 11**.

It lives in the notification area (system tray) and draws your live download/upload
speed right there — with an optional floating readout bar you can place anywhere.

- **Portable** — a single `TaskbarSpeedo.exe`, no installer, no admin rights.
- **No runtime to install** — targets the .NET Framework 4.x that ships with Windows 11.
- **Tiny footprint** — ~44 KB exe, ~10 MB RAM. By default it only samples while you hover it, so an idle tray costs almost no CPU.
- **Customizable** — units, colors, fonts, update interval, adapter, autostart, optional speed graph, and more.

---

## Display modes

| Mode | What you get |
|------|--------------|
| **Glyph** (default) | One static ↓↑ arrows icon; the live speed shows in the hover tooltip. The most legible, native‑looking option. |
| **Combined** | One tray icon with numbers: download (↓) on the top line, upload (↑) on the bottom. |
| **Dual** | Two tray icons with numbers — one ↓ download, one ↑ upload. |
| **Off** | No tray icon (use the floating bar instead). |
| **Floating bar** | A frameless, always‑on‑top readout (`↓ 1.24 MB/s   ↑ 0.31 MB/s`). Drag it anywhere; position is remembered. Optional click‑through, lock, and a **speed graph**. |

> **Why Glyph is the default:** a tray icon is a fixed small square, so multi‑character
> speed values can't be as large as the taskbar clock. Glyph mode keeps a crisp icon and
> puts the exact speed in the tooltip; the **floating bar** gives large, always‑visible text.

Hover any tray icon for the full `↓ / ↑` tooltip. **Double‑click** a tray icon or
**right‑click → Settings…** to configure everything.

### Power use — hover to activate

By default the widget is **idle until you look at it**: the sampling timer is stopped, so a
tray‑only setup uses almost no CPU. Moving the mouse over a tray icon wakes it, it shows the
live speed while you're there (plus a few seconds after), then it sleeps again.

- Turn on **Always active** (Settings → General) to keep it sampling continuously — handy for
  the Combined/Dual tray numbers.
- Showing the **floating bar** forces continuous sampling automatically, since the bar is an
  always‑visible readout.

### Speed graph

Enable **Show speed graph** (Settings → Floating bar) and then **left‑click the tray icon** to
open a small "network monitor" flyout: the current speed on top with a sparkline of the last few
seconds beneath — download as a filled area, upload as a line, auto‑scaled to the peak. Click
away to close it. The same graph is also drawn in the floating bar when the bar is shown. The
window length is set by **Graph window (s)** (default 10). Off by default.

---

## Getting it

### Download
Grab `TaskbarSpeedo.exe` and run it. That's the whole install. Put it wherever you like —
it keeps its settings next to itself (see below), so it travels well on a USB stick.

### Build from source
No .NET SDK required — the build uses the Roslyn compiler from **Visual Studio Build Tools**
against the .NET Framework that's already on Windows.

```powershell
pwsh -File build.ps1          # -> dist\TaskbarSpeedo.exe
pwsh -File build.ps1 -Run     # build, then launch
```

Requirements:
- Windows 10/11
- Visual Studio 2019/2022 **Build Tools** (or full VS) with the C# compiler
- .NET Framework 4.8 (built into Windows 11)

---

## Settings

Configure via **right‑click → Settings…**, or edit the plain‑text `TaskbarSpeedo.ini`
while the app is closed.

**Where it's stored (portable‑first):**
1. `TaskbarSpeedo.ini` **next to the exe** — used if that folder is writable (portable mode).
2. `%AppData%\TaskbarSpeedo\TaskbarSpeedo.ini` — fallback when the exe folder is read‑only
   (e.g. installed under `Program Files`).

### Keys

| Key | Values | Notes |
|-----|--------|-------|
| `Adapter` | `Auto` or a NIC name | `Auto` aggregates all active adapters |
| `IntervalMs` | `250`–`10000` | sample period (ms) |
| `Unit` | `Auto`, `KBps`, `MBps`, `Kbps`, `Mbps` | `Auto` = adaptive B/KB/MB per second |
| `AlwaysActive` | `True` / `False` | `False` = sample only while hovered (power‑saving default) |
| `TrayMode` | `Glyph`, `Combined`, `Dual`, `Off` | `Glyph` = static ↓↑ icon + speed on hover |
| `TrayFont` | font family name | |
| `TrayDownColor` / `TrayUpColor` / `TrayBackColor` | `#AARRGGBB` | back `#00000000` = transparent |
| `ShowFloatingBar` | `True` / `False` | |
| `FloatX` / `FloatY` | pixels | `-1` = auto‑place near the tray |
| `BarFont` / `BarFontSize` | family / points | |
| `BarDownColor` / `BarUpColor` / `BarBackColor` | `#AARRGGBB` | |
| `BarOpacity` | `10`–`100` | percent |
| `BarClickThrough` | `True` / `False` | let clicks pass through the bar |
| `BarLocked` | `True` / `False` | disable dragging |
| `ShowGraph` | `True` / `False` | draw a speed sparkline in the floating bar |
| `GraphSeconds` | `3`–`120` | width of the graph's history window (seconds) |
| `StartWithWindows` | `True` / `False` | per‑user `HKCU\...\Run`, no admin |

---

## Notes

- **Start with Windows** adds a per‑user entry under
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` pointing at the current exe path —
  no admin rights, and it moves with the exe if you re‑enable it from a new location.
- **DPI:** the app is system‑DPI aware, so tray icons and the bar stay crisp on scaled
  displays (e.g. 150 % / 200 %).
- **Why a tray icon and not a “deskband”?** Windows 11 removed the old deskband API that
  tools like NetSpeedMonitor used, so a rendered tray icon (plus the optional floating bar)
  is the reliable, lightweight way to show speed on the taskbar.

## License
See [LICENSE](LICENSE).
