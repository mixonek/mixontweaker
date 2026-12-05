# MixonTweaks engineering audit

This audit was made before the overhaul. It records how the program was built, every mechanic it
offers, and every problem found. The per-tweak inventory (all tweaks with their exact changes, revert
behavior, risk, effectiveness and Windows/edition/device support) is generated from the catalog by the
test suite into [TWEAKS.md](TWEAKS.md) and [COMPATIBILITY.md](COMPATIBILITY.md), so it can never drift
from the code.

## 1. Solution map

| Item | Value |
|------|-------|
| Solution | `MixonTweaks.sln` |
| App project | `src/MixonTweaks/MixonTweaks.csproj`: .NET 8, `net8.0-windows`, WPF, MVVM (CommunityToolkit.Mvvm 8.2.2) |
| Test project | `tests/MixonTweaks.Tests`: xUnit, `net8.0`; compiles `Core/**` and `Tweaks/**` directly, so tests run on any OS with fakes |
| NuGet | CommunityToolkit.Mvvm, System.Management (WMI), System.ServiceProcess.ServiceController; tests: xunit, Microsoft.NET.Test.Sdk |
| Entry point | `App.xaml.cs` `OnStartup`: elevation check, single-instance mutex, data folder, logger, global exception handlers, `AppServices`, `MainWindow` |
| Elevation | `app.manifest` `requireAdministrator` plus a runtime `IsInRole` check with a `runas` relaunch |
| Build | `build.bat` (restore, build with warnings as errors, test, publish single-file, zip); GitHub Actions `.github/workflows/build.yml` |
| Baseline build | `dotnet build -c Release`: 0 warnings, 0 errors. `dotnet test`: 79 passed |

### Layers

```
Views (XAML) ──> ViewModels (MainViewModel = IShellHost: busy state, progress, cancel, dialogs)
                    │
                    ▼
Core/Engine:  TweakEngine (detect / apply / revert, per-tweak backups, rollback)
              BatchRunner (runs many tweaks, progress, cancellation)
              RestorePointService
              Actions/* (one class per kind of change)
                    │
                    ▼
Core/Platform: interfaces (IRegistry, IServiceManager, ITaskSchedulerService, ICommandRunner,
               IAppxManager, IOptionalFeatureManager, IPowerManager, IHostsFile)
               Windows/* implementations (registry API, ServiceController, Task Scheduler COM,
               process runner, WMI, powercfg, DISM, PowerShell)
Core/Services: maintenance tools (cleanup, repair, network, startup apps, winget, system info)
Tweaks/*:      the catalog (declarative builders) and presets
```

### Engine core

- **Tweak model:** `TweakDefinition` holds the metadata: id, name, description, category, group, risk,
  restart kind, build range, edition, device scope, tags, exclusive group and the list of
  `TweakAction`s. Every action implements `DetectAsync`, `CaptureAsync`, `ApplyAsync`,
  `RestoreAsync(snapshot)` and `RevertToDefaultAsync`.
- **Action kinds:**
  - registry: set a value, delete a value, delete a key tree, or set a value under every subkey;
  - service start type;
  - scheduled task enable/disable;
  - Appx removal;
  - optional feature and capability;
  - power setting and power plan;
  - hosts file block;
  - follow-up command (for example restarting a service);
  - custom actions (hibernation, reserved storage, svchost split, Store search database, OneDrive,
    boot menu policy).
- **State:** `TweakEngine.DetectAsync` aggregates the action states into Applied, Not applied,
  Partial, Not available or Error. The UI keeps one `TweakItemViewModel` per tweak, shared by every
  page.
- **Backups:** before the first change, `ApplyCoreAsync` captures every action's original state and
  writes `Backups/<id>.json` atomically, plus a `.reg` export. Originals are shared between tweaks that
  touch the same setting (by signature). A failed action rolls back the earlier ones.
