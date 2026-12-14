#!/usr/bin/env bash
# Refresh only reviewed hardware attribute permissions; no hardware commands.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")/.." && pwd)
[[ $(id -u) = 0 ]] || { echo "Run: sudo bash $base/scripts/refresh-access.sh" >&2; exit 1; }
user=${SUDO_USER:-}
[[ -n "$user" && "$user" != root ]] || { echo 'Run through sudo from your regular account.' >&2; exit 1; }
uid=$(id -u "$user")
[[ "$uid" =~ ^[0-9]+$ && "$uid" != 0 ]] || exit 1
helper=/usr/lib/e-helper/grant-driver-access
if [[ -e "$helper" ]] && ! cmp -s "$base/packaging/udev/grant-driver-access" "$helper"; then
    old=$(sha256sum "$helper"); old=${old%% *}
    [[ "$old" = b38914f35f1cbe9cc3947b204037469606df462c114925ceec65b47cc802cd03 ]] || { echo 'Modified access helper preserved.' >&2; exit 1; }
fi
[[ ! -L /etc/e-helper && ! -L /etc/e-helper/hardware-user && ! -L "$helper" ]] || exit 1
install -dm755 -o root -g root /etc/e-helper
if [[ -e /etc/e-helper/hardware-user ]]; then
    [[ $(cat /etc/e-helper/hardware-user) = "$uid" ]] || { echo 'Existing hardware user differs; preserved.' >&2; exit 1; }
fi
printf '%s\n' "$uid" > /etc/e-helper/hardware-user
chown root:root /etc/e-helper/hardware-user
chmod 644 /etc/e-helper/hardware-user
install -Dm755 -o root -g root "$base/packaging/udev/grant-driver-access" "$helper"
getent group e-helper >/dev/null || groupadd --system e-helper
for path in /sys/class/leds/excalibur::kbd_backlight-* /sys/class/hwmon/hwmon*; do
    [[ -e "$path" ]] || continue
    real=$(readlink -f "$path")
    if [[ "$path" = /sys/class/hwmon/* ]]; then
        [[ $(cat "$path/name") = excalibur_wmi ]] || continue
    fi
    "$helper" "$real"
done
printf 'Hardware permissions refreshed for %s (UID %s); no logout required.\n' "$user" "$uid"
