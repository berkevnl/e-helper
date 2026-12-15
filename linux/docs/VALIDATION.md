# Pre-merge validation — 2026-12-15

Baseline PR: https://github.com/berkevnl/e-helper/pull/2,
commit `198051023ad8f510e9b8acb1c0addf25992a7d47`.
These results were recorded locally before publication of the maintenance commit.
They do not represent a completed GitHub Actions run.

## Completed checks

- Release .NET 10 / Avalonia 12.2.1 solution build: 0 warnings, 0 errors.
- **70 .NET checks** passed. Existing hardware/mock/UI checks remain; regressions
  cover patched brightness without stale mode replay, serialized HAL operations,
  queued-brightness acknowledgment semantics, disposal, invalid/null configuration preservation, simulated-root GUI refusal,
  and closing during an asynchronous telemetry read without restarting its timer.
- **18 Python installation tests** passed in unprivileged temporary roots. They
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
- Arch `makepkg` completes for `e-helper-linux 0.1.0-5`, including its test phase.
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
- Driver 1.0.1 real-device installation, reboot, RGB/color/brightness/effects,
  performance plans, RPM and removal validation remains PENDING. The loaded
  module on the target has no 1.0.1 version marker. No new success was inferred
  from previous owner testing or mocked transactions.
