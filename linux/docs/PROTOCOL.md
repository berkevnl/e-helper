# Pre-merge driver maintenance — 2026-12-15

The historical review below describes the initial snapshot. Current downstream
1.0.1 adds exact CP231 DMI matching, rejects unknown matches, serializes hwmon,
LED state and WMI mailbox transactions, and uses blocking brightness callbacks.
No command IDs, packet layout, RGB modes or plan values were added or changed.
State lock precedes the shared mailbox lock; query request/response remains
indivisible even across driver instances. Firmware errors are propagated; LED
cache is never a physical readback. Standard brightness sysfs may queue the blocking callback; userspace reports
queue acceptance, not synchronous firmware success. Patched-driver brightness does not replay
cached animation modes from userspace. The legacy fallback remains available
for an already-loaded old module and warns that the kernel fix is not active.

Original notices and the upstream LICENSE file are preserved. Source and license
ambiguity details: [DRIVER-LICENSE.md](DRIVER-LICENSE.md). The local source now
differs from the pinned upstream snapshot; the old hash denotes that snapshot.

# Current CP231 support

The G770 owner confirms successful use of all four driver features on CP231:
RGB, brightness, fan monitoring and power plans. The initial conservative CP231
lock has therefore been removed. This is owner-confirmed hardware compatibility,
not a claim that the application has independently performed writes in this session.
The historical source review below remains relevant to packet layout and limitations.

Current userspace integration uses per-zone color/mode/brightness, advertised LED
modes, fanN_input, and the named excalibur_wmi pwm1 power-plan ABI. The four driver
plans are exposed directly as high-power=1, gaming=2, text=3, low-power=4. Windows
power-mode enums are not reused. Standard platform_profile takes precedence when
available. No generic PWM fan-control interface is inferred.

Brightness requests are enabled. The old driver callback's cached acknowledgment
is disclosed; unchanged cached per-zone state is recommitted through mode_store
when available, restoring per-zone colors and propagating firmware commit errors.
The app never calls raw WMI, writes EC registers, or loads the kernel module.
Narrow e-helper group permissions are supplied separately as an administrator-
installed udev policy. Only explicit UI/CLI actions send hardware writes.

# Initial architecture and protocol review

