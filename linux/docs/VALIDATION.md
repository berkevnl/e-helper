# Validation — 2026-12-14

## Automated and build checks

- Native .NET 10 / Avalonia 12.2.1 Release solution build and GUI/CLI publication.
- 58 automated checks, including mocked sysfs, headless UI, telemetry, error
  handling, exact Excalibur power-plan mapping, LED modes and read-only startup.
- Original layout comparison: MainWindow 321, Settings 53, Extras 34 and color
  picker 120 elements retain the upstream layout properties checked by the script.
- Shell syntax, udev rule and desktop-entry validation.
- Complete staged installation contains GUI, CLI, launchers, icon, desktop entry,
  driver sources, DKMS configuration and narrow hardware access policy.
- Excalibur module compiled for `7.3.8-arch1-1`; matching vermagic verified.
- NuGet vulnerability auditing could not reach its service during the last
  sandboxed restore (NU1900 warnings); this is not a completed dependency audit.

## Target hardware

- Casper Excalibur G770, BIOS CP231, i5-12450H, RTX 3050 Laptop.
- Native Wayland startup on Hyprland; compositor reported xwayland=false,
  floating=true and window size 435×637. Only the application's window was moved.
- The owner ran the privileged installation. The loaded driver's LED and
  `excalibur_wmi` hwmon interfaces are present; published CLI reads actual CPU
  temperatures, battery status and both fan RPM values without mock fallback.
- RGB, brightness, fan monitoring and power plans on CP231 are owner-confirmed.
  No automated live hardware write test was performed by the development agent.
- Manual fan targets and curves remain unavailable. No generic PWM mapping,
  raw EC access, firmware update or thermal protection change was performed.
- Immediate access refresh is part of the installer; only reviewed attributes
  receive the installing user's ownership and e-helper group write access.
  Permission helper syntax and scope were checked; its privileged execution
  must be verified in a real administrator terminal.

## Source and packaging scope

- Of the 74 inventoried upstream files, only README.md is intentionally changed
  to describe the experimental Linux port. Windows application sources match
  their recorded hashes. Linux sources and packaging stay under `linux/`.
- Build caches, bin/obj, published output, local package build trees, archives,
  compiled kernel artifacts, screenshots and machine telemetry are excluded.
- The post-migration Arch PKGBUILD completed a clean-source makepkg build,
  including its 58-check test phase. Package installation was not repeated.
  The package metadata retains both upstream driver license declarations.
- `linux/ci/linux.yml` is a workflow template, not an active GitHub Actions
  workflow: GitHub requires workflows under `.github/workflows/`. It stays in
  `linux/` to keep Linux-specific files contained as requested.
