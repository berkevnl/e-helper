# E-Helper native Linux port

This additive GPL-3.0 port preserves berkevnl's Windows sources, assets, C# profile
models, enums, fan curve math and packet encoder. New desktop: Avalonia 12.2.1,
.NET 10. `E-Helper.slnx` remains the Windows solution; use `E-Helper.Linux.slnx`
for Linux. The application never uses Wine, PawnIO or raw EC access. The explicit installer builds and loads the separate reviewed kernel module.

## Install

From the repository root, run as your regular user:

```sh
bash linux/install.sh
```

The script builds/tests the app and CLI, builds the module against the running kernel, then requests sudo for DKMS registration, narrow hardware access and system installation. It installs the E-Helper desktop entry and original icon. No GUI runs as root. Existing differing unmanaged files or modified managed files stop installation rather than being overwritten. The root-owned UID policy grants the installing user access immediately; no logout is needed. Only the reviewed Excalibur LED controls and power-plan selector change ownership. The udev policy reapplies this after reboot. DKMS rebuilds the module for future kernels when matching headers are installed.

`bash linux/install.sh --check` only inspects prerequisites. `--build-only` builds and tests without installing packages, loading modules or changing system files. Kernel security policies are never disabled.

## Build and run

Run the following from `linux/`:

Install .NET 10 SDK, fontconfig, FreeType, libxkbcommon, Wayland and EGL/OpenGL.
NVIDIA's installed libnvidia-ml.so.1 is optional. The one-command Arch installer installs missing prerequisites; manual builds require these dependencies.

```sh
dotnet restore E-Helper.Linux.slnx
dotnet build E-Helper.Linux.slnx -c Release -m:1 -p:UseSharedCompilation=false --no-restore
dotnet run --project tests/EHelper.Tests -c Release --no-build
dotnet run --project src/EHelper.Cli -- status
dotnet run --project src/EHelper.Avalonia
```

On Hyprland with WAYLAND_DISPLAY set the app explicitly uses native Wayland.
`--x11` selects X11/XWayland for troubleshooting. Native Wayland requires EGL;
native Wayland startup and surface commits were smoke-tested on the target Hyprland session. Longer compositor/GPU stability testing is still needed. GUI refuses root. Close the window to exit.

Under Hyprland, E-Helper uses the already-installed `hyprctl` once at startup to
float and resize only its own window (matched by PID, title, then exact address).
This preserves the original compact layout when the compositor ignores size hints.
No Hyprland configuration, window rule, other window or workspace is changed.
Both the legacy dispatcher API and the 0.55+ Lua dispatcher API are handled;
this was tested on Hyprland 0.57.2. Other desktops use ordinary window sizing.

`--mock` explicitly selects labeled simulation; detection never silently falls
back to simulated data. `--no-nvml` avoids NVIDIA queries (NVML may wake a sleeping
discrete GPU). Default polling interval: 3 seconds. No hardware setting is applied
at startup, on exit or during automatic detection. Explicit mode selections send a driver request.

## CLI and Quickshell

`status` emits JSON; `watch` emits one JSON object per line every three seconds
until SIGINT. Sensors include original labels, units, and source paths. Missing
readings are omitted with diagnostics. A stopped fan remains real zero RPM.

```sh
e-helper-cli status
e-helper-cli --no-nvml watch
e-helper-cli profile gaming  # Excalibur driver; use status to list exact choices
e-helper-cli rgb 'platform:multicolor:kbd_backlight' 22D3EE
e-helper-cli brightness 'excalibur::kbd_backlight-left' 2
e-helper-cli mode 'excalibur::kbd_backlight-left' rainbow
e-helper-cli charge-limit BAT0 80
```

Use exact device names/profile choices from status. Quickshell can parse stdout
lines from watch as JSON. Exit codes: 0 read/accepted request, 1 failed request,
2 usage error. RGB success means kernel acceptance, not independent color readback.

## Compatibility

| Feature | Interface | Conditions |
| --- | --- | --- |
| CPU/system temperature | hwmon tempN_input; labeled thermal zones | Readable kernel sensor |
| NVIDIA temperature | Native NVML, each GPU | Installed driver, responsive GPU |
| Fan RPM | hwmon fanN_input | Driver must expose real sensors |
| Performance | ACPI platform_profile, or Excalibur hwmon pwm1 | Driver plans: high-power=1, gaming=2, text=3, low-power=4 |
| RGB | RGB multicolor LED multi_index/multi_intensity | Existing keyboard LED device |
| Excalibur RGB | Driver per-zone color | G770 CP221 / CP231 and G870 CQ141; automatically detected |
| Brightness | LED brightness/max_brightness | Includes Excalibur; cached state disclosed, mode recommit propagates errors where available |
| Animation modes | Driver mode / available_modes | Only reviewed, driver-advertised modes; includes per-zone static color |
| Battery/status/charge end | power_supply | End threshold only when exposed |
| Fan curves/manual control | Unavailable | No verified Linux ABI; pwm1 is NOT fan speed |
| GPU mux/EC battery control | Unavailable | No verified protocol |

**G770 CP231 is supported on the owner's report that RGB, brightness, fan RPM
and power plans work with the Excalibur Linux driver.** CP231 is no longer blocked
because it is absent from the driver's CP221 DMI entry. There is no extra RGB
opt-in. The old --enable-verified-rgb flag is accepted for launcher compatibility
but has no effect. Unknown model/BIOS combinations remain unavailable for custom
writes. Interfaces must actually exist, and the desktop user needs write access.

