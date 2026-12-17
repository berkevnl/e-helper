<p align="center">
  <img src="docs/hero.jpg" alt="E-Helper — control panel and settings window for Casper Excalibur" width="100%">
</p>

<p align="center">
  <b>A lightweight, open-source control center for Casper Excalibur.</b>
</p>

<p align="center">
  <a href="https://github.com/berkevnl/E-Helper/releases/latest"><img src="https://img.shields.io/badge/Download-Windows_10_|_11-74E83A?style=for-the-badge&labelColor=1f2328" alt="Download the latest release" height="36"></a>
  &nbsp;
  <a href="https://www.instagram.com/ehelper.official/"><img src="https://img.shields.io/badge/Instagram-@ehelper.official-C13584?style=for-the-badge&logo=instagram&logoColor=E4405F&labelColor=1f2328" alt="Instagram: @ehelper.official" height="36"></a>
</p>

<p align="center">
  <a href="https://github.com/berkevnl/E-Helper/releases/latest"><img src="https://img.shields.io/github/v/release/berkevnl/E-Helper?style=flat-square&labelColor=1f2328&color=3f9d2f&label=release" alt="Latest release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-3f9d2f?style=flat-square&labelColor=1f2328" alt="GPL-3.0"></a>
</p>

<p align="center">
  <a href="README.md">Türkçe</a> ·
  <a href="#installation">Installation</a> ·
  <a href="#features">Features</a> ·
  <a href="#compatibility">Compatibility</a> ·
  <a href="#building-from-source">Build</a>
</p>

---

## Experimental Linux support

An **experimental native Linux port** is available under `linux/`, using .NET and Avalonia. The development target is the Casper Excalibur G770 / CP231 on Arch-based Linux with Hyprland/Wayland; compatibility with other models is not guaranteed.

From the repository root, run as your regular user:

```bash
bash linux/install.sh
```

The script builds the application and the separate Excalibur WMI kernel module, then installs DKMS support, scoped hardware permissions, the icon and desktop entry. It requests sudo only for system changes; the GUI never runs as root. Hardware access is granted in the existing session. Activating an updated kernel module may require a reboot. Linux does not yet provide every Windows feature. Build telemetry is disabled in the Linux installer, CI and packaging; dependencies are pinned with lock files.

See the **[Linux installation and usage guide](linux/README.md)** for support, limitations, driver attribution and licensing notes. The general description and installation instructions below refer to the original Windows version.

Linux installation/removal preflight rejects symlink and hardlink targets and preserves modified files.

Where supported, GPU usage is the mean of NVIDIA samples between refreshes, retaining short bursts and displaying values below 1%.

## Overview

**E-Helper** is a small, fast and privacy-respecting alternative to the vendor *Excalibur Control Center*. It talks directly to the laptop's Embedded Controller (EC) through ACPI WMI and reads NVIDIA GPU data through NVML.

- **Lives in the system tray:** one click opens a compact control panel.
- **Nothing to install:** a single portable exe; no separate .NET runtime is needed.
- **No background services and no telemetry:** nothing leaves your PC unless you press **Send data** in Settings, and even then you review and submit the GitHub issue yourself.

