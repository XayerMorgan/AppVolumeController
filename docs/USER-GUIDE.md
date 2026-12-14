# App Volume Controller — User guide

[Download](https://github.com/XayerMorgan/AppVolumeController/releases) · [Report an issue](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose) · [Project overview](../README.md)

![App Volume Controller in Dark Refined Native list view](images/mixer-refined-dark.png)

## Install

1. From Releases, download the versioned **Setup.exe**, then run it. This installs for your Windows account, adds a Start menu shortcut, and offers an optional desktop shortcut.
2. Start **App Volume Controller** from the Start menu.
3. Play audio in an app. It appears automatically within about three seconds; select **Rescan** (`F5`) in the title bar for an immediate update.

The release includes .NET. Requirements: Windows 10 22H2 (build 19045) or Windows 11, an x64-compatible PC, and a working playback device. Windows 11 22H2+ supports the translucent **Mica** window backdrop (with automatic solid fallback on Windows 10 and in High contrast). Intel/AMD x64 is tested; Windows on ARM is unverified.

For a portable copy, download **Portable.zip**, extract the entire archive, and run `AppVolumeController.exe`. Keep all files together. GitHub's automatically generated Source code archives are for building the app, not installing it.

**Unsigned release:** Windows may show an unknown-publisher or SmartScreen warning. Use the official release page and decide whether you trust the file before running it. Do not disable Windows security protections. `SHA256SUMS.txt` allows comparison with the published files; it is not a digital signature. To calculate a downloaded file's hash in PowerShell, run `Get-FileHash -Algorithm SHA256 '.\downloaded-file.exe'`.

## List & Studio Console views

Use the **List | Console** toggle in the title bar (or in **Appearance**) to switch layouts anytime:

- **List (Refined Native):** compact one-line app rows with high-resolution app icons, a live green signal glow band behind each tinted fader, tabular percentage readouts, and compact mute, favorite, and quick-set controls. At 1000 px or wider, the Master deck and Output devices card sit on the left while Apps fill the right; narrower windows stack cleanly into one column.
- **Console (Studio strips):** horizontal scrollable hardware-style channel strips with app-tinted top stripes, vertical metal-cap faders, 26-segment stereo LED meters, and a glowing rotary **Master Output** knob. Drag the knob vertically, scroll with the mouse wheel (±2%), or use keyboard arrow keys.

![App Volume Controller in Studio Console view](images/mixer-studio-console.png)

## Mixer controls & live meters

- **Application faders:** each app has a 0–100% fader tinted to match its icon. Volume changes keep the current mute state.
- **Live stereo LED meters:** 30 fps WASAPI left/right peak metering with instant attack, smooth dB-linear release, and 1.2 s peak-hold ticks. Silent channels rest in a dim standby state, and meter polling pauses automatically when minimized.
- **Quick-set presets (`25% / 50% / 75% / 100%`):** click **⋯** on any row or channel strip, right-click the row, or press **Shift+F10** to open the Quick set flyout. You can also press keys **1–4** while an app row is focused.
- **Mute:** toggles mute with a red icon wash and strikethrough percentage. Clearing mute restores sound.
- **Favorite (★):** pins an app to the top of the list. Sorting waits until focus leaves the app list so keyboard navigation stays stable.
- **Filters & Search:** use the **All · Favorites · Playing** segmented filter, or press **Ctrl+F** to search by name (**Esc** clears search).
- **Master output & devices:** controls your current Windows default multimedia playback device. Use the **Output device** selector or the **Output devices** list to switch the Windows default output (multimedia, console, and communications), and use **Test sound** or **Left / Right** to verify playback and stereo channels.
- **Remember my volume changes:** toggle switch in the footer (off by default). When enabled, previously changed volume/mute settings are restored whenever apps create new sessions.

Sessions with the same executable name are grouped across active playback devices. Changes apply to every session in the group. **Mixed** / **Some muted** describe mixed states. Moving the fader aligns session volumes.

Sessions update every three seconds and pause automatically during dragging, dropdown/flyout use, or keyboard adjustments. The app controls playback sessions, not microphone inputs or exclusive-mode audio.

## Appearance, Mica & accessibility

Open **Appearance** in the title bar or press **Ctrl+,**.

- **9 Themes:** `System`, `Light`, `Warm Cream`, `Dark`, `Studio`, `Steam Deck`, `Cyber Neon`, `Emerald Night`, and `High contrast`. Active Windows high contrast always takes priority and uses system colors without glows, gradients, shadows, or Mica.
- **Mixer layout:** `List (Refined Native)` or `Console (Studio strips)`.
- **Window backdrop:** `Mica (Windows 11)` or `Solid`.
- **Accent palette:** `Teal`, `Blue`, `Ice`, `Violet`, `Magenta`, `Crimson`, `Orange`, `Amber`, `Lime`, `Emerald`, or `Custom` (`#RRGGBB`). Every combination is contrast-checked for WCAG 4.5:1 text and 3:1 control contrast.
- **Text size:** `100%`, `125%`, `150%`, or `200%` in addition to Windows display scaling.

Changes preview immediately. **Save changes** persists them; **Cancel**, **Escape**, or closing the dialog restores the previous appearance. **Reset appearance** previews defaults without resetting audio settings or favorites.

All controls expose solid 2 px focus rings, application-specific screen-reader labels, and non-color state cues. Hover and press transitions respect Windows **Animation effects** (reduced motion).

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| Tab / Shift+Tab | Move between controls |
| Arrow keys | Adjust a focused fader or master knob by 1%; select a radio option |
| Page Up / Page Down | Adjust a focused fader or master knob by 10% |
| Home / End | Set a focused fader or master knob to 0% / 100% |
| 1 / 2 / 3 / 4 | Apply 25% / 50% / 75% / 100% preset on a focused app row or strip |
| Shift+F10 | Open the Quick set flyout on a focused app row or strip |
| Space | Toggle a focused mute, favorite, or Remember switch |
| Ctrl+F | Focus app search |
| Escape | Close Quick set flyout, clear search text, or cancel Appearance |
| F5 | Rescan audio sessions |
| Ctrl+, | Open appearance settings |
| F1 | Open the included offline `HELP.html` in your browser |

The same offline help is available as `HELP.html` beside the executable and through the Start menu's **User help** shortcut.

## Troubleshooting

| Symptom | What to try |
| --- | --- |
| An app is missing | Play audio in it, clear search, switch filter to **All**, and rescan (`F5`). It must create a Windows playback session. |
| Fader moves but no sound | Check app mute, master mute/volume, the app's own settings, and its output device. Changing volume does not unmute. |
| Mica translucency is not showing | Requires Windows 11 22H2+ (build 22621+), transparency effects enabled, High contrast off, and **Window backdrop** set to **Mica**. |
| Device unavailable | Reconnect/select a playback device, then rescan. |
| Old volumes return after restarting an app | Turn off **Remember my volume changes** in the footer to stop restoration for new sessions. |
| Custom color differs from the typed hex | The displayed shade is adjusted for readability; Windows high contrast also overrides custom accents. |
| Settings cannot be saved | Check disk space and write permission for `%LOCALAPPDATA%\AppVolumeController`. |
| Portable app will not start | Extract the entire ZIP and retain every file. |
| Help does not open | Open `HELP.html` manually in a browser or use this online guide. |

## Preferences, privacy, and backups

Favorites, remembered volume/mute values, and appearance settings (theme, layout view, backdrop, accent, and text scale) are saved in `%LOCALAPPDATA%\AppVolumeController\preferences.json`. Close the app before backing it up, and avoid posting the full file publicly.

The app runs locally with no background service, startup task, telemetry, or automatic updater. Closing its window stops it completely.

## Update or uninstall

Close the app and run a newer installer from Releases. Uninstall through **Windows Settings → Apps → Installed apps** (Apps & features on Windows 10). Preferences are retained for reinstall.

## Report a problem

Use the [issue forms](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose). See [development instructions](DEVELOPMENT.md) to build from source and [contribution guidelines](../CONTRIBUTING.md) to submit changes.
