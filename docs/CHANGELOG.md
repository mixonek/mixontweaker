# Changelog

Changes are listed newest first. The numbers in brackets refer to the problems in
[AUDIT.md](AUDIT.md).

## Overhaul: reliable undo, laptop-safe presets, Latency & Timing

### Bugs fixed

**Undo and restore**

- **Revert did nothing after the exe was moved or started from the zip** [1]. Backups were kept in
  `MixonTweaksFiles` next to the exe; Windows extracts a zip to a new temp folder every time, so the
  backups were lost. Backups, logs and settings now live in `%LOCALAPPDATA%\MixonTweaks`. Old
  `MixonTweaksFiles` folders next to the exe are copied in on first start.
- **Revert wrote a guessed "Windows default"** instead of the value the PC really had [4]. Before
  MixonTweaks changes a setting for the first time, the value (or the fact that it did not exist) is
  now recorded in `backups\original-state.json`, which is never overwritten. Revert puts back exactly
  that value. If nothing was recorded it changes nothing and says so.
- **An interrupted batch was forgotten** [5]. Every batch is now written to a journal first. After a
  crash or power loss the next start offers to finish the batch or roll it back.
- **Tweaks applied before a device rule existed could not be reverted.** A tweak that is no longer
  offered on a device (for example the High Performance plan on a laptop) is still shown and can be
  reverted when a backup of it exists.
- **The restore point was created only once per session** [12]. One is now created before every
  batch.
- **Detection of the hosts block wrote a file** [15]. Reading state no longer changes anything, so
  Preview only and the original-state snapshot are side-effect free.

**Gaming performance and laptops**

- **The Gaming preset lowered FPS on laptops** [2]. It switched laptops to the High Performance
  plan, turned off power throttling and turned off hibernation. On a laptop the CPU and GPU share
  one power and heat budget, so a CPU held at full clock leaves the GPU less, and the OEM
  performance modes and the Windows 11 power-mode slider were overridden. The preset is replaced by
  **Safe / Recommended**, **Competitive (lowest latency)** and **Laptop Balanced**. None of them
  touch the power plan on laptops.
- **The Gaming preset failed with errors on Modern Standby laptops** [3]. Windows hides the classic
  High and Ultimate Performance plans there, so creating them failed. The plan tweaks are no longer
  offered on laptops or on PCs that use Modern Standby.
- **Placebo tweaks were in the gaming preset** [6]. "Foreground app priority" (Win32PrioritySeparation
  0x26) was described as "longer, fixed time slices"; 0x26 actually means short, variable slices with
  a 3:1 foreground boost, which is what Windows client editions already do with the default value 2.
  The description is corrected. It and the other placebo settings from gaming guides (Nagle off,
  network throttling index, fullscreen optimizations off, MMCSS Games task, power throttling off)
  are rated Placebo and are in no preset. Disabling services is rated Placebo for performance too:
  a stopped service frees a few MB of RAM and does not change FPS.
- **Laptop-critical services could be disabled on laptops** [7]. Disabling Bluetooth, the touch
  keyboard or the NFC/payments service is no longer offered on laptops. A test makes sure that no
  tweak can disable the services a laptop needs for Wi-Fi, Bluetooth, sensors, touch, pen,
  Windows Hello or brightness.
- **OEM apps that control fans, performance modes, charge limits and Fn keys were Low risk** [8]
  (OMEN Gaming Hub, HP Power Manager, Lenovo Vantage, MyASUS, MSI Center and others). They are now
  High risk and are not selected by the OEM quick selection.
- **The Xbox app could be removed as a Low-risk item** [9], which breaks Game Pass PC games. It is
  now Medium risk with a warning. Gaming Services and the Xbox Game UI are protected and never
  removed.
- **A desktop with a UPS was treated as a laptop.** Laptops are now recognised by their chassis type;
  the battery is used only when the chassis type is unknown.
- **Classic S3 sleep was offered on PCs without Modern Standby** [23], where it does nothing. It is
  now offered only on Modern Standby laptops, rated High risk, with a warning that sleep disappears
  if the firmware has no S3.

**Reliability**

- **Boot menu and Store search detection read translated command output** [13, 14]. They parsed the
  text of `bcdedit` and `icacls`, which is localized. Both now read the registry or the ACL directly,
  so detection works on every Windows display language.
- **Commands were built by joining strings** [16]. All 43 places now pass an argument list. Every
  command has a time limit, so a hung tool cannot freeze a batch.
- **Logs contained the Windows user name** [17]. The profile path and user name are masked.
- **The detection cancellation token was replaced without being disposed** [21].
- **The close-while-busy handler used `async void`** [25]. It now waits for the roll back with a
  timer.

### New

- **Latency & Timing page**: optimizations for windowed games, VRR optimizations, fullscreen
  optimizations, MMCSS system responsiveness and the MMCSS Games task, global timer resolution
  requests, and Memory Integrity (HVCI) with an anti-cheat warning, each with an honest rating. Tweaks
  from other pages that affect input or frame latency (mouse acceleration, Game Mode, hardware
  GPU scheduling, Game DVR) are listed there too.
- **Run a game on the high-performance GPU**: pins a game to the dedicated GPU on laptops with two
  GPUs (the Windows per-app graphics preference); list and remove pinned games.
- **Effect ratings**: every performance tweak is rated Effective, Situational, Placebo or Harmful,
  with a note on what it really does. Harmful tweaks are High risk, need confirmation and are never in
  a preset.
- **Risk per device**: a tweak can have a higher risk on laptops; the card shows the risk for this
  PC. On laptops the mouse acceleration card explains that Precision touchpads keep their own
  settings; no tweak changes touchpad settings.
- **DirectX settings are edited entry by entry**: the Latency tweaks change only their own entry in
  `DirectXUserGlobalSettings` and keep the others (such as Auto HDR).
- **Presets**: Safe / Recommended and Laptop Balanced contain only Effective, Low-risk, reversible
  tweaks. Competitive adds Situational latency tweaks that are not High risk on this device.
  Restore original state reverts everything.
- **Undo and restore** on the Presets page: revert the last batch, restore the original state, and a
  separate reset of the changed settings to Windows defaults.
- **Preview only** in the bottom bar shows what Apply or Revert would change.
- **Verify after apply**: every setting is read back; settings overridden by policy, a driver or OEM
  software are reported.
- **Export and import of backups**, with a format version [18].
- **Compatibility table** in [COMPATIBILITY.md](COMPATIBILITY.md) for Windows 10 and 11, Home and Pro,
  desktops and laptops.

### Removed

- **The light (runtime-dependent) build** [22]. There is one download, `MixonTweaks.zip`, with the
  self-contained exe.
- **The Gaming preset**, replaced by the presets above.

### Build

- The recommended .NET analyzers run with warnings as errors [24]; the release build has no
  warnings.
- 133 unit tests run on fakes: registry, services, scheduled tasks, apps, power plans, commands, the
  restore system, presets on five device profiles, and a round trip of every tweak on every profile.
