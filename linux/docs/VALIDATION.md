# Pre-merge validation — 2026-12-15

Baseline PR: https://github.com/berkevnl/e-helper/pull/2,
commit `198051023ad8f510e9b8acb1c0addf25992a7d47`.
These results were recorded locally before publication of the maintenance commit.
They do not represent a completed GitHub Actions run.

## Completed checks

- Release .NET 10 / Avalonia 12.2.1 solution build: 0 warnings, 0 errors.
- **108 .NET checks** passed. Existing hardware/mock/UI checks remain; regressions
  cover patched brightness without stale mode replay, serialized HAL operations,
  queued-brightness acknowledgment semantics, disposal, invalid/null configuration preservation, simulated-root GUI refusal,
  and closing during an asynchronous telemetry read without restarting its timer.
- **26 Python installation tests** passed in unprivileged temporary roots. They
  cover install/update/uninstall, unmanaged/modified file preservation, symlinks,
  hardlinks, special files, setuid modes, manifest injection, traversal, stale
  library cleanup, and legacy DKMS source preservation.
- **4 executable driver transaction checks** passed by compiling actual driver
  function bodies against pthread mutexes and mock WMI. Concurrent fan reads,
  RGB writes and plan operations, including a second driver instance, cannot
  interleave the query request/response. Malformed responses and firmware errors
  release locks/buffers. Partial brightness failure is returned by the tested callback to the kernel
  (standard LED sysfs may queue that callback); colors remain
  per-zone. Additional source assertions verify exact CP231 DMI matching,
  unknown-model refusal and blocking brightness callback registration.
- Original layout comparison passes for MainWindow (321 elements), Settings
  (53), Extras (34) and color picker (120).
- Kernel module 1.0.1 builds with `W=1` against installed `7.3.8-arch1-1` headers,
  without compiler warnings. Its vermagic matches and MODULE_VERSION is 1.0.1.
  No module was loaded, unloaded or replaced during this review.
- GUI and CLI publish successfully; staged deployment passes the restricted
  payload/target checker. Desktop entry, udev rules and shell syntax validate.
- Arch `makepkg` completes for `e-helper-linux 0.1.0-6`, including its test phase.
  Package contains root-owned launchers/access helper, DKMS 1.0.1 sources,
  removal hook, desktop entry, icon, original notices and license clarification.
  The package was not installed during this review. Managed assembly build-path
  metadata warnings are diagnostic references, not runtime dependencies.
- Workflow YAML parses. It has Linux-only path filters, read-only token
  permissions and `linux/` command defaults; no Windows workflow/source is changed.
  CI compiles but never loads the module. GitHub runner execution is pending
  approval to commit/push; local YAML validation is not a successful Actions run.

## NuGet audit

The original NU1900 was failure to reach the NuGet service inside the network
sandbox, not evidence of a vulnerability and not a completed audit.
A fresh, network-enabled restore completed without security warnings using:

```sh
dotnet restore linux/E-Helper.Linux.slnx --force --no-http-cache \
  -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=low
dotnet list linux/E-Helper.Linux.slnx package --vulnerable --include-transitive --format json
```

All **5 projects**, containing **29 unique resolved package/version pairs**, were
covered. The report lists **0 known vulnerable packages**, including transitive
packages. This is a dated database result, not a guarantee against unknown flaws.
Linux-specific MSBuild defaults keep auditing on for all packages; NU1900–NU1905
fail restore/build. No NoWarn entry, advisory suppression or NuGetAudit=false was
introduced. CI also runs the transitive audit. No dependency version was changed.

## Hardware evidence and limits

Previous target evidence: G770/CP231 with i5-12450H and RTX 3050 Laptop on
Hyprland/Wayland; original native Wayland startup and real temperatures/battery/
fan RPM were read. The owner reported RGB, brightness, RPM and plan support in
the upstream driver. That evidence supports the explicit CP231 quirk, retaining
existing packet values; it is not a physical test of the new 1.0.1 binary.

This review performed no privileged hardware operation, EC write, firmware
change, module activation, live RGB stress test, load/unload test or real-kernel
lockdep/KASAN test. Mock WMI concurrency checks cannot establish firmware-level
behavior or synchronize independent drivers/firmware outside this module.
Older active modules do not gain the fix until a reboot after installation;
userspace diagnostics disclose that and no live module reload is attempted.
Partial firmware updates cannot be made physically atomic or rolled back safely.
Standard LED brightness sysfs queues blocking callbacks, so its return is not a
synchronous firmware acknowledgment. The app explicitly reports queue acceptance
and never replays cached modes on the maintenance driver.

Unsupported manual fan targets/curves and absent charge-limit interfaces remain
unavailable. LED state is explicitly cached; hardware success/readback is not
fabricated. GUI root refusal is tested with an isolated native-library resolver,
not by elevating the test process.

