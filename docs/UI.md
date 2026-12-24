# Nyanitor UI conventions

Nyanitor is a WPF app built mostly in C#: pages are made from code (`Ui.*` helpers) so a `CheckResult` maps straight onto the screen. Follow this when adding a page.

## Tokens

### Colors (`src/PCHealth.App/Theme.cs`)

Every color lives in `Theme.cs`, once per theme. Code uses `Ui.*` or `Theme.P.*`; XAML uses `{DynamicResource Key}`, which `Theme.Apply()` fills in.

| Token | Use | Midnight | Classic |
|---|---|---|---|
| `Bg` (`ContentBg`) | Page background | #17121F | #F3F4F6 |
| `SideBg` | Sidebar | #1C1626 | #FFFFFF |
| `Card` (`CardBg`) | Cards, chart background, tooltips | #221A2E | #FFFFFF |
| `CardBorder` | Card borders, chart grid, scrollbar thumb | #3A2D4C | #E3E6EA |
| `Divider` | Lines between table rows | #2E2440 | #EEF0F2 |
| `Text` | Normal text | #F3ECF8 | #1B1F24 |
| `Muted` | Secondary text: descriptions, labels, legends | #B6A8C8 | #69707A |
| `Faint` | Least important: chevrons, n/a | #85779A | #9AA1AB |
| `Accent` | Pink: Nya, selected menu item, main button, links to more | #FF5FA2 | #2F6FEB |
| `OnAccent` | Text on an Accent background | #2A0D1C | #FFFFFF |
| `Accent2` | Light blue: section headings, sidebar group name, web links | #7CC8FF | #2F6FEB |
| `Ok` / `Warn` / `Bad` / `Unknown` | Status, with a `…Soft` background each | | |
| `OnStatus` | The ✓ ! ✕ ? inside a status icon | | |
| `NyaFur` / `NyaLine` / `NyaGlass` / `NyaCheek` | Janitor Nya | | |

Never write a hex color outside `Theme.cs`. (The two exceptions are `LiveMonitor.cs`, whose chart series colors read well on both themes, and `tools/MakeArt`, which bakes the Midnight colors into the icon.)

A new theme is one more `Palette` in `Theme.cs` plus its name in `Prefs.Themes`.

### Layout

| Part | Holds |
|---|---|
| Sidebar (212 px, 64 px when the window is under 760 px wide) | Nya + name, Overview, a Hardware tree (Motherboard > CPU, GPU, Memory, Storage > drives, Network, Windows; Live charts), a Logs tree (Event Log, BSOD, Drivers, each with a status dot), a Tools tree (Drive speed, CPU stress test, Memory test), Settings at the bottom. Narrow: icons only, no tree |
| Header | Back button (details only), page title, status pill, page tools (range picker), Scan again |
| Notice bar | Yellow cards: no admin rights, PawnIO missing, sensor errors |
| Page | Cards, 14 px apart |

Overview tiles: 5 columns, 3 under 1000 px, 2 under 700 px. Live charts: 4 columns (2 under 1000 px, 1 under 700 px), sized to fit the window. Parts: one tree with a sparkline per row (no sparkline under 700 px). Logs boxes: 3 columns.

A box (`Tile` style) is: a small accent label (CPU, MB, RAM…) or status icon, a light-blue title, a bold headline, up to two muted lines, and optionally one bold live line. Clicking it opens a detail page with a back button to where it came from.

## Components

| Function | What it draws |
|---|---|
| `Ui.T(text, size, fg, weight, margin, wrap)` | Text. Sizes in use: 22 hero title, 15 verdict, 13.5 body, 13 rows, 12.5 sub-lines, 11.5 small labels |
| `Ui.Card(child)` | A rounded card with border |
| `Ui.Icon(level, size)` | Status circle with ✓ ! ✕ ?: readable without telling colors apart. Use it wherever a status is shown alone |
| `Ui.Pill(level)` | Status label, e.g. ● Watch |
| `Ui.Dot(level)` / `Ui.Bullet(level, text)` | Small status dot, and a dotted list line |
| `Ui.Glyph(code)` | A Segoe Fluent Icons glyph |
| `NyaView.Face(mood, size)` | Janitor Nya in pixel art, in the current theme's colors |
| Styles in `App.xaml` | `NavItem`, `ListRow`, `Tile`, `PrimaryButton`, `GhostButton`, and themed `ComboBox` and `ScrollBar` |

## Status

| Level | Label | Use for |
|---|---|---|
| Ok | Healthy / Sehat | Checked and fine |
| Warn | Watch / Perlu dipantau | Not broken, worth a look; also software-made (virtual) devices with errors |
| Bad | Problem / Bermasalah | Something to fix |
| Unknown | Not readable / Tidak terbaca | Could not be read (no admin, no sensor). Never guess a value instead |

## Janitor Nya

The pixel art is `assets/nya.txt`: a `[base]` layer and one layer per mood, 16×16, characters `. o w g p`. `NyaArt.Face()` in Core merges them, the app draws them and `tools/MakeArt` turns them into the icon. Change Nya there, then rerun MakeArt.

| Mood | When | Face |
|---|---|---|
| Happy | Everything healthy; also the logo | Smiling eyes, `w` mouth, blush |
| Worried | Worst result is Watch | Open eyes, flat mouth, sweat drop |
| Panic | Something is a Problem | Open eyes, `O` mouth |
| Unsure | Results not readable | One eye squinting, wavy mouth |
| Busy | Scanning | Looking sideways |

What Nya says comes from `Nya.Say()`, 2 or 3 lines per mood in both languages. Keep it short, warm, and pointing at what to do.

## Text

- Every visible string is `L.T("English", "Indonesian")`.
- Page titles match the menu item that opens the page.
- Say what the user can do, not what the code did: "Run as admin", not "Access denied".
- Results are hints: write "usually", "check", "try", never "your RAM is broken".
