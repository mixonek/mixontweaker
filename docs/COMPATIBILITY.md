# Compatibility

MixonTweaks runs on 64-bit Windows 10 22H2 and Windows 11 21H2 or newer, Home and Pro
(Enterprise and Education too), on desktops and laptops. It needs administrator rights
and nothing else: .NET is built into the exe.

## How a tweak decides whether it is offered

* **Windows version.** Every tweak and every single action has a minimum and maximum
  build. Actions that do not exist on the running build are skipped; a tweak with no
  usable action is shown as "Not available" with the reason.
* **Edition.** Group Policy settings that Windows Home ignores are marked "Pro and
  higher" and are not offered on Home. Nothing uses `gpedit.msc`: policies are written to
  the registry directly, which is what the Group Policy editor does as well.
* **Device type.** A laptop is recognised by its SMBIOS chassis type, with the battery as a
  fallback (so a desktop on a UPS is still a desktop). Some tweaks are desktop only (power
  plans, hibernation off, Bluetooth, touch keyboard and NFC services), some laptop only
  (battery settings), and some depend on Modern Standby (the classic High and Ultimate
  Performance plans are hidden there; the S3 sleep override only makes sense there).
* **What is installed.** Apps, services, scheduled tasks, Windows features and
  capabilities that are not present are shown as "Not available" instead of failing.
* **Language.** Nothing depends on the display language: detection reads the registry,
  the BCD store, ACLs, enum values and GUIDs, never translated command output.

A tweak applied before it stopped being offered on a device (for example a power plan
applied on a laptop by an older build) is still detected and can be reverted.

## Availability by device

The tables below are computed from the engine's rules by the test
`DocsTests.CompatibilityMarkdownIsUpToDate`; they change automatically with the catalog.
They show rules only; on a real PC a tweak can also be unavailable because the app,
service or feature it changes is not installed.

<!-- TWEAK-TABLE-START -->
| Device | Tweaks offered | Not offered |
|---|---|---|
| Win10 22H2 Home desktop | 397 | 65 |
| Win10 22H2 Pro laptop (S3 sleep) | 412 | 50 |
| Win11 21H2 Pro desktop | 413 | 49 |
| Win11 23H2 Home laptop (Modern Standby) | 428 | 34 |
| Win11 24H2 Pro desktop | 438 | 24 |

Tweaks that are not offered on every device (✔ offered, otherwise the reason shown in the app):

| Id | Win10 22H2 Home desktop | Win10 22H2 Pro laptop (S3 sleep) | Win11 21H2 Pro desktop | Win11 23H2 Home laptop (Modern Standby) | Win11 24H2 Pro desktop |
|---|---|---|---|---|---|
| `privacy.consumer-features-policy` | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions |
| `privacy.settings-365-ads-off` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `privacy.copilot-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `privacy.recall-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `privacy.click-to-do-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `privacy.ai-service-manual` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `privacy.paint-ai-off` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `privacy.notepad-ai-off` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `svc.semgr` | ✔ | Desktops only (not safe or not useful on laptops) | ✔ | Desktops only (not safe or not useful on laptops) | ✔ |
| `svc.inventory` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `svc.bluetooth` | ✔ | Desktops only (not safe or not useful on laptops) | ✔ | Desktops only (not safe or not useful on laptops) | ✔ |
| `svc.touch-keyboard` | ✔ | Desktops only (not safe or not useful on laptops) | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `debloat.app.widgets` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `debloat.teams-autostart-off` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `debloat.dev-home-autoinstall-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22631 or newer | ✔ | ✔ |
| `perf.plan-high` | ✔ | Desktops only (not safe or not useful on laptops) | ✔ | Desktops only (not safe or not useful on laptops) | ✔ |
| `perf.plan-ultimate` | ✔ | Desktops only (not safe or not useful on laptops) | ✔ | Desktops only (not safe or not useful on laptops) | ✔ |
| `perf.hibernation-off` | ✔ | Desktops only (not safe or not useful on laptops) | ✔ | Desktops only (not safe or not useful on laptops) | ✔ |
| `perf.background-apps-off` | ✔ | ✔ | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `lat.windowed-optimizations` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `lat.global-timer-resolution` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `lat.hvci-off` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `laptop.energy-saver-30` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.cpu-max-80-battery` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.boost-off-battery` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.display-off-3min-battery` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.sleep-10min-battery` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.critical-battery-hibernate` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.standby-network-off` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.adaptive-brightness-off` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.wifi-performance-battery` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.lid-nothing-ac` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.lid-hibernate-battery` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.power-button-shutdown` | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `laptop.battery-percentage` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | Laptops only (this PC is a desktop) |
| `laptop.s3-sleep` | Laptops only (this PC is a desktop) | Only for devices that sleep with Modern Standby (S0); this PC already uses classic sleep | Laptops only (this PC is a desktop) | ✔ | Laptops only (this PC is a desktop) |
| `ui.taskbar-left` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.taskbar-search-icon-label` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22631 or newer | ✔ | ✔ |
| `ui.taskbar-end-task` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22631 or newer | ✔ | ✔ |
| `ui.taskbar-small-icons` | ✔ | ✔ | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `ui.taskbar-people-hide` | ✔ | ✔ | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `ui.start-previous-layout` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `ui.start-webview-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `ui.start-more-pins` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.start-more-recommendations` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.start-hide-recommended` | Requires Windows 11 | Requires Windows 11 | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions |
| `ui.start-allapps-category` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `ui.start-allapps-grid` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `ui.start-allapps-list` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `ui.start-phone-link-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
| `ui.settings-home-hide` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22631 or newer | ✔ | ✔ |
| `ui.explorer-launch-downloads` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.explorer-launch-onedrive` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.explorer-hide-home` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.explorer-hide-gallery` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.explorer-hide-3d-objects` | ✔ | ✔ | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `ui.explorer-hide-music` | ✔ | ✔ | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `ui.explorer-add-all-folders` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.explorer-compact` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.classic-context-menu` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.desktop-spotlight-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.desktop-spotlight-hide-icon` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `ui.scrollbars-always` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.snap-layouts-off` | Requires Windows 11 | Requires Windows 11 | ✔ | ✔ | ✔ |
| `ui.lock-screen-off` | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions | Honored only by Enterprise and Education editions |
| `upd.mode-security` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `upd.mode-notify` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `upd.mode-disabled` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `upd.stay-on-windows-10` | Not supported by Windows Home | ✔ | Only for Windows 10 | Only for Windows 10 | Only for Windows 10 |
| `upd.no-auto-reboot` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `upd.asap-off` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 22621 or newer | ✔ | ✔ |
| `feat.hyperv` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `feat.sandbox` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `feat.containers` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `feat.nfs` | Not supported by Windows Home | ✔ | ✔ | Not supported by Windows Home | ✔ |
| `feat.recall-remove` | Requires Windows 11 | Requires Windows 11 | Requires Windows build 26100 or newer | Requires Windows build 26100 or newer | ✔ |
<!-- TWEAK-TABLE-END -->

## Not verified automatically

The engine and every tweak are tested against in-memory fakes of the registry, services,
tasks, apps, features, power plans and hosts file. The real Windows calls (registry, SCM,
Task Scheduler, DISM, powercfg, PowerShell, WMI) can only be checked on real machines; see
the manual test plan in [AUDIT.md](AUDIT.md).