## Installation/removal limits

System install/remove, the updated permission refresh and pacman hooks have been
syntax/scope checked; their privileged execution was not performed. Unprivileged
filesystem tests exercise the deployment/removal engine. Root-owned private
payload snapshots, path allowlists, symlink checks, owner/mode checks and managed
hashes limit deployment. Multi-step file deployment plus DKMS installation is not
a global atomic transaction: a DKMS failure is reported and may leave files for
inspection/retry. Missing/modified managed files are not silently overwritten.

Direct removal preserves user preferences and keeps the kernel driver by default.
Explicit DKMS removal refuses an active module, retains older 1.0.0 sources and
never force-unloads hardware. Package removals must use pacman; their hook revokes
only reviewed sysfs permissions and retains local UID configuration for inspection.
The local source PKGBUILD still uses SKIP for its unpublished, locally generated
archive; verify/pin a release archive checksum before publishing a binary release.

## Licensing and scope

Original MIT LICENSE and GPL-2.0-or-later SPDX/GPL v2 module declarations are
preserved. Their contradiction is unresolved; see [DRIVER-LICENSE.md](DRIVER-LICENSE.md)
for pinned source evidence and questions requiring the original author's answer.
No third-party relicensing or claim of legal clearance was made.

Windows implementation files are unchanged. Linux implementation remains under
`linux/`; `.github/workflows/linux.yml` is the required location exception. Build
caches, outputs, package trees, compiled modules, local logs/captures and machine
telemetry are excluded from the source changes. The review itself performed no
privileged hardware operations; publication is a separate, user-approved step.

## Maintainer follow-up — 2026-12-15

- Merged upstream main `1d883c69b01f959725e3f7ffc01a9cb9d81da95b`, including
  the upstream Windows workflow unchanged.
- Removed upstream UI layout comparison from installer, Linux CI and Arch
  package checks. The script remains a manual developer tool. Original Windows
  XAML paths no longer trigger Linux CI solely for visual layout comparisons.
- Added a regression asserting that the layout comparison is never an automatic
  installation/CI/package gate; installation regression count is now 18.
