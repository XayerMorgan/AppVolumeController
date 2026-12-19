# Development and releases

## Requirements

- Windows 10 22H2 / Windows 11, Intel/AMD x64.
- .NET 10 SDK, Git, and PowerShell.
- Inno Setup 6.4+ for installer builds only.
- A working playback device for local Core Audio and live startup checks.

The build uses `dotnet` from PATH, or the optional private SDK under `%LOCALAPPDATA%\AppVolumeControllerSDK`. Inno Setup can be supplied explicitly with `-InnoSetupPath 'C:\path\ISCC.exe'` or `INNO_SETUP_PATH`; common installed locations are also detected. Build scripts do not install tools automatically.

## Build and verify

```powershell
.\Build.ps1
.\releases\AppVolumeController.exe

# Logic, UI, Core Audio, and startup checks in a separate verification folder.
.\Build.ps1 -Verify

# Standalone EXE, installer, offline help, MIT license, and checksums.
.\Build.ps1 -Installer -Verify

# Installs a temporary copy, verifies it, reinstalls it, then removes it.
.\scripts\Test-Installer.ps1
```

Close running copies first. The installer check refuses to replace an existing registered installation. Its temporary app and logs are under `artifacts/installer-test`; it verifies the installed payload, shortcut target/icon, uninstall registration, startup, and unchanged user preferences. A failed test attempts to uninstall only its own temporary copy.

Select **Demo** in the mixer or launch the executable with `--demo`. This mode creates no audio service and saves no edits. Its sample channels use generated peak values only.

`MixEngine` applies gain and mute changes to session IDs. Logic tests use in-memory targets for partial writes, disconnects and undo. `MixChecks.cs` also drives the WPF dialogs and demo in UI tests.

The Mini mixer reuses the same window, history control, session collection and audio service. Its optional global shortcut is scoped to the window lifetime. The smoke test clears shortcuts and saved rules in memory before opening the live window.

Mix changes capture per-session state before applying. A timed fade pauses rescans while it holds session handles. Every step compares actual levels to the last write and yields to outside adjustments. Only completed changes enter the 12-step history. Undo and Redo store session IDs and values. Reversing an action records only fields successfully restored. Rules compare successful scans with the same endpoint. Incomplete scans invalidate the baseline.

Local `--ui-test` checks use sample rows and never create an audio service or write user preferences. `--self-test` checks its own silent audio session, restores its level and mute state, then verifies Windows session discovery. It leaves system device selection unchanged. A restricted process may be able to change its own session even when Windows does not return a session list. In that case the test reports the discovery failure. `--smoke-test` reads real sessions with remembered-volume restoration disabled. `--logic-test` covers palettes and preference persistence without UI focus or audio hardware; this is the check used on hosted Windows CI.

Direct diagnostic arguments write results beside the executable, so run them from a writable development folder. `Build.ps1 -Verify` automatically uses an isolated folder and keeps all logs/screenshots out of release packages.

## Publish successful builds with command-line Git

This checkout can publish changed builds automatically. To opt in, create an untracked `.publish-build.local` in the repository root with the exact fetch and push URL for your own repository.

```json
{"origin":"https://github.com/XayerMorgan/AppVolumeController.git"}
```

With that file present, a successful `Build.ps1` on `main` commits changes to the project source, tests, build files, artwork and guides, then pushes to `origin/main` and verifies the remote commit. Review changes in those paths before building. Generated packages and local logs stay out of Git. Unchanged builds skip the commit. CI and other checkouts have no automatic publishing by default.

Use `.\Build.ps1 -NoPush` for a local-only build. Remove the local settings file to turn off automatic publishing. Command-line Git needs an existing noninteractive login and a writable checkout. The script leaves pre-staged changes alone. A different origin, an unexpected branch history or a failed Git command stops publication. After resolving a delivery error, run `.\scripts\Publish-Build.ps1` to retry the current build without recompiling.

When a previously verified push was made from a read-only checkout, the optional local fields `publishedFrom` and `publishedTo` identify the exact old local and published commit IDs. If both match, the script fast-forwards Git metadata before comparing files. This requires a clean index and a verified ancestor relationship. Working files stay in place.

## Unattended live app volume check

Build the mixer first, then run `./scripts/Build-AudioCheck.ps1`. Rebuild the check after each mixer build. The script verifies that the mixer and NAudio DLLs match the current published files. The checker stays in `artifacts/AudioCheck` and is excluded from release packages.

Open `artifacts/AudioCheck/AudioCheck.exe` from your signed-in Windows desktop. The result appears briefly and the window closes on its own. For an unattended run, use the same executable with `--quiet`. In Windows Task Scheduler choose **Run only when user is logged on**, use your normal account and leave elevated privileges off. No background service, scheduled task or change to Windows permissions is installed by this project.

