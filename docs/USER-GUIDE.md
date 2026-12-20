# App Volume Controller — User guide

[Download](https://github.com/XayerMorgan/AppVolumeController/releases) · [Report an issue](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose) · [Project overview](../README.md)

![App Volume Controller in Dark Refined Native list view](images/mixer-refined-dark.png)

## Install

1. Close all mixer windows and run **AppVolumeController-Setup.exe**. Keep the same installation folder during upgrades. The default is `%LOCALAPPDATA%\Programs\AppVolumeController`.
2. Search Start for **App Volume Controller**, right-click the main app and select **Pin to taskbar**. Launch the mixer from this pin.
3. Play audio in an app. It appears automatically within about three seconds; select **Rescan** (`F5`) in the title bar for an immediate update.

The release includes .NET. Requirements: Windows 10 22H2 (build 19045) or Windows 11, an x64-compatible PC, and a working playback device. Windows 11 22H2+ supports the translucent **Mica** window backdrop (with automatic solid fallback on Windows 10 and in High contrast). Intel/AMD x64 is tested; Windows on ARM is unverified.

For a standalone copy, keep **AppVolumeController.exe** in a permanent folder. Open it, right-click the running taskbar icon and choose **Pin to taskbar**. Close it before replacing the EXE in the same location. The standalone includes offline help and uses the same preferences as the installed app.

**Unsigned release:** Windows may show an unknown-publisher or SmartScreen warning. Use the official release page and decide whether you trust the file before running it. Do not disable Windows security protections. `SHA256SUMS.txt` allows comparison with the published files; it is not a digital signature. To calculate a downloaded file's hash in PowerShell, run `Get-FileHash -Algorithm SHA256 '.\downloaded-file.exe'`.

## Choose a mixer view

Switch between **List**, **Console** and **Outputs** in the title bar or in **Appearance**.

- **List** places left and right level meters below each app's volume fader. The fader moves below the app name at larger text sizes.
- **Console** places a vertical fader and stereo meters in each channel. Scroll the channel area to reach more apps.
- **Master output** works in all three views. Drag the dial up or down, use the mouse wheel (hold **Shift** for fine 1% precision), adjust the slider or choose a percentage preset.
- **Output history** shows eight seconds of left peaks above the center line and right peaks below it. The number shows the highest peak over the last half second in dBFS. Changing the default output clears the history. The display uses peak measurements from Windows and does not record audio.

![App Volume Controller in Studio Console view](images/mixer-studio-console.png)

## Check speakers, headsets and other outputs

Open **Outputs** with **Ctrl+O**. Move a device fader or toggle its speaker icon to adjust that device. The dial follows the default device. **Test** plays a short chime at the existing level. Check the level first. **Set default** switches Windows playback and calls. Saved app mixes leave device levels alone.

The names below a device show connected apps. The meters show current activity. If Windows withholds every app list at launch in List view, Outputs opens temporarily and shows meter readings instead. **F5** rescans. **Ctrl+F** opens app search.

![Outputs view in the silent Demo](images/outputs.png)

## Identify a brief notification

Pick **Recent** or the clock in Mini. A connected app stays visible for 60 seconds after its last signal. In List view, its status shows how long ago the sound stopped. Search narrows the results. **All** clears the filter. The mixer keeps the time in memory while the app is connected. It never saves audio.

## Keep a Mini mixer over a game or call

Select **Mini** in the title bar or use **Ctrl+M**. Drag the title bar to move the window, resize it from an edge, and toggle the pin to keep it above other windows. The star shows favorite apps. **Playing** shows active apps. **Mixes** opens your saved mixes, and the curved arrows undo and redo mix or group changes.

Mini shares the same audio controls as the full window. Entering Mini clears search text. **Ctrl+F** returns to the full window and focuses search. **Ctrl+M**, **Esc** or the expand icon restores the previous window size and layout.

![Mini mixer with six sample channels](images/mini-mixer.png)

### Global shortcut

In the live Mini mixer, choose a key combination next to **Global shortcut**. It works only while the mixer is running. Use it from another app to bring up Mini or minimize it. If another app already uses the shortcut, try a different combination. Choose **Off** to release it. Demo mode keeps global shortcuts disabled.

## Try a mix in the demo

Choose **Demo** in the title bar, even if Windows has no audio sessions to show. Six simulated apps respond to the controls. Choose **Voice chat** or **Music**, review the changes, then select **Apply mix**. Try **Undo**. The test buttons simulate levels silently. **Exit demo** discards the changes.

## Save, compare and restore a mix

1. Set your app levels and mutes. Select **Save mix** or press **Ctrl+S**. Give it a unique name up to 24 characters long.
2. Select a saved mix or press **Ctrl+1**, **Ctrl+2** or **Ctrl+3** in display order. Compare **Current** and **Saved**. Choose **Cancel** to leave everything alone or **Apply mix** for an immediate change. **Fade 0.6 s** moves gradually between levels, fading muted channels to silence. Later changes in another mixer take priority.
3. To revise one of the three slots, open its review and select **Replace with current mix** or **Delete mix**. Both need confirmation. Replace drops offline apps from that slot.

![An example of current levels and saved levels for Music](images/mix-review.png)

Saving includes filtered apps. Apps without a stable name are excluded. A mix uses one level per app, shown by its fader. If some sessions are muted, the saved app is marked muted only when every session is muted. Applying the mix aligns all connected sessions for each matching app. Offline apps are skipped. Other apps, master volume and device selection stay unchanged.

For a quick call, open **⋯** on your call app and choose **Mute others**. This mutes the other connected apps, even those hidden by a filter. It leaves the call app's level and mute state alone.

**Undo** or **Ctrl+Z** reverses the last applied mix, Mute others, Unmute all or Set all to 100%. It restores individual levels for sessions still connected and keeps later edits. **Ctrl+Y** or **Ctrl+Shift+Z** redoes a change. History holds up to 12 changes until you close the mixer. A new mix or group change clears Redo. In the search box these shortcuts edit search text. Mixes are available whether **Remember my volume changes** is on or off. Turning it on also restores the last applied settings when an app reconnects.

## Automatic mix switching

Open a saved mix, choose an app under **Auto-apply**, then select **Save rule**. Choose **Off** and save to disable it. Every mix starts with this setting off. Saving a rule leaves current audio alone. A rule can change volume and unmute connected apps when it runs.

- A rule runs when Windows first reports the selected app’s audio session while the mixer is open. Launching an app that has no playback session has no effect.
- A new tab in an already connected app does not trigger a rule. An app must disappear for two successful scans before reconnection can trigger it again.
- Startup, switching devices and recovery from a failed scan establish a fresh baseline. Each app can trigger one mix. If multiple apps join together, the first matching mix in display order wins.
- Automatic changes use a 0.6-second fade. **Ctrl+Z** reverses the last mix change. Closing the app that triggered the rule leaves the new levels in place.

## Mixer controls & live meters

- **Application faders:** each app has a 0–100% fader tinted to match its icon. Volume changes keep the current mute state.
- **Live stereo LED meters:** 30 fps WASAPI left/right peak metering with instant attack, smooth dB-linear release, and 1.2 s peak-hold ticks. Silent channels rest in a dim standby state, and meter polling pauses automatically when minimized.
- **Quick-set presets & row keys:** click **⋯** on any row or channel strip, right-click the row, or press **Shift+F10** to open the Quick set flyout. While an app row is focused, press **0** for 0%, **1–4** for 25%–100%, **M** to toggle mute, or **F** to toggle favorite.
- **Mute:** toggles mute with a red icon wash and strikethrough percentage. Clearing mute restores sound.
- **Favorite (★):** pins an app to the top of the list. Sorting waits until focus leaves the app list so keyboard navigation stays stable.
- **Filters & Search:** use the **All · Favorites · Playing · Recent** segmented filter, or press **Ctrl+F** to search by app name or executable name (**Esc** clears search).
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
| 0 / 1 / 2 / 3 / 4 | Set a focused app row or strip to 0% / 25% / 50% / 75% / 100% |
| M / F | Toggle mute or favorite on a focused app row or strip |
| Shift + drag / wheel | Fine 1% precision adjustment on the master rotary dial |
| Shift+F10 | Open the Quick set flyout on a focused app row or strip |
| Space | Toggle a focused mute, favorite, or Remember switch |
| Ctrl+L | Toggle between List and Console mixer views |
| Ctrl+M | Toggle between the full and Mini mixers |
| Ctrl+S | Save a new mix |
| Ctrl+1, Ctrl+2, Ctrl+3 | Review the corresponding saved mix |
| Ctrl+O | Show playback devices |
| Ctrl+Z | Undo a mix or group change outside search |
| Ctrl+Y or Ctrl+Shift+Z | Redo a mix or group change outside search |
| Ctrl+F | Focus app search |
| Escape | Close Quick set flyout, clear search text, or cancel Appearance |
| F5 | Rescan audio sessions |
| Ctrl+, | Open appearance settings |
| F1 | Open the included offline `HELP.html` in your browser |

The same offline help is available as `HELP.html` beside the executable and through the Start menu's **User help** shortcut.

## Troubleshooting

| Symptom | What to try |
| --- | --- |
| Windows did not share the app list | Use **Outputs** for device controls and **Rescan** to retry app discovery. Use **Windows mixer** to reach the system controls. Mini and Demo are available from the full mixer. |
| An app is missing | Play audio in it, clear search, switch filter to **All**, and rescan (`F5`). It must create a Windows playback session. |
| Fader moves but no sound | Check app mute, master mute/volume, the app's own settings, and its output device. Changing volume does not unmute. |
| Mica translucency is not showing | Requires Windows 11 22H2+ (build 22621+), transparency effects enabled, High contrast off, and **Window backdrop** set to **Mica**. |
| Device unavailable | Reconnect/select a playback device, then rescan. |
| Old volumes return after restarting an app | Turn off **Remember my volume changes** in the footer to stop restoration for new sessions. |
| Custom color differs from the typed hex | The displayed shade is adjusted for readability; Windows high contrast also overrides custom accents. |
| Settings cannot be saved | Check disk space and write permission for `%LOCALAPPDATA%\AppVolumeController`. |
| Pin opens an old version or a command window | Unpin the old target once. Pin the main app from Start or the standalone in its permanent folder. |
| Help does not open | Open `HELP.html` manually in a browser or use this online guide. |

## Preferences, privacy, and backups

Named mixes, automatic rules, the optional Mini shortcut, favorites, remembered volume/mute values, and appearance settings (theme, layout view, backdrop, accent, and text scale) are saved in `%LOCALAPPDATA%\AppVolumeController\preferences.json`. If the file is ever corrupted, a `.corrupt.bak` copy is preserved before resetting to safe defaults. Close the app before backing it up, and avoid posting the full file publicly.

The app runs locally with no background service, startup task, telemetry, or automatic updater. Closing its window stops it completely.

## Update or uninstall

Close the app and run a newer installer from Releases. Uninstall through **Windows Settings → Apps → Installed apps** (Apps & features on Windows 10). Preferences are retained for reinstall.

## Report a problem

Use the [issue forms](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose). See [development instructions](DEVELOPMENT.md) to build from source and [contribution guidelines](../CONTRIBUTING.md) to submit changes.
