# Improvement Log — App Volume Controller

- **Project:** App Volume Controller (`1.2.0-beta.5`, WPF / .NET 10 Windows native volume mixer)
- **Track:** UTILITY (Native Windows desktop audio utility)
- **Target Audience:** Windows gamers, streamers, voice-chat users, and power users balancing games, Discord, browsers, and music across playback devices who want fast, accessible, zero-telemetry native control.
- **Baseline SHA:** `b8b6954a8eb1730693f545f6b437c0ca8f4680d2`

## North Star
This product wins when the user feels effortless, studio-grade mastery over every app and output device within 10 seconds — with zero audio glitches, zero accidental resets, and instant keyboard/visual clarity.

## Protected Strengths & User Data Invariants
1. **Local-first & zero telemetry:** No background service, no startup task, no network calls; preferences persist atomically to `%LOCALAPPDATA%\AppVolumeController\preferences.json`.
2. **Verified accessibility:** All 9 themes × 10+ accents + custom hex meet WCAG 4.5:1 text and 3:1 control contrast; Windows High Contrast, reduced motion, and 200% text scaling are first-class.
3. **Safe, reversible Mix Engine:** Mute-before-gain / gain-before-unmute ordering, 12-step Undo/Redo, external-edit protection, explicit opt-in auto-apply rules, master output untouched by app mixes.
4. **Rich studio identity:** Refined Native List, Studio Console, Outputs deck, floating Mini mixer, 8-second stereo OutputHistory, 30 fps LED meters, rotary master dial, Windows 11 Mica backdrop.
5. **User runtime safety:** Preserve running user builds (`releases/AppVolumeController.exe`), taskbar shortcut targets, and existing user preferences.

## Verify Command (Headless — Zero Desktop Interruption)
```powershell
. .\scripts\Build.Common.ps1; $dotnet = Get-DotNetPath; & $dotnet build src\AppVolumeController\AppVolumeController.csproj -c Release --nologo; $exe = 'artifacts\bin\AppVolumeController\Release\net10.0-windows\AppVolumeController.exe'; Invoke-CheckedProcess $exe '--logic-test'; Invoke-CheckedProcess $exe '--self-test'
```

## Baseline Metrics (`b8b6954`)
| Metric | Baseline Value |
| --- | --- |
| Release Build | PASS, 0 warnings, 0 errors (6,413 ms with restore) |
| Headless `--logic-test` | 46 PASS, 0 FAIL (926 ms) |
| Headless `--self-test` (live WASAPI) | 13 PASS, 0 FAIL (1,597 ms) |
| Total Headless Assertions | 59 PASS |
| Live GUI (`--ui-test` / `--smoke-test`) | `UNVERIFIED (headless-blocked — calls Window.Show())` |
| Source + Test Codebase | 37 `.cs`/`.xaml` files, 7,609 LOC |
| NuGet Dependencies | 1 (`NAudio.Wasapi 2.2.1`) |
| Release Binaries (pre-existing, running PID 55596) | `AppVolumeController.exe` (62.21 MB), `AppVolumeController-Setup.exe` (44.58 MB) |

## Baseline Scorecard (Evidence-Capped)
| Dimension | Baseline | Notes / Evidence |
| --- | --- | --- |
| Core Value | 7 | 59/59 headless logic + live WASAPI checks pass; bugs found in auto-apply badge literal escape and no-op fade stall |
| UX & Flow | 5 | Live UI `UNVERIFIED (headless-blocked)`; missing focused-row hotkeys (`M`/`0`/`F`) and `Escape` focus restore |
| Visual Craft | 5 | Live UI `UNVERIFIED (headless-blocked)`; `\\uE895` literal string bug on auto-apply badge |
| Sound & Feedback | 7 | PCM waveform and L/R channel isolation verified in `--logic-test` |
| Performance | 6 | 30 fps `OutputHistory.OnRender` allocates 8 unfrozen Pens + 8 `FindResource` calls/frame; `KnobVisual.OnRender` allocates unfrozen brushes/pens per frame |
| Code & Asset Health | 6 | Clean architecture, 0 warnings, 1 dep; case-sensitivity inconsistencies in `MixEngine`/`MixWindow`, unvalidated `MiniShortcut`, 3 unused assets in `Assets/` |
| Resilience & Data Safety | 7 | Atomic saves, corrupt JSON recovery, rollback on failed write; gaps in `MiniShortcut` normalization and case-insensitive `MixEngine` lookups |
| Accessibility | 7 | 528/528 palettes verified >=4.5:1 / >=3:1; `WindowKeyDown` Escape skips `CloseQuickSet()` focus restoration |
| Identity | 5 | Live feel `UNVERIFIED (headless-blocked)` |
| Signature Wow | 5 | Live feel `UNVERIFIED (headless-blocked)` |