- **Concurrency:** one `SemaphoreSlim` serializes all writes. Detection runs on the thread pool. The
  UI awaits everything, and long work goes through `RunAsync` with progress and cancellation.
- **Logging:** `FileLogger` writes one file per session to `MixonTweaksFiles/Logs` next to the exe and
  keeps 30 files.
- **External calls:** `ProcessCommandRunner` handles timeouts, process-tree kill, exit codes and
  stdout/stderr capture. Tools called: PowerShell (encoded commands), DISM, powercfg, sc/schtasks
  fallback, icacls, bcdedit, netsh, ipconfig, winget, sfc, chkdsk, winmgmt, w32tm, gpupdate, lodctr,
  shutdown, taskkill, WSReset.
- **Network calls:** only winget (official `winget` source; `msstore` to reinstall removed Store apps)
  and DISM/Windows Update when the user enables a feature or capability. There is no telemetry.

## 2. Mechanics inventory (summary)

There are 455 tweaks. Per-tweak detail is in [TWEAKS.md](TWEAKS.md).

| Area | Count | How applied | Revert | Detects state |
|------|-------|-------------|--------|---------------|
| Privacy | 89 | registry policies and settings, scheduled tasks, hosts block, services | exact backup | yes |
| Services | 33 | service start type (stops a service it disables) | exact start type, restarts it if it was running | yes |
| Debloat | 159 | Appx removal (user/all users + provisioned + deprovision key), OneDrive uninstaller, policies | re-register, then Store reinstall via winget msstore, then the Store page | yes (installed or not) |
| Performance | 27 | power plans and settings, registry, hibernation, reserved storage, svchost split | exact backup | yes |
| Laptop | 15 | power settings (AC/DC), registry | exact backup | yes |
| Network | 7 | registry (per-interface), netsh follow-ups | exact backup | yes |
| UI & Explorer | 93 | registry, Explorer restart / sign-out, bcdedit boot menu | exact backup | yes |
| Windows Update | 11 | official update policies | exact backup | yes |
| Windows Features | 21 | DISM features and capabilities | DISM back to the previous state | yes |

| Other mechanic | Notes |
|----------------|-------|
| Presets | Minimal, Standard, Gaming, Laptop Battery, Max Privacy, Aggressive Debloat, Revert Everything, JSON import/export |
| Quick selections | Service tiers (Safe, Gaming, Aggressive); app groups (Xbox, OEM) |
| Cleanup | 13 targets, measured before and after; recycle bin through the Shell API; DISM component store |
| Repair | DISM check/scan/restore, SFC, chkdsk /scan, WMI verify/salvage, Windows Update reset, Store reset, winget repair, Defender signatures, Start/search re-register, icon cache, Explorer restart, time sync, performance counters, gpupdate, firewall reset |
| Network page | DNS providers per adapter, static IP / DHCP with backup, flush DNS, release/renew, Winsock reset, IP reset, hosts reset |
| Startup apps | Run keys and Startup folders, toggled through StartupApproved like Task Manager |
| App installer | winget (official source only) with installed-state detection |
| Legacy panels | 52 classic control panels and consoles |
| System info | Read-only WMI and registry summary, text export, battery/sleep/energy reports |
| UI | Global search with filters, risk/status badges, high-risk confirmation, live log, summary with restart choices, virtualized lists |

## 3. Problems found

Severity: **C** critical (user-visible failure), **H** high, **M** medium, **L** low.

