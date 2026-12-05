# MixonTweaks

Privacy, performance and debloat tool for Windows 10 and Windows 11.
Every change is backed up first and can be reverted.

## Download

Open the **Releases** page and download one of these:

| File | Size | Needs |
|------|------|-------|
| `MixonTweaks.zip` | about 60 MB | nothing, works out of the box |
| `MixonTweaks-light.zip` | about 1 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0), or `winget install Microsoft.DotNet.DesktopRuntime.8` |

1. Extract the zip.
2. Run `MixonTweaks.exe` and choose **Yes** in the administrator prompt.
3. If SmartScreen warns about an unknown publisher, choose **More info** > **Run anyway**. The program is not code-signed.

Supported: Windows 10 22H2, Windows 11 23H2 / 24H2 / 25H2, 64-bit.

## Features

- **Tweaks:** Privacy, Services, Debloat, Performance, Laptop, Network & IP, UI & Explorer, Windows Update and Windows Features.
- **Apply, Revert and live status for every tweak.** Each tweak also shows a risk level and lists every registry value, service, task, app or feature it touches.
- **Presets:** Minimal, Standard, Gaming, Laptop Battery, Max Privacy, Aggressive Debloat and Revert Everything. Your own selections can be exported and imported as JSON.
- **Tools:**
  - Cleanup, which shows the space it frees.
  - Repair: SFC, DISM, chkdsk, Windows Update reset and more.
  - Startup apps.
  - App Installer, which uses winget and the official source only.
  - Legacy control panels.
  - System info.

The full list of tweaks is in [docs/TWEAKS.md](docs/TWEAKS.md).

## Safety

- The original state is saved before any change, including values that did not exist. Revert restores exactly that state.
- If a step fails or you press Cancel, the steps already done are rolled back.
- A System Restore point is created before the first change of each session.
- No activators, no license changes and no downloads from untrusted sources. Defender is never touched while Tamper Protection is on.

Logs, backups and settings are kept in `%LOCALAPPDATA%\MixonTweaks`, so Revert keeps working when the exe is moved or started from the zip. Backups from older builds (`MixonTweaksFiles` next to the exe) are copied in on first start.

## Build from source

Requires Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bat
build.bat
```

The script restores, builds (warnings are errors), runs the tests and publishes `MixonTweaks.exe`. It then creates `MixonTweaks.zip` and `MixonTweaks-light.zip` in the repository folder.

Every push to `main` is also built by GitHub Actions. The zips are published as the `latest` release.

| Folder | Contents |
|--------|----------|
| `src/MixonTweaks` | WPF app (.NET 8, MVVM) |
| `tests/MixonTweaks.Tests` | xUnit tests |
| `docs` | Tweak reference |
| `release-files` | README and LICENSE shipped inside the zips |

## License

[MIT](LICENSE) © 2026 Mixon
