MixonTweaks
===========

Privacy, performance and debloat tool for Windows 10 and Windows 11.
Every change is backed up first and can be reverted.


REQUIREMENTS
------------
- Windows 10 22H2, or Windows 11 23H2 / 24H2 / 25H2 (64-bit).
- Administrator rights.
- Microsoft .NET 8 Desktop Runtime (x64). This is the small download of
  MixonTweaks, so the runtime is not built in. Get it free from Microsoft:
  https://dotnet.microsoft.com/download/dotnet/8.0 (".NET Desktop Runtime",
  Windows x64), or run in a terminal:
      winget install Microsoft.DotNet.DesktopRuntime.8
  If it is missing, Windows shows a message with the download link when
  MixonTweaks.exe starts.


START
-----
1. Extract the whole MixonTweaks folder from the zip file.
2. Double-click MixonTweaks.exe and choose "Yes" in the User Account Control prompt.

Windows SmartScreen may warn about an unknown publisher the first time,
because the program is not code-signed. Choose "More info" > "Run anyway".


HOW TO USE
----------
- The pages on the left group the tweaks: Privacy, Services, Debloat,
  Performance, Laptop (only when a battery is detected), Network & IP,
  UI & Explorer, Windows Update and Windows Features.
- The switch on a tweak card applies or reverts that tweak at once.
- The check box selects a tweak. "Apply selected" and "Revert selected" in the
  bottom bar handle many tweaks at once, with a progress bar and Cancel.
- "What it changes" on a card lists every registry value, service, task, app
  or feature the tweak touches, and how it is reverted.
- Every card shows a risk level. High-risk tweaks ask for confirmation and
  list their changes before they are applied.
- The search box at the top searches every category. Filters for status,
  risk and recommended tweaks are above each list.
- Presets select ready-made sets (Minimal, Standard, Gaming, Laptop Battery,
  Max Privacy, Aggressive Debloat) and "Revert Everything" undoes all tweaks
  applied by MixonTweaks. Selections can be exported and imported as JSON.
- Tools: Cleanup (measured freed space), Repair (SFC, DISM, chkdsk, Windows
  Update reset and more), Startup apps, App Installer (winget, official source
  only), Legacy panels and System info.
- The live log opens with the log button in the title bar or Ctrl+L.


SAFETY
------
- Before a tweak changes anything, the current state is saved. Revert
  restores exactly that state, including values that did not exist before.
- If a step fails or you press Cancel, the steps already done are rolled back.
- A System Restore point is created before the first change of each session
  (can be turned off in Settings & About).
- Status is read from the system every time, so the cards show the real state
  even after changes made by Windows Update or other tools.
- MixonTweaks never activates Windows or changes licensing, never turns off
  Defender behind Tamper Protection, and installs programs only with winget
  from the official winget source.


FILES
-----
MixonTweaks creates a folder named MixonTweaksFiles next to MixonTweaks.exe.
If that folder cannot be written (for example under Program Files), it uses
%LOCALAPPDATA%\MixonTweaks\MixonTweaksFiles instead and tells you so.

  Logs\      one log file per start (mixontweaks_YYYY-MM-DD_HH-mm-ss.log),
             the newest 30 are kept
  Backups\   original values of applied tweaks (JSON and .reg), network
             configuration and hosts file copies
  Config\    settings.json and protected-apps.json
  Exports\   exported presets, system information and power reports

Keep the Backups folder: it is what Revert uses.


REMOVE
------
Use Presets > Revert Everything if you want to undo all tweaks, then delete
the MixonTweaks folder. Nothing is installed elsewhere.


LICENSE
-------
MIT License, see LICENSE.txt. Made by Mixon.