Driver power profiles retain their documented values, independently of Windows
PowerMode enums. On the original cards, Excalibur modes appear as Low power,
Gaming and High power; all four (including Text) are selectable in hardware details
or the CLI. The driver does not expose manual fan targets, so fan monitoring works
but manual curves remain unavailable. No pwm1 value is treated as fan duty.

The driver caches LED state. The app reports kernel acceptance, not independently
measured physical color/brightness. Brightness is broadcast once per keyboard;
when mode attributes are available, each zone's cached state is recommitted to
preserve per-zone colors and receive the mode_store firmware error result.

The main window is a direct layout port of upstream MainWindow.xaml: 435 px,
original four performance cards, CPU/GPU cards, RAM/storage bars, RGB controls
and footer. Settings, Extras and the HSV color picker also retain their upstream
layout. Inter (an upstream font preference) is bundled for consistent Linux text.
Theme/accent and TR/EN switching work. Unsupported controls stay in their original
positions and are disabled; missing readings show an em dash. CPU usage and RAM
come from procfs, storage usage from the root filesystem, model names from real
CPU/PCI/driver metadata. No example telemetry values are displayed.

Hardware details, battery management, all sensors and low-level control selection
are available through Settings → Hardware status → Show details. The verbose
Linux detection panel no longer replaces the original control-center layout.
Windows updater, application switching, idle detection, memory trimming, tray
flyout and fan control/editor remain unavailable. Shared profile/fan models are
preserved but never automatically executed on Linux.

Verify source layout parity with `python scripts/verify-ui-layout.py`. For actual
Skia render captures use `dotnet run --project tests/EHelper.Tests -c Release --no-build -- --capture=/absolute/output/directory`; mock captures are labeled,
while main-live.png reads the local machine without hardware writes.

## Permissions and XDG

Use a normal desktop user. Detection never opens attributes for writing. The
application never invokes sudo/pkexec, loads modules, or restarts services.

The installer includes an `e-helper` sysusers group and a narrow udev rule.
Only the Excalibur LED `color`, `mode`, `brightness` attributes and named
`excalibur_wmi` hwmon `pwm1` power-plan attribute receive write access.
The root-owned `/etc/e-helper/hardware-user` policy selects the installing UID;
ownership grants access immediately in the existing desktop session. The udev
helper reapplies it on device creation. Raw attributes, other PWM devices and EC
ports are never granted. To refresh an older installation without rebuilding:

```sh
sudo bash linux/scripts/refresh-access.sh
```

Run that command from the repository root, through sudo from your regular account.

These are installation instructions, not commands executed by E-Helper. Use the
same driver installation/loading procedure you already tested. The application
never installs, builds or loads a kernel module. Missing driver interfaces and
missing permissions are reported separately from unsupported hardware.

Preferences: $XDG_CONFIG_HOME/e-helper/linux.json, default ~/.config/e-helper/linux.json.
Poll interval, last UI color, accent, theme and language are stored. Hardware settings are never replayed at startup.
Data directory: $XDG_DATA_HOME/e-helper, default ~/.local/share/e-helper; presently
no runtime data is stored there. Relative XDG paths are ignored. Invalid config
is reported and not automatically overwritten. Windows config remains untouched.

## Arch package

Run `packaging/arch/source-archive.sh` from the root, then `makepkg` in packaging/arch.
Review the local archive: development PKGBUILD uses SKIP because no Linux release
has been published. Replace with a pinned checksum before distributing. Installation
is a separate user action. Desktop entry, original icon, GUI and CLI are included.

The automated test executable exercises mock sysfs without real hardware writes:
read-only startup, scaling/faults, zero RPM, malformed readings, permissions, write
errors/readback mismatch, CP231 support without opt-in, exact driver power-plan mappings and LED modes, multicolor channel ordering,
brightness/battery constraints, traversal rejection, packet/curve reuse, explicit
mock behavior and headless Avalonia window loading. Nonzero exit means failure.

## Current-kernel driver installer

The separate driver source and installer live under `drivers/`. The module was
compiled and its vermagic verified for normal Arch kernel 7.3.8-arch1-1.
From the repository root, use `bash linux/install.sh --check` for read-only
preflight and `bash linux/install.sh` for the complete installation.
The owner has installed the module and the application on the target machine;
real fan RPM and LED interface discovery were subsequently verified.
See [driver notes](../drivers/excalibur/README.e-helper.md) for scope and checks.

## Pre-merge maintenance (2026-12-15)

The active Linux workflow is `.github/workflows/linux.yml`; it is not a template.
It only touches the Linux solution, and compiles rather than loads the kernel
module. NuGet auditing covers direct and transitive dependencies; NU1900–NU1905
are errors. See VALIDATION.md for the actual completed audit and local test results.

Driver 1.0.1 adds exact G770/CP231 DMI matching, device-state and shared mailbox
locking, and sleepable/error-reporting LED brightness callbacks. Unknown DMI
matches are refused. Existing 1.0.0 sources are not overwritten and a running
older module is not automatically reloaded. Reboot after an upgrade to activate
the new kernel binary. Live tests of this maintenance binary are still pending.

Direct-install file deployment uses an allowlist and a checked SHA256 manifest;
symlinks, hardlinks, special files and modified installed files are rejected.
Run `bash linux/uninstall.sh` from the repository root to remove the GUI/CLI and
revoke access, retaining the driver and user preferences. `--remove-driver` also
removes the 1.0.1 DKMS component, but refuses while the module is loaded. Neither
path automatically unloads a module. Package-managed installs must use pacman;
the package removal hook revokes only reviewed sysfs permissions.

The pinned driver's MIT LICENSE, GPL-2.0-or-later SPDX and GPL v2 module
identifiers are retained. See DRIVER-LICENSE.md for evidence and questions for
the original author; the ambiguity has not been resolved by this port.
