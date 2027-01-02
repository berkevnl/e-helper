#!/usr/bin/env bash
# Direct installs only; pacman installations must be removed through pacman.
set -euo pipefail
setup=$(cd -- "$(dirname -- "$0")" && pwd)
[[ $(stat -c '%u' "$setup") = 0 && ! -L "$setup" ]] || { echo 'Use the installed verified helper, not the repository implementation.' >&2; exit 1; }
[[ $(stat -c '%a' "$setup") = 755 || $(stat -c '%a' "$setup") = 700 ]] || exit 1
mode=${1:---keep-driver}
[[ "$mode" = --keep-driver || "$mode" = --remove-driver ]] || { echo "Usage: $0 [--keep-driver|--remove-driver]" >&2; exit 1; }
if [[ $(id -u) != 0 ]]; then exec sudo bash "$setup/uninstall.sh" "$mode"; fi
if command -v pacman >/dev/null && pacman -Q e-helper-linux >/dev/null 2>&1; then
    echo 'Package-managed install: use sudo pacman -R e-helper-linux.' >&2; exit 1
fi
options=()
if [[ "$mode" = --remove-driver ]]; then
    [[ ! -d /sys/module/excalibur ]] || { echo 'Driver is loaded; close users and unload it explicitly before removing DKMS. No automatic unload attempted.' >&2; exit 1; }
    options+=(--remove-driver)
fi
python3 "$setup/install_files.py" check-uninstall "${options[@]}"
# Preserve modified policy files. Configuration is removed only when it has the
# exact installer format, root ownership and expected restrictive mode.
config=/etc/e-helper/hardware-user
if [[ -e "$config" || -L "$config" ]]; then
    [[ ! -L /etc/e-helper && ! -L "$config" && $(stat -c '%u:%a' "$config") = 0:644 ]] || exit 1
    [[ $(stat -c '%u:%a' /etc/e-helper) = 0:755 ]] || exit 1
    owner=$(cat "$config")
    [[ -n "${SUDO_USER:-}" && $(id -u "$SUDO_USER") = "$owner" ]] || { echo 'Hardware policy belongs to another user; preserved.' >&2; exit 1; }
    [[ "$owner" =~ ^[1-9][0-9]*$ ]] || { echo 'Modified hardware policy preserved.' >&2; exit 1; }
fi
# Remove/reload the rule before revoking attributes so new udev events cannot
# immediately re-grant permissions. The file was checked against the manifest.
rm -f /usr/lib/udev/rules.d/90-e-helper.rules
udevadm control --reload-rules
udevadm settle --timeout=15
for path in /sys/class/leds/excalibur::kbd_backlight-* /sys/class/hwmon/hwmon*; do
    [[ -e "$path" ]] || continue
    if [[ "$path" = /sys/class/hwmon/* && $(cat "$path/name") != excalibur_wmi ]]; then continue; fi
    bash "$setup/../grant-driver-access" "$(readlink -f "$path")" --revoke
done
if [[ "$mode" = --remove-driver ]] && [[ -d /var/lib/dkms/excalibur-wmi/1.0.1 ]]; then
    dkms remove -m excalibur-wmi -v 1.0.1 --all
fi
python3 "$setup/install_files.py" uninstall "${options[@]}"
rm -f "$config"
rmdir /etc/e-helper 2>/dev/null || true
command -v update-desktop-database >/dev/null && update-desktop-database /usr/share/applications || true
printf 'Application and hardware access policy removed. User settings were preserved.\n'
[[ "$mode" != --keep-driver ]] || printf 'Kernel module and DKMS sources were retained.\n'