The check starts a separate process that plays silence. It uses the published mixer's audio service to locate that process by ID and change its volume and mute state. A fresh scan verifies both changes, then another scan verifies restoration. The original Core Audio self-test runs next. No other app is selected for adjustment. No system volume, default output, saved mix or user preference is changed. The checker does not record sound or log the names of other apps.

For a script that needs the exit code, run this from the repository root in a desktop PowerShell session.

```powershell
$check = Start-Process -FilePath '.\artifacts\AudioCheck\AudioCheck.exe' -ArgumentList '--quiet' -WindowStyle Hidden -Wait -PassThru
Get-Content -LiteralPath '.\artifacts\AudioCheck\AudioCheck.log'
exit $check.ExitCode
```

| Exit | Result | Meaning |
| --- | --- | --- |
| 0 | PASS | Cross-process control, restoration and the mixer self-test passed. |
| 1 | FAIL | A check failed or could not start. Check the default output and stop any duplicate check. |
| 2 | BLOCKED | Outputs were present but Windows provided no usable app lists. Retry from the ordinary desktop session. |

Use the timestamp and mixer version in `AudioCheck.log` beside the executable. The second stage writes `self-test.log` only when it runs. In a restricted build process, changing its own session can succeed even when Windows denies access to app lists on every output. Treat that result as unverified. Keep hardware tests separate from hosted CI.

## Project layout

| Path | Contents |
| --- | --- |
| `src/AppVolumeController/` | WPF windows, models, services, icon assets, and project file |
| `tests/AppVolumeController.Checks/` | Diagnostic checks linked into the app |
| `tests/AudioCheck/` | Standalone desktop verification of live app volume and mute |
| `scripts/` | Build, installer verification, and icon generation |
| `installer/` | Inno Setup definition |
| `docs/` | Online/offline help, development guide, and sample screenshots |
| `licenses/` | Source dependency notices |
| `.github/` | Windows CI, issue forms, and pull request template |
| `artifacts/` | Ignored build intermediates, publish output, and verification results |
| `releases/` | Ignored release binaries, guides, and checksums |

`Directory.Build.props` routes intermediates into `artifacts`. The installer and audio checker use the folder build under `artifacts/builds/<version>/win-x64`. The standalone is a separate self-contained single-file publish. The script verifies it in isolation before replacing `releases/AppVolumeController.exe`. Close that EXE before building. `artifacts/latest.txt` records the most recent successful build for diagnostics.

Use `-Installer` to generate `releases/AppVolumeController-Setup.exe`. Future builds refresh both executables when the installer already exists or local publishing is enabled. The installer reuses the previous installation folder and AppId. The live process and its shortcuts share a version-independent Windows AppUserModelID. Demo uses a separate ID. The standalone uses its own fixed executable path. Keep these names stable across releases.

## Prepare a release

1. Update `Version`, `AssemblyVersion`, and `FileVersion` in the project. Use a beta version until validation warrants a stable release.
2. Update `CHANGELOG.md`, relevant help pages, download links, and release notes. Keep the installer AppId unchanged.
3. Run `Build.ps1 -Installer -Verify`, then `scripts/Test-Installer.ps1` on a clean installation account.
4. Check the package contents and `SHA256SUMS.txt`. Include the MIT license and all runtime/dependency notices. Do not package screenshots of live user sessions, preferences, logs, signing keys, or build intermediates.
5. Commit the verified source. For a public release, create an annotated version tag and publish the two EXEs plus the supporting files from `releases/Info`. Mark beta releases as prereleases.

Binaries are not committed to Git. Releases are currently unsigned; disclose this in the download instructions. Never disable platform security protections or distribute a signing key in the repository.

## Device and activity checks

`MainWindow.Outputs.cs` reconciles cards by endpoint ID. The default channel shares the master controls. Other devices are addressed by ID. Per-device polling runs only when Outputs is visible. `AppRow.TrackSignal` uses monotonic time and raw peaks to expire recent activity independently of meter animation. `OutputChecks.cs` exercises the history engine and simulated device controls. A successful demo run does not verify Windows session enumeration.

## UI and documentation changes

Use semantic brushes in `ThemeService` and `App.xaml`. Preserve keyboard commands, screen-reader labels, and text cues. Verify minimum window widths at 200% text. Keep `docs/HELP.html` fully offline. The installed app includes a copy beside the EXE. The standalone embeds the guide with dependency notices and writes it to the user's local app data on F1.

After UI changes, regenerate sample renders with the UI checks and copy `mixer-refined-dark.png`, `mixer-studio-console.png`, `mixer-refined-light.png`, `outputs.png`, `mini-mixer.png`, `mix-review.png`, and `appearance-v2.png` from the sample UI output into `docs/images`. Never use the real-device smoke screenshot for public documentation. `scripts/Generate-Icon.ps1` regenerates the app ICO, matching favicon, and PNG.
