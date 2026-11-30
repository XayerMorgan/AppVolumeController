# App Volume Controller 1.0.0

The **1.0.0** release of **App Volume Controller** — a studio-grade native Windows per-app volume mixer and output console built for gaming, voice chat, streaming, and everyday desktop audio management.

## What's New in 1.0.0

- **Output Device Selector & Windows Default Switching:** Switch the active Windows system default playback device (for Multimedia, Console, and Communications/Voice Chat roles) directly from the Master Output deck without opening Windows Sound settings.
- **Built-in Synthesized Test Sounds:** Verify output hardware and stereo speaker placement offline with **Test sound** (two-note harmonic chime) and **Test left / right** (isolated left-then-right stereo channel check).
- **Live Core Audio VU Peak Level Meters:** Real-time multi-stop gradient signal meters and activity status pills (`Active · % peak`, `Idle`, `Muted`) on both the Master Output deck and every application channel strip.
- **One-Click Quick-Duck Presets & Global Mix Actions:** Instant `25%`, `50%`, `75%`, and `100%` preset pills on Master Output and every application card, plus global **All 100%** and **Unmute all** buttons for fast mid-game or mid-call audio balancing.
- **8 Studio & Gaming Themes + 10+ Accent Palettes (462 Contrast-Verified Combinations):**
  - **Themes:** `System`, `Light`, `Warm Cream`, `Dark`, `Steam Deck` (OLED Obsidian), `Cyber Neon` (Synthwave Indigo), `Emerald Night` (Forest Studio), and `High contrast`.
  - **Accents:** `Teal`, `Blue`, `Ice`, `Violet`, `Magenta`, `Crimson`, `Orange`, `Amber`, `Lime`, `Emerald`, plus `Custom` (`#RRGGBB`).
  - Every theme and accent combination automatically enforces WCAG 4.5:1 text/accent contrast and 3:1 control border contrast.
- **Studio Vector Graphics & Tactile Hardware Faders:** Custom header artwork, vector iconography across all actions and mute toggles, 3-ridge studio fader caps, and vertical channel strip accent bars.

## Download

- **AppVolumeController-1.0.0-win-x64-Setup.exe**: recommended. Installs for the current user, includes .NET 10, creates a Start menu shortcut, offers a desktop shortcut, and supports clean uninstall via Windows Settings.
- **AppVolumeController-1.0.0-win-x64-Portable.zip**: extract the complete archive and run `AppVolumeController.exe`.
- **HELP.html**: full offline user guide; also bundled in both packages and accessible via **Help** or **F1**.
- **TESTING.txt**: setup instructions and feature verification checklist.
- **LICENSE.txt** and **SHA256SUMS.txt**: MIT license and SHA-256 download checksums.

Requires **Windows 10 22H2 (build 19045) or Windows 11** on an x64-compatible PC with a playback device. Intel/AMD x64 is tested; Windows on ARM is unverified. No separate .NET runtime installation, administrator privileges, or account login is required.

**Unsigned release notice:** Windows may display an unknown-publisher or SmartScreen warning. Download only from the official repository and decide whether you trust the release before running it. SHA-256 checksums are provided for verification; they are not a digital signature.

## Included Capabilities

- Per-app volume, mute, favorites, instant search, quick-duck volume presets, and live VU peak meters.
- Master output volume, mute, live output peak meter, default playback device switching, and synthesized chime / stereo left-right test sounds.
- Optional **Remember my volume changes** persistence to automatically restore your custom volume and mute balance when apps create new audio sessions.
- 8 themes, 10 preset accent colors + custom `#RRGGBB` hex colors, and 100%–200% text scaling.
- Full keyboard navigation, visible focus rings, screen-reader automation labels, and live region announcements.
- 100% local execution with zero background services, startup tasks, telemetry, or network calls.

Audio sessions with the same executable name are grouped across active playback devices. Microphone inputs and exclusive-mode audio are outside the app's scope.

## Feedback & Support

Use the [GitHub issue forms](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose) to report bugs or request features. Include the release version (`1.0.0`), Windows version, installation type, affected application/output device, and steps to reproduce.

See the [user guide](https://github.com/XayerMorgan/AppVolumeController/blob/main/docs/USER-GUIDE.md) and [changelog](https://github.com/XayerMorgan/AppVolumeController/blob/main/CHANGELOG.md).
