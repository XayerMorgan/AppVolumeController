<p align="center"><img src="src/AppVolumeController/Assets/studio-emblem.png" width="80" height="80" alt="App Volume Controller emblem"></p>

# App Volume Controller

A native Windows volume mixer for games, chat, browsers and media. Adjust the master dial, see eight seconds of stereo output history and balance apps or individual playback devices.

The screenshots show **1.2.0-beta.4**. In a local build, open `Demo.cmd` to explore six simulated channels without touching Windows audio, or use `Run.cmd` for the live mixer. The previous stable release is linked below.

**[Download v1.1.0](https://github.com/XayerMorgan/AppVolumeController/releases/tag/v1.1.0)** · **[User guide](docs/USER-GUIDE.md)** · **[Report a problem](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose)**

### Check each playback device

Press **Ctrl+O** for **Outputs**. Each device shows its volume, mute state, stereo activity and connected apps when Windows provides them. Use **Test** to hear a chime on a specific output. Only **Set default** on a card switches playback and calls.

![Six simulated playback devices with individual meters, volume controls and a shared output history](docs/images/outputs.png)

### Mini mixer

Press **Ctrl+M** for a floating mixer. Pin it above your game, limit the list to favorites, or choose a global shortcut to show and minimize it. Press **Ctrl+M** again to return to the full workspace.

<img src="docs/images/mini-mixer.png" width="390" alt="Mini mixer showing six app faders, a stereo graph and a master control">

### Refined Native (Dark)

![App Volume Controller in Dark Refined Native list view with live stereo LED meters and per-app tinted faders](docs/images/mixer-refined-dark.png)

### Studio Console View

![App Volume Controller in Studio Console view with rotary master knob, vertical channel faders, and stereo LED meters](docs/images/mixer-studio-console.png)

### Save a mix for calls, games or music

Set the faders, press **Ctrl+S**, and give the mix a name. Pick one of three saved mixes to compare levels before applying. Choose **Apply mix** for an immediate change or **Fade 0.6 s** for a gradual one. The master output stays as you set it. Use **Ctrl+Z** and **Ctrl+Y** to step back and forward through up to 12 mix and group changes. Later manual adjustments are protected.

To switch mixes on a new audio session, open a saved mix, choose an app under **Auto-apply**, then click **Save rule**. Automatic changes and global shortcuts are off by default.

![Current and saved levels side by side for a music mix](docs/images/mix-review.png)

## Install and start

1. For the local preview, open **releases/AppVolumeController-1.2.0-beta.4-win-x64-Setup.exe** after building the installer. Public downloads are on [Releases](https://github.com/XayerMorgan/AppVolumeController/releases).
2. Run it and follow the installer. A desktop shortcut is optional.
3. Open **App Volume Controller** from Start. For a silent tour, choose **App Volume Controller Demo**.
4. Play some audio in an app, then adjust its fader. Apps appear automatically; **Rescan** (`F5`) checks immediately.

Requires **Windows 10 22H2 (build 19045) or Windows 11**, with an x64-compatible PC and a playback device. Windows 11 22H2+ enables the translucent **Mica** backdrop (with automatic solid fallback on Windows 10 and in High contrast). Intel/AMD x64 is tested; Windows on ARM is unverified. The installer includes .NET and installs for your account without administrator access. No login is required.

**Unsigned release:** Windows may display an unknown-publisher or SmartScreen warning. Download only from the official release page and decide whether you trust the release before running it. SHA-256 checksums are included; they are not a digital signature.

Prefer no installer? Download **Portable.zip**, extract the entire archive, and run `AppVolumeController.exe`. Keep the files together. GitHub's **Source code** ZIP/TAR archives are for developers and do not contain a ready-to-run app.

## What it does

- **Find a brief sound.** Recent keeps connected apps visible for a minute after their last signal. The clock icon in Mini opens the same filter.
- **Two app layouts.** List places stereo levels under each horizontal fader. Console pairs vertical faders with meters and a graduated scale. Both layouts have a rotary master control, a horizontal slider and four volume presets.
- **Output history.** See left and right peaks for the last eight seconds, with a half-second peak readout in dBFS. Only peak measurements are held in memory. No audio is recorded.
- **Live stereo LED meters:** 30 fps WASAPI L/R peak metering with instant attack, smooth dB-linear release, 1.2 s peak-hold ticks, and a calm standby state when silent (paused automatically while minimized).
- **Per-app color identity:** Extracts high-resolution executable icons and a contrast-safe dominant tint for each app's fader, icon glow, and channel strip stripe.
- **Quick controls.** Open **⋯** or press **Shift+F10** for percentage presets and **Mute others**. The number keys 1 through 4 set a focused app to 25%, 50%, 75% or 100%. Search with **Ctrl+F**.
- **Master output deck:** Switch your Windows default playback device (for multimedia and voice chat) from the dropdown or Output devices list, and play built-in harmonic chime or left/right stereo test sounds.
- **Session persistence:** Optionally remember and restore volume/mute levels whenever apps create new audio sessions.
- **9 themes, 10+ accents, and Mica:** Choose from `System`, `Light`, `Warm Cream`, `Dark`, `Studio`, `Steam Deck`, `Cyber Neon`, `Emerald Night`, and `High contrast`, 10 preset accents or custom hex (`#RRGGBB`), **Mica / Solid** backdrop, and text scaling up to 200%. Every palette is contrast-checked for WCAG 4.5:1 text and 3:1 control contrast.
- **Accessible by design:** Full keyboard navigation, solid 2 px focus rings, application-specific screen-reader labels, and automatic support for Windows "Animation effects" (reduced motion) and High contrast.

There is no background service, startup task, telemetry, or automatic updater. Preferences stay on your PC. Microphones and exclusive-mode audio are outside the app's scope.

### Light Theme & Appearance Settings

| Light Mode (Refined Native) | Appearance & Accessibility |
| --- | --- |
| ![App Volume Controller in Light mode](docs/images/mixer-refined-light.png) | ![Appearance settings with Studio theme, List/Console layout, Mica backdrop, and accent palettes](docs/images/appearance-v2.png) |

*Screenshots use sample apps and levels.*

## Help and support

Choose **Help** or press **F1** in the mixer to open the included offline `HELP.html` in your browser. The Start menu also contains a **User help** shortcut.

- [1.0.0 release notes](docs/RELEASE-NOTES-1.0.0.md)
- [User guide and troubleshooting](docs/USER-GUIDE.md)
- [Testing checklist](docs/TESTING.txt)
- [Release history](CHANGELOG.md)
- [Bug reports and feature requests](https://github.com/XayerMorgan/AppVolumeController/issues/new/choose)

When reporting a problem, include the app version, Windows version, installation type, affected application/output device, and steps to reproduce. Do not share passwords, private audio, or your complete preferences file.

## Updates and uninstall

Close the app, then run a newer installer from Releases. Preferences are retained. Remove the app through **Windows Settings → Apps → Installed apps** (Apps & features on Windows 10). Uninstall leaves preferences at `%LOCALAPPDATA%\AppVolumeController\preferences.json` for a later reinstall. Installed and portable copies use the same settings location.

## Build from source

On Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
git clone https://github.com/XayerMorgan/AppVolumeController.git
cd AppVolumeController
.\Build.ps1
.\Run.cmd
```

The script publishes a self-contained app to `artifacts/builds/<version>/win-x64`. If PowerShell blocks a script, use a one-time process invocation from a source checkout you trust: `powershell -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1`. No machine-wide execution-policy change is needed.

See [development and release instructions](docs/DEVELOPMENT.md) for verification, installer creation, and the project layout. [Contribution guidelines](CONTRIBUTING.md) cover focused pull requests and accessibility expectations.

## Verification and limits

For an unattended live check, run `.\scripts\Build-AudioCheck.ps1` after building the mixer. Open `artifacts\AudioCheck\AudioCheck.exe` from your Windows desktop or pass `--quiet` for a windowless run. It verifies volume, mute and restoration on a separate silent process. Read the result in `AudioCheck.log` beside the executable. See [desktop verification and exit codes](docs/DEVELOPMENT.md#unattended-live-app-volume-check).

Local checks cover palette contrast, preferences, UI Automation labels, keyboard navigation, search, large-text layouts, audio controls on a silent test session, and installer install/reinstall/uninstall behavior. GitHub Actions builds on Windows and checks palettes and preference compatibility without requiring audio hardware.

Hands-on Narrator/NVDA use, physical device unplug/replug, multi-monitor DPI transitions, and wider hardware coverage welcome ongoing community feedback. Automated checks do not constitute formal accessibility certification.

## License

[MIT](LICENSE), copyright 2026 XayerMorgan and contributors. NAudio and bundled .NET runtime notices are included with distributed builds in `licenses/`.
