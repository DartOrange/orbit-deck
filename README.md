# OrbitDeck

A configurable shortcut menu for Windows games and desktop applications. Call up a wheel, grid or stack of actions, navigate folders and send a single key or a simultaneous chord to the window you started from.

## Run

Double-click [OrbitDeck.exe](./OrbitDeck.exe) in the project root on Windows 10 or 11 with .NET Framework 4.8. No installer, elevated permissions, network or game files required. The EXE contains the sample deck and all icons.

1. On first launch choose **Test overlay** to rehearse. Select **Squad → Rally**; settings should report **Ctrl+G** without sending any keys.
2. In **Commands**, click a command to edit it. Click its shortcut, hold e.g. **Shift + I + 1** or **J + G + H** together and release. Up to eight non-modifier keys plus Ctrl, Shift and Alt can overlap. This is a chord, not a timed sequence. Choose a glyph, icon color, item background and intensity. Select **Done** to return.
3. Use **+ Folder** to create a nested level. Open an existing folder by name, or use its **⋯** button to edit its appearance, order or activation. Each level holds 1–12 items; up to ten levels. Changes are drafts until **Save & close**.
4. In **Appearance**, pick the layout, icon / label style, cursor and scale. The area around the menu is fully transparent at 0% dimming (default). This setting is independent of item backgrounds. Use **Controls** to rebind the opener and navigation or change click / hover behavior. Try a longer delay before enabling hover execution.
5. **Save & close** keeps OrbitDeck in the notification area. Focus the target application and press **F8**. The sample bindings are illustrative, not tied to a particular game. Match them to your actual controls.
6. Double-click the tray icon or run the EXE again to edit. The tray menu can pause the shortcut or exit. Settings suspend global shortcuts; **Test overlay** works with the draft.

### Multiple menus

In **Menus**, use **New** for a blank menu or **Duplicate** to start from an independent copy. Rename it, select **Commands** and configure its own shortcuts, colors and layout. **Save & close** saves all menus and activates the selected one. Right-click the tray icon → **Switch menu** to switch directly. The selection is remembered across restarts. Only the current menu's opener is active. Menus are not tied to executables: a writing menu, a browser menu and a game menu can all use the same opener.

| Default | Action |
| --- | --- |
| F8 | Open or close |
| Left click / Enter | Activate selection, or step back on empty space |
| Right click / Backspace | Parent folder; close at root |
| Wheel / Left / Right | Move selection |
| Escape | Cancel the whole menu |

Controls accept a single key with optional Ctrl, Alt or Shift, or the middle / side mouse buttons. To bind Alt alone, press and release it without another key. A bare modifier opener triggers on release; use a distinct key if another application uses Alt for menus. Escape is never recorded. It cancels recording, discards an open item edit or closes the overlay. Older Escape commands become **Not set** without deleting the item. Assign a new shortcut before using them.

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

Use windowed or borderless fullscreen. By default the overlay takes foreground focus and uses a temporary low-level mouse filter for movement, clicks and scrolling, drawing its own pointer. With a mouse opener the filter also listens for that button while idle. Ordinary keyboard activation uses a registered Windows hotkey. A keyboard filter handles bare modifier activation, navigation in keep-focus mode and pending cancellation. The app checks the original foreground window before sending keyboard input and releases keys in reverse order.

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
```