Reviewed: [E-Helper main](https://github.com/berkevnl/e-helper), snapshot fetched
2026-12-14 (original file SHA256 inventory: upstream-files.json), and
[excalibur](https://github.com/thekayrasari/excalibur) revision
`ec785aecc0c191c03e580b369542209517a432e2`. The initial review preceded vendoring; the reviewed driver is now retained separately under `linux/drivers/excalibur` and loaded only by the explicit installer.
E-Helper LICENSE is GPL v3. Driver root LICENSE is MIT (2025 Kayra Sarı), but
excalibur.c declares GPL-2.0-or-later, Copyright 2024 Kayra Sari, MODULE_LICENSE
GPL v2. Treat C source according to its explicit GPL notice; resolve metadata
inconsistency with the author before distributing a driver. Original notices
and assets are retained. New port code follows the upstream GPL license.

## Windows dependencies and port decisions

Upstream is net8.0-windows WPF plus Windows Forms tray, System.Management,
PawnIO EC access and nvml.dll. App owns monitor, fan controller, watcher, tray;
MainWindow applies settings. The Linux entry point never replays these side effects.
UI helpers depend on WPF styles, geometry, dialogs and dispatcher. All source areas,
project metadata, scripts, docs and assets were inventoried before adding the port.

| Dependency | Linux equivalent/decision |
| --- | --- |
| WPF, Forms, System.Drawing | Avalonia XAML, original assets/palette, native Wayland |
| Registry / Win32_ComputerSystem / BaseBoard | DMI sysfs; unknown remains unknown |
| RW_GMWMI / BufferBytes | Kernel class ABI only; no userspace WMI invocation |
| PawnIO, LPC ports 62/66 | Unavailable, no raw-access substitute |
| MSAcpi_ThermalZoneTemperature | hwmon and labeled thermal zones |
| nvml.dll | Native libnvidia-ml.so.1; no estimated RPM |
| powercfg | ACPI platform_profile, no Windows enum mapping |
| GlobalMemoryStatusEx, GetSystemTimes | Resource panel deferred; procfs is future path |
| user32 foreground and idle APIs | Deferred; requires compositor/idle integration |
| Task Scheduler / Run registry | Desktop entry, user-managed optional autostart |
| LocalApplicationData | Separate XDG Linux preferences |
| EXE updater / working-set trimming | Distribution updates, no Windows memory APIs |

Shared project source-links original platform-independent Core models (excluding
Windows HardwareDetector), AppSettings and SMI packet encoder. The original
Windows app remains untouched. A read-only Windows provider adapter accepts an
already-owned provider, avoiding its side-effectful constructor. Windows Avalonia
control parity is not claimed. Linux GUI/CLI share IHardwareBackend snapshots and
explicit operation results; ISysfs is injected for tests. No Windows package is
referenced by the Linux solution. Fan curves are reused as data/math only.

## Packet comparison

ExcaliburSmi.cs and driver excalibur_wmi_args agree on 32-byte layout: two u16,
seven u32. Read FA00, write FB00; LED 0100, hardware info 0200, power 0300.
Driver binds GUID 644C5791-B7B0-4123-A90B-E93876E0DAAD; E-Helper names Windows
root\\wmi:RW_GMWMI rather than proving a GUID. Target ACPI inspection is still
needed to link these definitively.

Both LED words pack mode bits 31:28, brightness 27:24, RGB 23:0. Static=1,
brightness 0–2 agree. Upstream triple-zone method explicitly maps physical left
5, center 4, right 3, agreeing with driver (enum names alone are reversed).
Driver exposes corners 7 as well. Port never writes raw or unknown WMI commands.

Driver LED class: excalibur::kbd_backlight-{left,middle,right,corners}; color is
write-only RRGGBB, mode and brightness are cached, available_modes lists names.
Color store propagates WMI errors but changes cached color before commit. Its
brightness callbacks discard WMI return values, so current userspace discloses cached acceptance and uses mode_store recommits
when available to propagate firmware errors. Probe caches zero brightness; color-only
writes may leave lights off. Animation names now follow the reviewed driver available_modes ABI, not the
Windows enum labels. CP231 usability is confirmed by the owner's hardware test.

Fan values: out.a4/out.a5 low 16 bits; old driver quirks swap bytes, newer ones
do not. G770 CP221 is a new-generation quirk; CP231 is absent. Driver hwmon
excalibur_wmi exposes fan1/fan2, no temperature channels. Its pwm1 means power
plan 1–4, NOT fan speed. Upstream uses Turbo=0/Balanced=1/Silent=2 for power;
these conflict. The current adapter exposes the driver's four named values directly rather than guessing a Windows mapping. Driver fan query paths lack the mutex
used by LED writes; concurrent kernel queries merit upstream review.

Upstream fans use EC targets 2C/2D, applied 2E/2F, FF auto through PawnIO. These
are not a verified Linux ABI. Upstream says WMI 0206 override had no observed
G770 effect. No EC register, devmem/debugfs EC, battery command or mux fallback
is justified. Firmware automatic fan control remains in charge.

## CP231 validation path

1. On target run e-helper-cli --no-nvml status; inspect identity, sensors, keyboard
   devices and platform profile choices. Enable NVML separately to verify GPU
   temperature/power-state behavior.
2. Inspect already-present WMI GUID devices and ACPI tables offline, without
   invoking methods, to link RW_GMWMI and the driver's packet layout.
3. For upstream completeness, document CP231 in the DMI quirks and review
   error propagation/locking with the driver maintainer. These are not application
   enablement prerequisites after the owner's successful test. LED registration may invoke brightness callbacks; module loading
   is not guaranteed read-only and is not performed by this app.
4. Only after explicit approval test a separately reviewed driver. Never bypass
   DMI checks or automatically load the current module.
5. Validate fan decoding, physical LED zones, brightness/error reporting on target
   before claiming independent laboratory validation; the CP231 allowlist now uses the owner's successful hardware report. No BIOS or firmware change is needed.

References: [hwmon](https://docs.kernel.org/hwmon/sysfs-interface.html),
[multicolor LEDs](https://docs.kernel.org/leds/leds-class-multicolor.html),
[platform profile](https://docs.kernel.org/userspace-api/sysfs-platform_profile.html),
[power supply](https://docs.kernel.org/power/power_supply_class.html),
[Avalonia Linux / native Wayland](https://docs.avaloniaui.net/docs/platform-specific-guides/linux).

## Observed target, 2026-12-14

Read-only DMI confirms EXCALIBUR G770 / CP231. WMI GUID above is present,
object_id AA, setable=1, instance_count=1 (metadata only; no WMI call).
Seven hwmon devices: ADP1, acpitz, BAT0, two nvme, coretemp, iwlwifi_1.
Real CPU/storage/ACPI/Wi-Fi temperatures and BAT0 capacity/status are readable.
No fan input, keyboard LED device, ACPI platform_profile or battery charge
threshold was found. NVML initialization returned 9; GPU temperature unavailable.
Native Wayland startup outside sandbox isolation created an xdg_surface and
committed EGL buffers in the actual Hyprland session. Test was terminated after
10 seconds; it sent no hardware writes. Machine-specific telemetry snapshots are local build artifacts and are not included in the source changes.

## Original frontend layout port

The Avalonia main window now carries the original WPF element hierarchy rather
than a replacement dashboard. `scripts/verify-ui-layout.py` compares all 321 main
layout elements, plus the 53 Settings, 34 Extras and 120 color-picker elements,
including dimensions, margins, grid placement and font sizes. WPF templates and
triggers were translated to Avalonia control themes and pseudo-classes. Original
vector geometry, palette, localization, theme/HSV helpers are reused. Inter, an
upstream font preference, is bundled with its license. Unsupported actions remain
in their original positions but disabled. Verbose Linux controls are auxiliary.

A Hyprland-only placement adapter changes the current process's own mapped
window to floating and its measured content size. The compositor had tiled it at
945×1032 despite fixed-size hints; the adapter was verified at 435×637, floating,
with xwayland=false. It writes no compositor config and changes no other window.
It uses `ProcessStartInfo.ArgumentList`, no shell; the selected address is validated
as hexadecimal before dispatch. The current Lua API and legacy API are version
selected. References: [current hyprctl](https://wiki.hypr.land/0.57.0/configuring/core/advanced-configuration/using-hyprctl/)
and [dispatchers](https://wiki.hypr.land/0.57.0/configuring/core/dispatchers/).