| # | Sev | Problem | Where |
|---|-----|---------|-------|
| 1 | C | Backups live in `MixonTweaksFiles` next to the exe. Running the exe from another folder, or straight from the zip (Windows extracts it to a new temp folder every time), loses every backup. **Revert Everything** then reports nothing to revert. This is the "revert doesn't work" report. | `DataFolders`, `App.xaml.cs` |
| 2 | C | The **Gaming** preset activates the High Performance plan, turns off power throttling and turns off hibernation on laptops too. On laptops whose CPU and GPU share one power/thermal budget, this lowers GPU clocks. It also overrides the OEM performance modes and the Windows 11 power-mode slider, and removes the battery-saving hibernate fallback. This is the "worse FPS on a laptop" report. | `TweakCatalog`, `PerformanceTweaks` |
| 3 | C | On Modern Standby (S0) laptops Windows hides the classic High/Ultimate Performance schemes; duplicating them fails, so the Gaming preset shows errors. | `PowerPlanAction`, `SystemProbe` |
| 4 | H | Revert without a per-change backup writes a "Windows default" instead of the real original value. There is no snapshot of the system before the first change. | `TweakEngine.RevertCoreAsync` |
| 5 | H | No transaction journal: if the app is killed or the PC loses power mid-batch, the next start does not know about the unfinished batch. | `BatchRunner` |
| 6 | H | "Foreground app priority" (Win32PrioritySeparation 0x26) is described as "longer, fixed time slices". 0x26 actually means short, variable quanta with maximum foreground boost, which is what Windows client editions already do with the default value 2. The tweak is a placebo, and it was in the Gaming preset. | `PerformanceTweaks` |
| 7 | H | Laptop-critical services (Bluetooth, touch keyboard) can be disabled on laptops; the NFC/payments service is in the Gaming preset although laptops can have NFC. | `ServiceTweaks` |
| 8 | H | OEM apps that control fans, performance modes, battery charge limits and Fn keys (OMEN Gaming Hub, HP Power Manager, Lenovo Vantage, MyASUS, MSI Center) are Low risk and selected by the OEM quick selection. | `DebloatTweaks` |
| 9 | H | Removing the Xbox app (needed for Game Pass PC games) is Low risk. | `DebloatTweaks` |
| 10 | M | No dry-run; the only preview is the high-risk confirmation. | UI / engine |
| 11 | M | No verification after apply or restore, only re-detection. Settings that were overridden (Group Policy, OEM software, driver) are not reported as "did not stick". | `MainViewModel` |
| 12 | M | A restore point is created only once per session, not before every batch. | `MainViewModel.EnsureRestorePointAsync` |
| 13 | M | Boot menu policy detection parses `bcdedit /enum` text, which may be localized. | `SpecialActions.LegacyBootMenu` |
| 14 | M | Store search database detection parses `icacls` text. | `SpecialActions.StoreSearchResults` |
| 15 | M | `HostsBlockAction.CaptureAsync` writes a file. A read operation has a side effect, which breaks dry-run and baseline capture. | `HostsBlockAction` |
| 16 | M | Commands are built by string concatenation and passed as one argument string (43 places). | `CommandSpec`, all callers |
| 17 | M | Logs contain full user-profile paths, which include the Windows user name. | `FileLogger` |
| 18 | M | No export/import of backups; no backup format version. | `BackupStore` |
| 19 | M | Presets do not consider the device type, and there are no laptop-specific performance presets. | `Presets` |
| 20 | M | Latency coverage is missing: fullscreen optimizations, optimizations for windowed games, MMCSS system responsiveness and per-game GPU preference on hybrid-graphics laptops. | catalog |
| 21 | L | The detection `CancellationTokenSource` in `MainViewModel` is replaced without being disposed. | `MainViewModel.DetectAllAsync` |
| 22 | L | The light (runtime-dependent) build was a second download to maintain; removed by request. | `build.bat`, workflow |
| 23 | L | "Classic S3 sleep" is offered on laptops that do not use Modern Standby (where it does nothing) and can remove sleep entirely on firmware without S3. | `LaptopTweaks` |
| 24 | L | The .NET analyzers run only at their default level. | csproj |
| 25 | L | `MainWindow.WaitAndClose` is an `async void` method that is not an event handler. | `MainWindow.xaml.cs` |

No empty `catch {}` blocks or `.Result`/`.Wait()` calls were found. The typed catches that return
"not found" (task scheduler, PATH probing, WMI date parsing) translate an expected condition and are kept.

## 4. Status