## Active Playbook
- Always run the headless Verify Command after every atomic change; never invoke `--ui-test` or `--smoke-test` when headless-only is required.
- Never kill or overwrite a running user `AppVolumeController.exe` process.
- Every bug fix or structural improvement must add a deterministic headless assertion in `--logic-test` (or `--self-test`) proving the fix and preventing regressions.
- **Pass 1 Rule:** Audit every app-key lookup/comparison (`Key`, `TriggerKey`, `ToDictionary`, `ToLookup`) for `StringComparer.OrdinalIgnoreCase` consistency, and scan UI strings for accidental double-escaped Unicode literals (`\\uXXXX`).
- **Pass 2 Rule:** Whenever modifying a custom WPF `FrameworkElement` (`OnRender`), verify it headlessly in `--logic-test` via `Measure`/`Arrange` + `DrawingVisual.RenderOpen()` so cold-start and theme-change rendering regressions are caught without opening a window.
- **Pass 3 Rule:** Whenever adding or changing a keyboard shortcut or user-facing behavior, update `docs/HELP.html`, `docs/USER-GUIDE.md`, and `README.md` in the same pass and assert the new shortcut's presence in `DesktopIntegration.ReadHelp()` inside `--logic-test` so docs cannot drift from the shipped binary.

## Failed / Reverted Experiments
*(None yet)*

## Pass History

### Pass 1 — Correctness, Zero-Alloc OutputHistory & Focused-Row Hotkeys
- **Targets & Decisions:**
  1. **KEEP (Pain Killer):** Fixed literal `"\\uE895"` auto-apply badge escape in `MainWindow.Mixes.cs`, unified `OrdinalIgnoreCase` key matching across `MixEngine`, `MixWindow`, and `MainWindow`, returned pending count from `MixEngine.Prepare()` to short-circuit 600 ms no-op fade stalls, and normalized invalid/null `MiniShortcut` to `"Off"` in `Preferences.Load()`.
  2. **KEEP (Foundation):** Cached frozen `Pen`/`Brush` resources in `OutputHistory.ApplyTheme()` (240 unfrozen Pen allocs/sec + 240 `FindResource` calls/sec → 0/frame at 30 fps) and added NaN/Infinity/out-of-range clamping in `OutputHistory.Push()`.
  3. **KEEP (UX/A11y):** Fixed `WindowKeyDown` `Escape` handler to call `CloseQuickSet()` (restoring anchor focus) and added focused-row `M` (mute), `0` (0%), and `F` (favorite) hotkeys via testable `MainWindow.TryApplyRowKey()`.
- **Measured Impact:**
  - Build: 0 warnings, 0 errors (4,566 ms)
  - `--logic-test`: **63 PASS** (+17 assertions, including 10,000-app JSON round-trip & 10,000 `OutputHistory` pushes), 600 ms
  - `--self-test`: **13 PASS**, 1,435 ms
  - Total headless assertions: **76 PASS** (baseline: 59)

### Pass 2 — Zero-Alloc Rendering, Corrupt Prefs Backup & Power-User Precision
- **Targets & Decisions:**
  1. **KEEP (Performance/Foundation):** Cached theme brushes/pens in `LedMeter` (eliminating 5 `TryFindResource` calls × N meters × 30 fps), `KnobVisual` (eliminating 14+ unfrozen brush/pen allocs per drag frame), and `DialBackdrop` (freezing `StreamGeometry` and caching `Pen`/`RadialGradientBrush`).
  2. **KEEP (Resilience/Data Safety):** Preserved `.corrupt.bak` on `JsonException` in `Preferences.Load()`, unified `OrdinalIgnoreCase` session grouping in `MainWindow.Refresh()`, and bounded `IconService` cache to 256 entries.
  3. **KEEP (Power-User UX):** Extended search to match both display name and executable key (`MatchesSearch`) with cached trimmed query, and added `Shift` fine-precision control on the rotary master knob (drag `0.2` vs `0.6`, wheel `±1%` vs `±2%`).
- **Measured Impact:**
  - Build: 0 warnings, 0 errors (3,869 ms)
  - `--logic-test`: **70 PASS** (+7 assertions including headless off-screen `OnRender` checks for all 4 custom controls), 662 ms
  - `--self-test`: **13 PASS**, 1,204 ms
  - Total headless assertions: **83 PASS** (baseline: 59)