Inspired by [G-Helper](https://github.com/seerge/g-helper).

## Why E-Helper?

| | Vendor Control Center | E-Helper |
| :--- | :--- | :--- |
| **Memory use** | Several hundred MB | ~5–10 MB in tray · ~30–50 MB with panel open |
| **Background services** | Multiple resident services | None |
| **Telemetry / analytics** | Enabled | None; optional report that you submit yourself |
| **Installation** | Installer and drivers | Single portable executable |
| **Panel open time** | Seconds | Instant |
| **Settings after reboot** | May reset | Re-applied automatically after logon |
| **Updates** | Manual download | One-click in-app update |

## 📦 Installation

1. Download `E-Helper-vX.Y.Z-win-x64.zip` from the **[latest release](https://github.com/berkevnl/E-Helper/releases/latest)**.
2. Extract it to a permanent folder, for example `C:\Tools\E-Helper`. Keep the `pawnio` folder next to `E-Helper.exe`.
3. Install **[PawnIO](https://pawnio.eu/)** (provides `PawnIOLib.dll`). It is required for EC fan control. Without it E-Helper still runs, but fan control stays disabled.
4. Run `E-Helper.exe` **as administrator**.
5. E-Helper appears in the system tray next to the clock. Click the icon to open the panel.
6. Optionally enable **Start with Windows** in **Settings**.

Settings are stored in `%LOCALAPPDATA%\E-Helper\config.json`.

> [!TIP]
> The release also contains the uncompressed `E-Helper.exe` (~155 MB). The ZIP package (~63 MB) contains the same self-contained application plus the `pawnio` module folder, and downloads faster. Use the ZIP if you want EC fan control; the standalone exe does not include the `pawnio` folder.

## Features

### Power modes
- **Silent**, **Balanced** and **Turbo** modes are written directly to the EC.
- Each mode has a built-in fan curve. Both fans follow the hotter of the CPU and GPU, so they speed up together.
- Custom fan modes: the **Custom** card opens a curve editor (temperature to fan percent, separately for CPU and GPU). Custom modes can be reused by profiles.
- The Windows power plan is independent of the performance mode. Set it in **Extras** or per profile.

### Extras
- Windows power plan: Power saver, Balanced or High performance. The window shows the plan that is active right now.
- Ready profiles: add, edit or remove application profiles.

### Live telemetry
- CPU and GPU temperature, fan speed (RPM) and usage.
- NVIDIA GPU temperature is read from the driver via **NVML**, which is more accurate than the EC sensor.
- RAM and system drive (C:) usage.
- The tray icon tooltip shows CPU/GPU temperature and fan speed without opening the panel.

### RGB keyboard lighting
| Mode | Description |
| :--- | :--- |
| **Static** | One color across the whole keyboard |
| **Breathing** | Hardware breathing effect |
| **Dynamic** | Hardware color cycle |
| **Spectrum** | Smooth, synchronized full-spectrum cycle |
| **Rainbow** | Rainbow wave flowing left to right |
| **3-Zone** | Independent color for the left, center and right zones |

- Brightness: **Off / 50% / 100%**.
- Animation speed for Spectrum and Rainbow: **Slow / Medium / Fast**.
- Color picker with HSV canvas, HEX input and quick swatches; the keyboard previews the color live.
- **Sleep timer:** turns the backlight off after 15 s, 30 s, 45 s, 60 s or 5 min of inactivity. Keyboard, mouse or touchpad input restores it with your last settings.

### Application profiles
- Bind a power mode (or a custom fan mode), a Windows power plan and a lighting setup to any game or application (`.exe`).
- The profile is applied while the application is running; your own settings are restored when it closes.
- Pick the application from the list of running processes, or browse for its executable.

### Interface
- Dark and light themes, plus 8 accent colors.
- Turkish and English, switchable instantly without a restart.
- Optional start with Windows through Task Scheduler (no UAC prompt at logon).
- Automatic update check on startup; one click downloads, replaces and restarts the app.

## Compatibility

E-Helper targets **Casper Excalibur** laptops that use the Quanta ACPI/WMI EC interface.

| Status | Models |
| :--- | :--- |
| ✅ **Verified on hardware** | G770 · G850 · G860 · G870 · G911 |
| 🟡 **Expected to work** (same EC interface) | G780 · G900 · G920 |

> [!NOTE]
> On unsupported machines E-Helper starts in **simulation mode** and does not send any commands to the hardware.

**Requirements**
- Windows 10 or 11 (64-bit).
- Administrator rights. Windows requires them for ACPI WMI access.
- An NVIDIA GPU is optional; it is only used for GPU temperature and usage readings.

## How it works

```
┌──────────────────────────────────────────────────────────────┐
│                 E-Helper  (WPF · .NET 8)                     │
│   Tray flyout · Settings · Profile watcher · Auto-updater    │
└───────────────┬───────────────────────────────┬──────────────┘
                │ ACPI WMI (root\WMI)           │ NVML
                ▼                               ▼
     ┌──────────────────────┐        ┌──────────────────────┐
     │  Casper / Quanta EC  │        │  NVIDIA GPU driver   │
     │  power · fans · RGB  │        │  temp · fan · usage  │
     └──────────────────────┘        └──────────────────────┘
```

- **EC bridge:** commands are sent as `SMI_STRUCT_S` packets through the `RW_GMWMI` WMI class.
  - `0xFA00` read · `0xFB00` write
  - Sub-functions: `0x0100` LED · `0x0200` CPU/GPU telemetry · `0x0205` fan speed · `0x0206` fan override · `0x0300` power mode
- **NVML:** `nvml.dll` is loaded at runtime. If no NVIDIA driver is present, GPU readings are skipped.
- **Startup:** a scheduled task with `HighestAvailable` run level starts E-Helper at logon. Saved settings are re-applied shortly afterwards, because the EC can reset its state during boot.
- **Memory:** the working set is trimmed when the panel is hidden, keeping the tray footprint small.
- **Privacy:** the only automatic network request is the update check against the GitHub Releases API. **Send data** only saves a report under `%LOCALAPPDATA%\E-Helper\diagnostics\` and opens a pre-filled GitHub issue page in your browser; it never uploads anything by itself. The report contains no user name, PC name or file paths.
- **Diagnostics log:** feature successes and failures, and key events, are kept in a local file capped at 256 KB.

## Building from source

**Prerequisites:** Windows 10/11 x64 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer.

```powershell
git clone https://github.com/berkevnl/E-Helper.git
cd E-Helper

# Release build
dotnet build src/EHelper/EHelper.csproj -c Release

# Self-contained single-file build + release ZIP (output: publish-standalone\)
powershell -ExecutionPolicy Bypass -File scripts/build-and-sign.ps1 -SkipSign
```

The application version is defined once, in `src/EHelper/EHelper.csproj`.

### Project structure

```
src/EHelper/
├── Core/          Domain types: power/LED enums, FanCurve, IHardwareProvider, AppProfile, hardware detection
├── Hardware/
│   ├── Casper/      EC bridge over ACPI WMI, SMI packet layout
│   ├── Common/      NVIDIA NVML interop
│   └── Simulation/  Mock provider used on unsupported machines
├── Services/      Telemetry polling, profile watcher, keyboard idle timer, updater,
│                  startup task, localization, memory trimming
├── Config/        Settings model and config.json persistence
├── UI/            Settings, profile editor, color picker, tray icon, theme helpers
├── MainWindow.*   Tray flyout panel
└── App.*          Startup, single-instance handling, service wiring
scripts/build-and-sign.ps1   Builds standalone and framework-dependent binaries and the release ZIP
```

## Contributing

Bug reports and pull requests are welcome. When reporting a hardware issue, please include your exact Excalibur model and BIOS version.

## Acknowledgments

Inspired by **[G-Helper](https://github.com/seerge/g-helper)** by [Seerge](https://github.com/seerge).

## License & disclaimer

Released under the **[GNU GPL v3.0](LICENSE)**, provided without any warranty.

E-Helper is an independent community project. It is not affiliated with or endorsed by Casper Bilgisayar Sistemleri A.Ş. *Casper*, *Excalibur*, *Windows* and *NVIDIA* are trademarks of their respective owners and are used only to describe compatibility.

<p align="center">
  <a href="https://hub.xerj.org/contributors/berkevnl"><img src="https://hub.xerj.org/contributors/berkevnl/badge.svg" alt="XERJ Corpus Hub contributor"></a>
</p>
