# Security and privacy

## No telemetry

MixonTweaks sends nothing about you, your PC or your use of the program to anyone. There is no
analytics, crash reporting, update check or "phone home" of any kind. The program contains no
HTTP client: it never opens a network connection itself.

## What can reach the network

A few actions start a Windows tool that talks to the internet. Each of them only runs when you
start that action yourself.

| Action | Tool | What it contacts |
|--------|------|------------------|
| Tools > App Installer (install, upgrade, uninstall, export) | `winget` with `--source winget` | The official winget package source (Microsoft) and the download URL of the package you chose |
| Revert of a removed Store app | `winget install --source msstore` | The Microsoft Store |
| "Open in Store" for a removed app | `ms-windows-store:` link | The Microsoft Store app |
| Repair > DISM RestoreHealth | `DISM.exe` | Windows Update, to download clean system files |
| Repair > Reset Windows Update components | Service control and folder renames | Nothing itself; Windows Update downloads its cache again on the next check |
| Repair > Reset Microsoft Store cache | `wsreset.exe` | The Microsoft Store |
| Repair > Repair winget | `winget source reset/update` | The official winget source |
| Repair > Update Microsoft Defender signatures | `MpCmdRun.exe -SignatureUpdate` | Microsoft Defender update servers |
| Repair > Resynchronize time, and the tweak `net.ntp-pool` | `w32tm` | The configured time server (`time.windows.com`, or `pool.ntp.org` with the tweak) |
| Windows Features (turning a feature or capability on) | `DISM /Enable-Feature`, `DISM /Add-Capability` | Windows Update, when Windows needs to download the feature |
| Network & IP > DNS | `Set-DnsClientServerAddress` | Nothing directly; Windows then asks the DNS provider you picked (Cloudflare, Google or Quad9) |

Re-registering a built-in app (`Add-AppxPackage -RegisterByFamilyName`) works offline from the copy
Windows keeps on disk.

Programs are installed only with winget from the official `winget` source (or `msstore` to put back
a Store app). MixonTweaks never downloads executables, scripts or hosts lists from anywhere else.

## Data that stays on your PC

Everything MixonTweaks writes is kept in `%LOCALAPPDATA%\MixonTweaks` and is never uploaded:

- `backups\`: `original-state.json`, one backup per tweak, the journal, copies of the hosts file and
  the network configuration.
- `logs\`: one log per start. Your profile folder is written as `%USERPROFILE%` and your Windows
  user name as `<user>`.
- `config\`: settings and the protected-apps list.
- `exports\`: files you export yourself.

Exported backup archives contain registry values and settings of your PC. Share them only with
people you trust.

## Rights and safety rules

- The program asks for administrator rights at start (UAC), because almost every tweak changes
  machine-wide settings.
- Commands are started with an argument list, never by joining strings into one command line, and
  each has a time limit.
- PowerShell is started with `-NoProfile` and an encoded command; your profile scripts are not run.
- No activators, no licence changes, no cracks. Defender is never turned off while Tamper
  Protection is on.
- A System Restore point is created before every batch of changes (unless you turn this off in
  Settings).

## The repository

- `.gitignore` excludes build output, logs, backups, `.env` files, certificates and key files.
- Before every push the full git history is scanned for keys and tokens (AWS, GitHub, OpenAI,
  Slack, Discord webhooks, private keys, passwords and Windows user paths).

## Reporting a problem

Open an issue on GitHub. Please do not attach backups or logs without reading them first.