### Pass 3 — Friendly-Name Fallbacks, Ctrl+L View Toggle, Crash Log & Docs Sync
- **Targets & Decisions:**
  1. **KEEP (Pain Killer/Polish):** Added built-in friendly-name fallbacks in `AudioService.FriendlyName()` for 14 common apps (`msedge`, `chrome`, `firefox`, `brave`, `opera`, `spotify`, `obs64`/`obs32`, `vlc`, `steam`, `teams`/`ms-teams`, `slack`, `zoom`, `applemusic`, `itunes`) when executable metadata is blocked on elevated/sandboxed processes.
  2. **KEEP (Ergonomics/Diagnostics):** Added `Ctrl+L` shortcut to toggle between List and Console views (`MainWindow.xaml.cs`), and added best-effort crash logging to `%LOCALAPPDATA%\AppVolumeController\last-error.log` in `App.xaml.cs`.
  3. **KEEP (Docs Sync):** Updated embedded offline `docs/HELP.html`, `docs/USER-GUIDE.md`, `README.md`, and `CHANGELOG.md` to match all shipped shortcuts, Shift fine knob precision, executable-key search, and `.corrupt.bak` preferences backup.
- **Measured Impact:**
  - Build: 0 warnings, 0 errors (4,218 ms)
  - `--logic-test`: **72 PASS** (+26 total over baseline), 771 ms
  - `--self-test`: **13 PASS**, 1,334 ms
  - Total headless assertions: **85 PASS** (baseline: 59)

## Flagged for Review (Unreferenced Assets Not Deleted)
- `src/AppVolumeController/Assets/favicon.ico` (10.9 KB), `speaker.png` (4.7 KB), and `speaker.svg` (0.35 KB) are not referenced by the app build, but `favicon.ico` and `speaker.png` are generated by `scripts/Generate-Icon.ps1` — kept intact for review.

## Final Scorecard (Evidence-Capped)
| Dimension | Baseline | Final | Hard Evidence |
| --- | --- | --- | --- |
| Core Value | 7 | 8 | 85/85 headless assertions (+26 new) including live WASAPI `--self-test`, case-insensitive MixEngine, no-op fade short-circuit, and elevated-app friendly names |
| UX & Flow | 5 | 5 | Focused-row `M`/`0`/`F`, `Ctrl+L`, exe-key search, and Shift fine knob verified in `--logic-test`; live GUI interaction remains `UNVERIFIED (headless-blocked)` (cap 5) |
| Visual Craft | 5 | 5 | Fixed `\\uE895` literal badge bug and verified headless `OnRender`; live visual feel remains `UNVERIFIED (headless-blocked)` (cap 5) |
| Sound & Feedback | 7 | 7 | Synthesized chime and L/R stereo isolation verified via PCM buffer assertions in `--logic-test` |
| Performance | 6 | 8 | Eliminated 240 unfrozen Pen allocs/sec in `OutputHistory`, 5×N×30 fps `TryFindResource` lookups in `LedMeter`, and 14+ unfrozen brush/pen allocs/frame in `KnobVisual` + `DialBackdrop`; bounded `IconService` cache; `--logic-test` runs 72 checks (incl. 10k JSON + 10k history pushes) in 771 ms |
| Code & Asset Health | 6 | 8 | 0 warnings, 0 errors, 1 NuGet dep, unified `OrdinalIgnoreCase` lookups across all services/windows, embedded `HELP.html` verified in `--logic-test` |
| Resilience & Data Safety | 7 | 9 | Added `.corrupt.bak` preservation on corrupt `preferences.json`, `MiniShortcut` validation, NaN/Infinity clamping in `OutputHistory`, 10k-entry torture tests, and best-effort `last-error.log` crash trace |
| Accessibility | 7 | 8 | 528/528 palettes verified >=4.5:1 / >=3:1; fixed `Escape` focus restore via `CloseQuickSet()`; full keyboard coverage (`M`/`F`/`0–4`/`Ctrl+L`); live screen reader remains `UNVERIFIED` |
| Identity | 5 | 5 | Live feel `UNVERIFIED (headless-blocked)` (cap 5) |
| Signature Wow | 5 | 5 | Shift fine-precision rotary dial verified via unit assertions; live tactile feel `UNVERIFIED (headless-blocked)` (cap 5) |

## Next Run Targets
1. **Interactive Headless/Offscreen UI Verification Harness:** Run `--ui-test` in an isolated desktop/CI session (or off-screen virtual desktop) to lift the `UNVERIFIED (headless-blocked)` cap on UX, Visual Craft, Identity, and Signature Wow with screenshot diffs.
2. **Release Binary Refresh (`Build.ps1 -Installer`):** Close the running `releases/AppVolumeController.exe` when convenient and run `.\Build.ps1 -Installer -NoPush` to update `releases/AppVolumeController.exe`, `releases/AppVolumeController-Setup.exe`, and `releases/Info/` checksums.
3. **WASAPI Event-Driven Session Discovery (`IAudioSessionNotification`):** Replace/augment the 3-second polling `AudioService.Scan()` with event-driven session notifications to cut idle CPU/COM churn and make new apps appear in <100 ms instead of up to 3 seconds.
