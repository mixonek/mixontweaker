MixonTweaks
===========

Privacy, performance and debloat tool for Windows 10 and Windows 11.
Every change is backed up first and can be reverted.


REQUIREMENTS
------------
- Windows 10 22H2, or Windows 11 21H2 or newer (64-bit), Home or Pro,
  desktop or laptop.
- Administrator rights. Nothing else has to be installed: .NET is built in.


START
-----
1. Extract the whole MixonTweaks folder from the zip file.
2. Double-click MixonTweaks.exe and choose "Yes" in the User Account Control prompt.

Windows SmartScreen may warn about an unknown publisher the first time,
because the program is not code-signed. Choose "More info" > "Run anyway".


HOW TO USE
----------
- The pages on the left group the tweaks: Privacy, Services, Debloat,
  Performance, Latency & Timing, Laptop (only on laptops), Network & IP,
  UI & Explorer, Windows Update and Windows Features.
- The switch on a tweak card applies or reverts that tweak at once.
- The check box selects a tweak. "Apply selected" and "Revert selected" in the
  bottom bar handle many tweaks at once, with a progress bar and Cancel.
- "What it changes" on a card lists every registry value, service, task, app
  or feature the tweak touches, and how it is reverted.
- Every card shows a risk level for this PC (some power settings are riskier
  on laptops). High-risk tweaks ask for confirmation and list their changes
  before they are applied.
- Performance tweaks are rated Effective, Situational, Placebo or Harmful,
  with a note on what they really do. No preset uses harmful ones, and the
  performance presets use no placebo ones.
- "Preview only" in the bottom bar shows what would change without changing
  anything.
- The search box at the top searches every category. Filters for status,
  risk and recommended tweaks are above each list.
- Presets select ready-made sets: Safe / Recommended, Competitive (lowest
  latency), Laptop Balanced, Minimal, Laptop Battery, Max Privacy and
  Aggressive Debloat. "Restore original state" puts back every setting
  MixonTweaks changed. Selections can be exported and imported as JSON.
- Latency & Timing > "Run a game on the high-performance GPU" makes a game
  use the dedicated GPU on laptops with two GPUs.
- Tools: Cleanup (measured freed space), Repair (SFC, DISM, chkdsk, Windows
  Update reset and more), Startup apps, App Installer (winget, official source
  only), Legacy panels and System info.
- The live log opens with the log button in the title bar or Ctrl+L.


SAFETY
------
- Before MixonTweaks changes a setting for the first time, its value is
  recorded in backups\original-state.json, which is never overwritten.
  Revert restores exactly the previous value, including values that did not
  exist before; it never writes a guessed default.
- Presets > Undo and restore: revert the last batch, restore your original
  state, or reset the changed settings to Windows defaults.
- If a step fails or you press Cancel, the steps already done are rolled back.
  If the PC crashes during a batch, the next start offers to finish it or
  roll it back.
- A System Restore point is created before every batch of changes (can be
  turned off in Settings & About).
- Status is read from the system every time, so the cards show the real state
  even after changes made by Windows Update or other tools.
- MixonTweaks never activates Windows or changes licensing, never turns off
  Defender behind Tamper Protection, and installs programs only with winget
  from the official winget source.


FILES
-----
MixonTweaks keeps its data in %LOCALAPPDATA%\MixonTweaks, so backups stay
in place when you move the exe, rename it or start it from the zip file.
Backups from older builds (a MixonTweaksFiles folder next to the exe) are
copied in automatically the first time.

  logs\      one log file per start (mixontweaks_YYYY-MM-DD_HH-mm-ss.log),
             a new file every 5 MB, the newest 30 are kept; your user name
             is masked
  backups\   original-state.json (your system before the first change),
             one backup per applied tweak (JSON and .reg), the journal,
             network configuration and hosts file copies
  config\    settings.json and protected-apps.json
  exports\   exported presets, backups, system information and reports

Keep the backups folder: it is what Revert uses. Presets > Export backups
saves a copy you can import again after reinstalling Windows or the app.


REMOVE
------
Use Presets > Restore my original state if you want to undo all tweaks, then
delete the MixonTweaks folder and %LOCALAPPDATA%\MixonTweaks. Nothing is
installed elsewhere.


LICENSE
-------
MIT License, see LICENSE.txt. Made by Mixon.
