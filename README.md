# MixonTweaks

Privacy, performance and debloat tool for Windows 10 and Windows 11.
Every change is backed up first and can be reverted.

## Download

### [⬇ Download MixonTweaks.zip](https://github.com/mixonek/mixontweaker/raw/main/MixonTweaks.zip)

`MixonTweaks.zip` in this repository is the newest build (about 60 MB). Nothing else has to be installed.
The green **Code > Download ZIP** button gives the source code together with this zip.

1. Extract the zip.
2. Run `MixonTweaks.exe` and choose **Yes** in the administrator prompt.
3. If SmartScreen warns about an unknown publisher, choose **More info** > **Run anyway**. The program is not code-signed.

Supported: Windows 10 22H2 and Windows 11 21H2 or newer, Home and Pro, 64-bit, desktops and laptops. See [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md).

## Features

- **Tweaks:** Privacy, Services, Debloat, Performance, Latency & Timing, Laptop, Network & IP, UI & Explorer, Windows Update and Windows Features.
- **Apply, Revert and live status for every tweak.** Each tweak shows its risk on this device and lists every registry value, service, task, app or feature it touches.
- **Honest ratings.** Every performance tweak is rated Effective, Situational, Placebo or Harmful, with a note on what it really does. Placebo settings from gaming guides are listed so you can see and revert them, but no preset uses them.
- **Laptop aware.** Laptops are recognised by their chassis type. Power plans, hibernation-off and power management changes that cost FPS or battery on laptops are not offered there; Wi-Fi, Bluetooth, sensors, touch, Windows Hello and brightness are never disabled on laptops. On laptops with two GPUs a game can be pinned to the dedicated GPU.
- **Presets:** Safe / Recommended, Competitive (lowest latency), Laptop Balanced, Minimal, Laptop Battery, Max Privacy, Aggressive Debloat and Restore original state. Your own selections can be exported and imported as JSON.
- **Preview only:** shows what Apply or Revert would change without changing anything.
- **Tools:**
  - Cleanup, which shows the space it frees.
  - Repair: SFC, DISM, chkdsk, Windows Update reset and more.
  - Startup apps.
  - App Installer, which uses winget and the official source only.
  - Legacy control panels.
  - System info.

The full list of tweaks is in [docs/TWEAKS.md](docs/TWEAKS.md).

## Safety and undo

- Before MixonTweaks changes a setting for the first time, its value is recorded in `backups\original-state.json` (including values that did not exist). This file is never overwritten.
- **Revert** puts back exactly the value from before the change. It never writes a guessed default; if nothing was recorded, it changes nothing and says so.
- **Revert last batch**, **Restore my original state** and a separate **Reset to Windows defaults** are on the Presets page.
- Every batch is written to a journal. If the PC crashes or loses power during a batch, the next start offers to finish it or roll it back.
- If a step fails or you press Cancel, the steps already done are rolled back. After Apply and Revert every setting is read back, and settings that did not stick (overridden by policy, a driver or OEM software) are reported.
- A System Restore point is created before every batch of changes. Removing an app without a Store listing cannot always be undone; the program warns before it does that.
- Backups can be exported to a zip file and imported again after reinstalling.
- No activators, no license changes, no telemetry and no downloads from untrusted sources. Defender is never touched while Tamper Protection is on. See [docs/SECURITY.md](docs/SECURITY.md).

Logs, backups and settings are kept in `%LOCALAPPDATA%\MixonTweaks`, so Revert keeps working when the exe is moved or started from the zip. Backups from older builds (`MixonTweaksFiles` next to the exe) are copied in on first start.

## Build from source

Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bat
build.bat
```

The script restores, builds (warnings are errors), runs the tests and publishes `MixonTweaks.exe`. It then creates `MixonTweaks.zip` in the repository folder.

Every push to `main` is also built and tested by GitHub Actions. After changing the code, run `build.bat` and commit the new `MixonTweaks.zip`.

| Folder | Contents |
|--------|----------|
| `src/MixonTweaks` | WPF app (.NET 8, MVVM) |
| `tests/MixonTweaks.Tests` | xUnit tests |
| `docs` | Tweak reference, compatibility, security notes, changelog and the engineering audit |
| `release-files` | README and LICENSE shipped inside the zip |
| `MixonTweaks.zip` | The newest build: MixonTweaks.exe, README.txt and LICENSE.txt |

## License

[MIT](LICENSE) © 2026 Mixon
