# OrbitDeck

A configurable shortcut menu for Windows games and desktop applications. Build a wheel, grid, stack or freeform canvas. Navigate folders and tap, double-tap, hold or repeat a key or chord in the original window.

## Run

**[Download OrbitDeck.exe for Windows](https://github.com/DartOrange/orbit-deck/releases/latest/download/OrbitDeck.exe)** · [Release notes and SHA-256 checksum](https://github.com/DartOrange/orbit-deck/releases/latest)

Double-click the downloaded file on Windows 10 or 11 with .NET Framework 4.8. No installer, elevated permissions, network connection or game files are required. The sample deck and all icons are built in. If you already have the source folder, you can run [OrbitDeck.exe](./OrbitDeck.exe) directly.

![OrbitDeck editor showing the sample wheel and its eight shortcuts](./demo/OrbitDeck.png)

1. On first launch choose **Test overlay** to rehearse. Select **Squad → Rally**; settings should report **Ctrl+G** without sending any keys.
2. In **Commands**, click a command to edit it. Click its shortcut, hold e.g. **Shift + I + 1** or **J + G + H** together and release. Up to eight non-modifier keys plus Ctrl, Shift and Alt can overlap. This is a chord, not a timed sequence. Choose a glyph, icon color, item background and intensity. Select **Done** to return.
3. Use **+ Folder** to create a nested level. Open an existing folder by name, or use its **⋯** button to edit its appearance, order or activation. Each level holds 1–12 items, or up to 120 on Canvas; up to ten levels. Changes are drafts until **Save & close**.
4. In **Appearance**, pick the layout, icon / label style, cursor and scale. The area around the menu is fully transparent at 0% dimming (default). This setting is independent of item backgrounds. Use **Controls** to rebind the opener and navigation or change click / hover behavior. Try a longer delay before enabling hover execution.
5. **Save & close** keeps OrbitDeck in the notification area. Focus the target application and press **F8**. The sample bindings are illustrative, not tied to a particular game. Match them to your actual controls.
6. Double-click the tray icon or run the EXE again to edit. The tray menu can pause all shortcuts or exit. Settings suspend global shortcuts; **Test overlay** works with the draft.

### Toggle and hold menus

Keep the sample on **F8** and add a quick menu alongside it:

1. In **Menus**, choose **Duplicate** and give the copy a name. Selecting a row changes what you edit, not which shortcuts work. A copy that shares an active shortcut starts inactive.
2. In **Controls**, set **Menu shortcut** to **F9** and **Opening behavior** to **Hold & release**. In **Menus**, turn on **Active** for both rows, then **Save & close**.
3. Press **F8** to open the original menu as usual. With the overlay closed, hold **F9**, point at a command and release **F9** to run it. No click is needed. Middle and side mouse buttons work too.

Hold mode waits for release even on items set to Hover. Scroll or use navigation keys to select; click, use Select or hover as configured to enter folders while holding. Release over empty space, a folder or an unassigned item to cancel. **Esc** cancels even if the opener is still down. For a combination, release the main key or mouse button; delivery waits for any held modifiers to lift.

Release always closes the menu. Double tap still sends two presses; Hold and Repeat send one tap because the opener is already up. Switch back to **Toggle** to use the original click, hover, Stay open and continuous actions. In **Test overlay**, the menu is already open: hold the configured shortcut, select and release to rehearse without sending keys.

Mouse buttons and bare modifiers in Hold mode keep the target focused. Other keyboard shortcuts let you choose the focus mode. Use **Keep target focused** if switching windows interrupts your application.

### Grid layout

In **Appearance → Layout → Grid**, choose **Auto** or **1–12 columns** and adjust **Gap between cells** (0–32 px). Preview updates immediately. Items fill rows from left to right. Shorter folders use only as many columns as they need; Canvas folders keep their own arrangement. Auto preserves the original square-root layout. Long rows and columns scale to fit the screen.

### Build a keyboard or custom canvas

- **Commands → + Keyboard** adds an editable keyboard folder to the current level, including inside a wheel. The parent layout is unchanged. For a standalone menu, use **Menus → + Keyboard canvas**. This creates a separate 56-key preset with **Stay open** and a short tap duration. In a folder the parent menu's timing and closing preferences apply; any key conflicting with its opener is skipped.
- Choose **Appearance → Layout → Canvas** to arrange a menu, or edit a folder with **⋯ → Inside folder → Canvas** to change just its contents. Switching layouts preserves existing placements. A level with more than 12 items needs Canvas.
- Drag tiles in the preview, pull the mint corner to resize, or enter **X**, **Y**, **Width** and **Height**. Press Enter or leave the field to apply. The board is 960 × 560 logical pixels; minimum tile size is 32 × 32. Turn off **Snap 8 px** or hold Alt for free movement.
- Double-click empty space to add a command, or select a tile and choose **Duplicate**. Choose rounded, rectangular, pill, ellipse or hexagon outlines. The pointer follows the actual outline. Later items are on top; use the list and ↑ / ↓ to reach or reorder overlapping tiles. Esc cancels the current edit.
- The preset uses Windows key bindings, not literal text. The active keyboard layout determines the characters. Modifier tiles send individual keys, not a sticky modifier for the next tile. Record a chord such as **Ctrl+C** for a combination.

### Key actions and staying open

**Controls → After a command → Stay open** keeps the current folder and pointer after each command. Close with **Esc** or the opener. Back or an empty click returns to the parent without closing at the root. The original **Close menu** behavior remains the default.

Choose **Commands → a command → Key action**:

| Action | Result |
| --- | --- |
| Tap | One press using the menu's hold duration. |
| Double tap | Two complete presses with a configurable gap. |
| Hold | Press the left mouse button or Select to hold the key or chord. Release that same control to stop, even after moving off the tile. |
| Repeat | Repeat complete presses while the control is held. Release to stop. |

Double tap and Repeat have a per-command gap of 40–1000 ms between release and the next press. Hold and Repeat start on press without the initial delivery delay, ignore hover, and close on release unless **Stay open** is on. In a persistent menu, hover fires once until you leave and re-enter. For fast typing, reduce **Wait before sending** and **Key hold duration**. Up to eight commands (including the current one) are serialized to avoid overlapping chords. Closing cancels pending work.

Stay open, Hold and Repeat keep the target focused for the entire menu so it can receive input while the overlay is visible. Other keys can still reach the target. Losing the target closes the overlay and stops delivery. **Test overlay** rehearses without sending keys.

### Multiple menus

Use **New** for a blank menu or **Duplicate** for an independent copy. **Save & close** saves all menus and their active switches. Active menus need distinct openers. Inactive menus can share a shortcut. Right-click the tray icon → **Active menus** to toggle individual menus. Enabling a menu here replaces any other menu on that same shortcut, leaving the rest alone. Only one overlay is visible at a time. Older libraries start with just the previously selected menu active.

| Default | Action |
| --- | --- |
| F8 | Open or close |
| Left click / Enter | Activate selection, or step back on empty space |
| Right click / Backspace | Parent folder; close at root unless Stay open is on |
| Wheel / Left / Right | Move selection |
| Escape | Cancel the whole menu |

Controls accept a single key with optional Ctrl, Alt or Shift, or the middle / side mouse buttons. To bind Alt alone, press and release it without another key. In Toggle mode a bare modifier opens on release. In Hold mode it opens immediately and takes over that modifier, so prefer a dedicated key if you also use it for shortcuts. Escape is never recorded. It cancels recording, discards an open item edit or closes the overlay. Older Escape commands become **Not set** without deleting the item. Assign a new shortcut before using them.

### Tuning individual items

- Choose **Commands → a command → Display → Key only** to show just the shortcut, including all keys in a chord. For a menu-wide default, choose **Appearance → Item display → Key only**. Folders without a shortcut show their icon and name instead.
- Use **Choose image…** on a command or folder to import PNG, JPEG, BMP, GIF (first frame) or ICO files up to 32 MB and 64 megapixels. The menu stores a 160 × 160 PNG copy with the original proportions and transparency, not the file path. You can move or delete the original. **Replace image…** changes it; **Remove** restores the built-in icon. Switching to **Key only** hides the picture without deleting it.

- Open a command or use **⋯** beside a folder. Choose **Click** or **Hover** independently of the menu defaults. With hover enabled choose **Custom** for a local 50–3000 ms delay. Keyboard and wheel navigation wait for confirmation.
- **Appearance → Overlay labels** starts with just the menu. Turn on **Title**, **Item hint** and **Key guide** independently. These choices are saved per menu.
- Drag or type **Wheel radius** (80–640 px to the middle of a sector), **Item size** (32–400 px radial thickness) and **Gap between items** (0–240 px at the sector midpoint). Press Enter or leave the field to apply a number. Changing radius or thickness may adjust the other to preserve the neutral center. Crowded levels limit the gap to leave each command selectable. The configured gap still applies on levels with more room.
- **Overlay size** scales the layout. Large menus scale down to fit the monitor without moving the center. The overlay pointer starts at the center on open and on folder changes, with no selection until deliberate movement or navigation. In **Keep target focused** mode the pointer is virtual; the system cursor stays put to avoid moving the camera.
- Item fills start transparent. Select **Transparent** or set background opacity to 0% to see through the item. The outline indicates selection. Use **Hue…** for hue, saturation and brightness, then **Use & save color**. Custom swatches are shared between menus; right-click a swatch to remove it without changing existing items.

### If a shortcut does not work

1. **Test overlay** deliberately sends nothing. Save and close settings, focus the target, then open the menu with its normal shortcut.
2. Check the last action in the tray menu. **Sent to Windows** means the OS accepted the events, not that the application used them. A lost target or a held key cancels delivery. Escape can cancel pending delivery before the main keys go down.
3. In **Controls**, try **Keep target focused** if the application pauses or ignores input after a focus change. It leaves the target active, so unrelated keys and device input can still reach it. Use **Focus overlay** for stronger isolation. If a command is still missed, try **Virtual keys** instead of **Scan codes**. Adjust the wait, modifier lead time and hold duration to suit the application. These settings are per menu.

## Compatibility and local data

Use windowed or borderless fullscreen. By default the overlay takes foreground focus and uses a temporary low-level mouse filter for movement, clicks and scrolling, drawing its own pointer. With a mouse opener the filter also listens for that button while idle. Ordinary keyboard activation uses registered Windows hotkeys. A keyboard filter handles held openers, bare modifier activation, navigation in keep-focus mode and pending cancellation. The app checks the original foreground window before sending keyboard input and releases keys in reverse order.

This is not exclusive device isolation. Exclusive fullscreen, background raw input, games that minimize on focus loss, elevated windows, competing hotkeys and protected input may prevent the overlay from working or allow a game to receive input. No injection into game processes, driver or anti-cheat bypass. Check the game's rules before using shortcuts. Test in a safe area before relying on a binding.

The menu library is stored in `%LOCALAPPDATA%\OrbitDeck\deck.json`. Saving replaces the file with a validated draft and keeps the preceding version as `deck.json.bak`. With OrbitDeck closed, copy the JSON to back it up or rename it to start with the sample.

## Build and check

Use the .NET 10 SDK on Windows with the .NET Framework 4.8 targeting pack. There are no third-party runtime dependencies. The Windows desktop framework is provided by the OS. All icon artwork is original.

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
Get-FileHash ./OrbitDeck.exe -Algorithm SHA256
```

Release builds update the root executable, its identical [demo copy](demo/OrbitDeck.exe) and the [SHA-256 checksum](demo/SHA256SUMS).

The [offscreen check](tests/Layouts.ps1) loads the packaged executable to verify input order, navigation, hover cancellation and item hit testing, then renders the settings pages and layouts. The [interactive desktop check](tests/Desktop.ps1) uses a temporary deck and its own borderless receiver. Close OrbitDeck first and leave the desktop idle during the check. Run in Windows PowerShell at 100% display scaling with at least 1110 × 790 available. Use an existing, private output directory for screenshots.

```powershell
powershell -NoProfile -File tests/Layouts.ps1 -Output $env:TEMP
powershell -NoProfile -File tests/Desktop.ps1 -Output $env:TEMP
powershell -NoProfile -File tests/Desktop.ps1 -Output $env:TEMP -Visual
powershell -NoProfile -File tests/Desktop.ps1 -Output $env:TEMP -Live
powershell -NoProfile -File tests/Desktop.ps1 -Output $env:TEMP -Release
```