- Added the experimental Linux section and installer command to README_en.md.
- Opened upstream [license clarification issue #20](https://github.com/thekayrasari/excalibur/issues/20).
  Original declarations remain preserved; an issue is not a licensing resolution.
- At this checkpoint the loaded module had no 1.0.1 marker and device testing
  was pending. Subsequent installation/hot-reload results are recorded below;
  a cold-boot test, physical RGB/brightness/effects, plan changes and removal
  are not inferred from mocked tests or previous owner testing.

## Observed legacy upgrade failure

The owner attempted installation: app tests/publication and module compilation
passed, but deployment stopped before DKMS with `Existing modified/unmanaged file
preserved: /usr/lib/e-helper/grant-driver-access`. The manifest recorded the
original group-only helper (`b38914...`); a previous standalone permission refresh
had replaced it with the reviewed UID helper (`f38f68...`) without updating that
manifest. Driver 1.0.1 was therefore not installed by that attempt.

The deployer now accepts only those two exact reviewed historical hashes at the
single helper path, retaining all owner/mode/symlink checks. Unknown modifications
and identical legacy content at any other path still stop deployment. Three new
regression tests (including stale/missing manifest cases) pass; installer test
count is 21. The first attempt had not installed the new module; the subsequent successful
retry and hot reload are recorded below.

## Owner-executed 1.0.1 installation and hot reload

The owner retried the corrected installer from a normal terminal. Shared build,
70 .NET tests, GUI/CLI publication and module compilation completed. DKMS built
and installed excalibur-wmi/1.0.1 for 7.3.8-arch1-1, replacing the on-disk 1.0.0
module; scoped hardware permissions were refreshed. DKMS emitted a deprecated
CLEAN warning, not an installation failure. The owner then explicitly unloaded
and reloaded the module without rebooting; the final command printed 1.0.1.

Read-only follow-up independently confirmed:

- `/sys/module/excalibur/version` and installed `modinfo` version: **1.0.1**.
- Real G770 / CP231 detection (`isMock=false`).
- excalibur_wmi / cpu_fan = 3593 RPM; excalibur_wmi / gpu_fan = 3796 RPM. These are individual readings, not fixed targets.
- Current plan high-power; high-power/gaming/text/low-power choices detected.
- All four keyboard LED zones and eight advertised animation modes detected.

This verifies installation, hot loading, device detection and RPM reading.
It does NOT verify physical RGB/color, brightness, effect rendering, performance
plan changes, uninstallation, or reboot-time loading. Those tests remain pending
owner execution/visual confirmation. No hardware writes were issued by the
read-only follow-up, and cold-boot success is not claimed from a hot reload.

## Light-theme freeze report and follow-up

The owner reported a frozen GUI after pressing the sun/moon theme button.
The original behavior did not reproduce in six headless or six native Wayland
mock-backed toggles, so the report is not claimed to have a proven root cause.
Inspection did establish that the application variant remained forced to Dark
while only custom palette values changed, and every palette update replaced
shared resource brushes and invalidated their resource lookups.

The implementation now sets the actual Avalonia Light/Dark variant, preserves
mutable brush identities, and suppresses lighting-selection side effects during
preference updates. There are 89 passing .NET checks, including repeated theme
switches, actual variant changes, stable brush references, rendered frames and
zero hardware writes while mock RGB/profile controls are enabled. Release build
and GUI publication complete with zero warnings/errors. An explicit optional
`--native-theme-smoke` test-runner mode (not a production GUI option) opened a
Wayland window, enabled all simulated controls, switched Light/Dark six times
and exited successfully with zero simulated hardware requests. Temporary config
roots were used; user preferences and hardware were not changed by the tests.

The updated GUI is published under linux/out/gui for owner confirmation. The
owner-reported freeze still requires confirmation with their normal session and
real telemetry; successful mock/native regression runs do not prove that every
live-session cause has been eliminated. No new privileged install or module
operation was performed for the theme fix.

## dGPU utilization follow-up

The original GPU usage label was hard-coded to unavailable. Added the documented
NVML `nvmlDeviceGetUtilizationRates` query and its two-uint32 utilization ABI.
Temperature and utilization fail independently, missing optional entry points do
not disable the other metric, and each sample starts empty so failed reads cannot
reuse stale values. Zero is displayed only for a successful zero reading. The GPU
card uses temperature/utilization from the same NVML device and includes a source
tooltip. `--no-nvml` continues to disable both native GPU queries.

Release solution build and GUI/CLI publication passed with zero warnings/errors.
**108 .NET checks passed**, including the native struct ABI, valid/idle/invalid/
unsupported/lost GPU samples, missing entry points, lifecycle, UI percentage
updates, unavailable-value clearing and multi-GPU identity matching.

A read-only, network/filesystem-unrestricted CLI run on the actual RTX 3050 Laptop
reported `isMock=false`, 49 degrees C and 5% GPU utilization from NVML. These are
single live readings, not simulated or fixed display values. The ordinary sandbox
could not communicate with the NVIDIA device; that sandbox failure was not
reported as a real idle GPU or as a missing host driver. No GPU settings, kernel
module or firmware were changed. Updated runnable GUI: linux/out/gui/e-helper.
NVML API reference: https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html

## Setup consolidation

Consolidated the observed helper-hash migration, theme changes and native GPU
utilization work. Setup accepts the two exact historical helper versions at their
single managed path and still rejects arbitrary administrator modifications.
Removed the deprecated CLEAN directive from the maintained 1.0.1 DKMS config;
older retained DKMS source trees are not silently edited. Installed module version
is checked explicitly, not just vermagic.

Added explicit `--reload-driver` opt-in. Default installation never unloads a live
module; a matching active version is kept even when the flag is present. An older
active module is clearly described as pending activation, rather than falsely
claiming the newly installed version is loaded. Normal removal failure stops the
reload without force flags. No setup option reboots the machine automatically.

Publication now uses fresh out/build.* directories and an explicit staging source,
so setup never deploys stale out/gui content or truncates that running development
build while publishing. Build-only mode retains and prints the new output paths.

26 isolated installation tests cover legacy upgrade protection, activation choices,
argument validation, modern DKMS configuration and fresh-source staging. These
activation tests source only the pure decision function; they do not run modprobe,
sudo, package installation or hardware changes. Root execution of the newly added
setup paths has not been claimed from these isolated tests.

Final setup validation: the complete `bash linux/install.sh --build-only` path
completed successfully with 108 .NET checks, 26 installer checks and 4 executable
mock-WMI checks, module compilation and fresh GUI/CLI publication. The new staged
payload passed the isolated deployment checker. A clean-source makepkg build of
0.1.0-6 passed the same test suites and produced the package without installation.
No actual privileged activation/removal was executed to test the new opt-in flag.

## Owner-confirmed physical tests — 2026-12-15

After being explicitly asked whether RGB colors, keyboard brightness, lighting
effects, performance-plan changes and removal all worked, the G770/CP231 owner
confirmed that they did. These checks are now recorded as **owner-confirmed
passes**, rather than pending. Installation, active 1.0.1 hot loading and actual
fan RPM readings were already independently supported by terminal output and
read-only checks recorded above.

The earlier pending statements describe the state before this confirmation; this
section supersedes them for the listed physical/control/removal tests. Activation
was performed by unloading/reloading the module without a reboot. A cold-boot/
reboot-time loading test is still not claimed. This evidence applies to this
G770/CP231 device and does not establish compatibility with other hardware.
