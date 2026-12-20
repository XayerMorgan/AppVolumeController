# Changelog

## 1.2.0-beta.5

- Added a standalone Windows EXE with offline help and runtime notices. Both the app and installer now have fixed filenames in `releases`.
- Matched the installed mixer's Windows taskbar identity to its shortcuts and separated the demo identity. Upgrades reuse the existing installation folder.
- Removed the command-file launchers and moved release documentation and checksums into `releases/Info`.
- Fixed the auto-apply mix badge glyph rendering, unified case-insensitive mix/session key handling, short-circuited no-op fade timers, and added `.corrupt.bak` preservation plus `MiniShortcut` validation in `Preferences.Load`.
- Cached frozen brushes and pens in `OutputHistory`, `LedMeter`, `KnobVisual`, and `DialBackdrop` to eliminate per-frame allocations during 30 fps metering and dial dragging.
- Added focused-row `M` (mute), `F` (favorite), `0` (0%) shortcuts, `Ctrl+L` List/Console view toggle, `Shift` fine 1% precision on the master dial, executable-key search matching, and friendly-name fallbacks for elevated/sandboxed apps.

## 1.2.0-beta.4

- Added Outputs (Ctrl+O) with a stereo meter, volume, mute, test chime and separate default action for each playback device. Demo includes six silent, simulated outputs.
- Open Outputs temporarily when Windows cannot provide any app lists at launch in List view. Distinguish missing app access from a quiet device.
- Added Recent in the main and Mini mixers. Connected apps stay in this filter for one minute after their last signal.
- Expanded mix and group history to 12 steps with Undo and Redo. Later edits are preserved separately for volume and mute. Closed sessions are skipped.

## 1.2.0-beta.3

- Added the resizable Mini mixer with a pin control, live stereo graph, per-app faders, filters and mix menu. Ctrl+M switches layouts.
- Added an optional Windows shortcut to bring up or minimize Mini while the app runs. A conflicting selection leaves the active shortcut intact.
- Added 0.6-second fades with one-step Undo. The mixer respects changes from other apps during a fade.
- Added optional rules for switching mixes when a new app audio session connects. Startup, output changes and recovery from an incomplete scan establish a baseline.
- Fixed master mute activation through accessibility controls. Added a direct route to Windows sound controls when the session list is unavailable.

## 1.2.0-beta.2

- Added three named mixes with an app-by-app comparison, offline indicators and explicit confirmation for replacement or deletion.
- Added Mute others and one-step Undo for mix recalls and bulk changes. Undo tracks each session separately and preserves subsequent manual edits.
- Added a silent interactive demo with animated sample channels and two example mixes. Demo edits are temporary.
- Added a time scale and current sample markers to the stereo graph, device icons and channel cues for stereo tests.
- Kept the master controls in reach while scrolling many apps on desktop. Improved large-text navigation, button contrast and keyboard access to Quick set.
- Separated test playback from device scans and versioned local build folders so a previous build can stay open during packaging.

## 1.2.0-beta.1

- Added a graduated rotary dial, a master fader and percentage presets to both mixer layouts.
- Added eight seconds of stereo peak history with an output level readout in dBFS.
- Separated app volume from live stereo meters. Added graphical fallbacks for missing app icons, scalable channel strips and visual theme previews.
- Improved narrow-window layouts, large text, live filtering and feedback when Windows cannot list audio sessions.

## 1.1.0 — Refined Native & Studio Console Redesign

- Added two switchable mixer layouts via the title bar and Appearance settings: **List (Refined Native)** with compact one-line rows and live signal glow behind each fader, and **Console (Studio strips)** with horizontal hardware channel strips, vertical metal-cap faders, and a glowing rotary master knob.
- Added the **Studio** dark-glass theme, refined the **Dark** theme token ladder (`Surface0`–`Surface4`, `Text3`, `LineStrong`, `SignalLow/Mid/Hot`), and verified WCAG 4.5:1 text and 3:1 control contrast across all 528 combinations.
- Upgraded metering to custom 30 fps stereo WASAPI `LedMeter` controls with instant attack, dB-linear release, 1.2 s peak-hold ticks, calm standby state, and automatic pause when minimized.
- Added high-resolution (64 px) `IShellItemImageFactory` icon loading and contrast-clamped dominant app tint extraction for per-app faders, icon glows, and strip stripes.
- Replaced per-row preset pills with a shared **Quick set** flyout (`⋯`, right-click, `Shift+F10`) plus `1`–`4` keyboard shortcuts, added an `All / Favorites / Playing` segmented filter, and moved `Rescan`, `Appearance`, and `Help` into a custom `WindowChrome` title bar.
- Added Windows 11 22H2+ DWM **Mica** backdrop support (`Mica | Solid` preference) with automatic solid fallback on Windows 10 and in High contrast, plus `ClientAreaAnimation` reduced-motion support.

## 1.0.0 — Studio & Steam 1.0 Release

- Added output playback device selection in Master output to switch the Windows system default playback device across Multimedia, Console, and Communications roles.
- Added built-in synthesized test sounds (`Test sound` harmonic chime and `Test left / right` isolated stereo channel check).
- Added real-time Core Audio VU peak level meters and activity badges for both Master output and individual application channel cards.
- Added one-click quick volume preset pills (`25%`, `50%`, `75%`, `100%`) on Master output and every app card, plus global `All 100%` and `Unmute all` mix actions.
- Expanded appearance customization to 8 studio and gaming themes (`System`, `Light`, `Warm Cream`, `Dark`, `Steam Deck`, `Cyber Neon`, `Emerald Night`, `High contrast`) and 10 preset accent palettes (`Teal`, `Blue`, `Ice`, `Violet`, `Magenta`, `Crimson`, `Orange`, `Amber`, `Lime`, `Emerald`) plus `Custom` hex (`#RRGGBB`), verifying WCAG contrast across all 462 combinations.
- Redesigned the interface with custom studio header artwork, vector iconography, 3-ridge tactile fader caps, and multi-stop gradient signal meters.

## 0.1.0-beta.2 — First public beta

- Published the Windows mixer with per-app volume/mute, favorites, search, and optional remembered settings.
- Added an offline HTML user guide with a Help button, F1 shortcut, and Start menu help shortcut.
- Included light, dark, system, and high contrast themes, preset/custom accent palettes, and 100–200% text sizing.
- Added public installation, troubleshooting, contributor, and source-build instructions.
- Added MIT licensing, GitHub issue templates, and Windows build/compatibility checks.
- Distributed a self-contained per-user installer and portable ZIP with checksums and third-party notices.

## 0.1.0-beta.1 — Local testing build

- Introduced installer packaging, Start menu/optional desktop shortcuts, and uninstall support.
- Organized source, tests, scripts, documentation, and generated outputs.
- Verified local install, startup, reinstall, uninstall, and preservation of existing preferences.