All 25 items are fixed. The fix for each one is listed in [CHANGELOG.md](CHANGELOG.md), under the
same number. Security notes, including every action that can reach the network, are in
[SECURITY.md](SECURITY.md).

The engine is covered by 133 unit tests that run on fakes of the registry, services, scheduled
tasks, apps, power plans and commands. They cannot show how a real Windows build reacts, so the
manual tests below are still needed before a release.

## 5. Manual test plan

### Virtual machines

Run on clean VMs with a checkpoint taken before the first start:

| VM | Edition | Device |
|----|---------|--------|
| Windows 10 22H2 | Home | desktop |
| Windows 10 22H2 | Pro | desktop |
| Windows 11 21H2 (22000) | Pro | desktop |
| Windows 11 23H2 (22631) | Home | desktop |
| Windows 11 24H2 (26100) | Pro | desktop |

On each VM:

1. Start the program from the zip (not extracted) and confirm the UAC prompt. Check that
   `%LOCALAPPDATA%\MixonTweaks` is created and the exe folder stays empty.
2. Export `reg export HKLM\SOFTWARE`, `HKLM\SYSTEM\CurrentControlSet` and `HKCU` before any change.
3. Apply each preset with **Preview only** on: nothing may change (compare the exports).
4. Apply **Safe / Recommended**, then **Competitive**. Reboot. Every card must show Applied, and the
   summary must list nothing as "did not stick".
5. Close the program, move the exe to another folder, start it again and use **Restore my original
   state**. Reboot and export the registry again: the three exports must match the first ones
   except for values Windows changes on its own (timestamps, MRU lists, counters).
6. Apply a batch and turn the VM off during it (hard power off). On the next start the program
   must offer to finish or roll back the batch; both must leave a consistent state.
7. Apply a batch, press **Cancel** in the middle: the steps already done must be rolled back.
8. Change the Windows display language (for example to Polish or German) and repeat step 4:
   detection must show the same statuses.
9. **Reset to Windows defaults** on a few tweaks: the values must match a clean install.
10. Check that a System Restore point is created before every batch (System Protection must be on).

### Laptops

Use at least one laptop with Modern Standby and one with S3 sleep, ideally one with two GPUs
(Intel or AMD integrated plus NVIDIA or AMD dedicated).

1. The Laptop page is shown and the High / Ultimate Performance plans are not offered.
2. Apply **Laptop Balanced**, reboot, then check:
   - Battery: the percentage and the battery flyout work; the battery report runs.
   - Sleep: closing the lid sleeps the laptop and opening it wakes it; Start > Power > Sleep works.
   - Hibernate at critical battery still works (Settings > Power, or `powercfg /a`).
   - Wi-Fi connects and reconnects after sleep; Bluetooth devices pair and reconnect.
   - Brightness keys and the brightness slider work; adaptive brightness can still be set.
   - The touchpad (gestures, tapping, scrolling) and the touchscreen and pen, if present, work.
   - Fn keys, keyboard backlight and the OEM app's fan or performance modes work.
   - Windows Hello face or fingerprint sign-in works.
3. **Latency & Timing > Run a game on the high-performance GPU**: pick a game exe and check in
   Task Manager (GPU engine column) that it runs on the dedicated GPU.
4. **Restore my original state**, then repeat step 2.

### Measuring FPS and latency

Measure before and after each preset, with the same game, scene, resolution and settings, after a
reboot, on mains power for laptops, with at least three runs of 60 seconds each.

- **PresentMon** (or **CapFrameX**, which uses it): average FPS, 1% and 0.1% low FPS, frame time
  variance, and "Display latency" / "Click to photon" where the GPU driver reports it.
- Compare the median of the runs. Differences under about 2-3% are measurement noise.
- On laptops also log CPU and GPU power and clocks (HWiNFO): a lower GPU power limit after a
  change is a sign that the CPU took the shared power budget.
- Treat a tweak as Effective only when it shows a repeatable gain; update its rating otherwise.
