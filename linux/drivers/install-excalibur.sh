#!/usr/bin/env bash
# E-Helper: install the separately maintained Excalibur WMI module and narrow access policy.
# Must be run from a real administrator terminal; never elevates or changes boot policy.
set -euo pipefail
base=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
project=$(CDPATH= cd -- "$base/.." && pwd)
source_dir="$base/excalibur"
release=$(uname -r)
headers="/lib/modules/$release/build"
name=excalibur-wmi
version=1.0.1
mode=${1:---install}
options=()
payload=''
if (($#)); then shift; fi
while (($#)); do
    case "$1" in
        --reload-driver) options+=(--reload-driver); shift ;;
        --payload) [[ "$#" -ge 2 ]] || exit 2; payload=$2; shift 2 ;;
        *) echo 'Unexpected driver installation option.' >&2; exit 2 ;;
    esac
done
[[ "$mode" = --install || ( -z "$payload" && ${#options[@]} = 0 ) ]] || exit 2
fail() { printf '%s\n' "$*" >&2; exit 1; }
check_policy() {
    [[ "$release" != *cachyos-eac* ]] || fail "EAC kernels do not accept this locally built module. Boot your normal Linux entry; no boot/security setting was changed."
    if [[ -r /sys/module/module/parameters/sig_enforce ]] && [[ $(cat /sys/module/module/parameters/sig_enforce) == Y ]]; then
        fail "Module signatures are enforced. This unsigned build requires a trusted signed module; enforcement will not be disabled."
    fi
    if [[ -r /sys/kernel/security/lockdown ]] && ! grep -q '\[none\]' /sys/kernel/security/lockdown; then
        fail "Kernel lockdown is active. No signing or firmware policy will be changed."
    fi
    [[ $(cat /proc/sys/kernel/modules_disabled) != 1 ]] || fail "Kernel module loading is disabled; no security setting will be changed."
    [[ -d "$headers" ]] || fail "Matching headers are missing: $headers"
    [[ $(cat /sys/class/dmi/id/sys_vendor) = "CASPER BILGISAYAR SISTEMLERI" ]] || fail "Unsupported system vendor"
    model=$(cat /sys/class/dmi/id/product_name)
    bios=$(cat /sys/class/dmi/id/bios_version)
    case "$model|$bios" in
        'EXCALIBUR G770|CP221'|'EXCALIBUR G770|CP231'|'EXCALIBUR G870|CQ141') ;;
        *) fail "Model/BIOS not covered by this installer: $model / $bios" ;;
    esac
    local guids=(/sys/bus/wmi/devices/644C5791-B7B0-4123-A90B-E93876E0DAAD*)
    [[ -e "${guids[0]}" ]] || fail "Excalibur WMI GUID is absent"
}
case "$mode" in
    --check)
        printf 'Kernel: %s\nNoNewPrivs: ' "$release"
        awk '/^NoNewPrivs:/ {print $2}' /proc/self/status
        check_policy
        if [[ -f "$source_dir/excalibur.ko" ]]; then modinfo -F vermagic "$source_dir/excalibur.ko"; fi
        printf '%s\n' 'Kernel/model preflight passed; no system files or hardware settings changed.'
        exit 0 ;;
    --build)
        check_policy
        make -C "$headers" M="$source_dir" modules
        [[ $(modinfo -F vermagic "$source_dir/excalibur.ko") == "$release "* ]] || fail "Built module does not match running kernel"
        exit 0 ;;
    --install) ;;
    *) fail "Usage: $0 [--check|--build|--install]" ;;
esac
[[ $(id -u) == 0 ]] || fail "Run in your normal terminal: sudo bash $base/install-excalibur.sh"
[[ -n "$payload" && "$payload" = /* && ! -L "$payload" && $(readlink -f "$payload") = "$payload" ]] || fail "Install only through linux/install.sh with a verified payload"
[[ $(stat -c '%u:%a' "$payload") = 0:700 ]] || fail "Payload must be root-owned and private"
source_dir="$payload/usr/src/$name-$version"
setup="$payload/usr/lib/e-helper/setup"
check_policy
bash "$setup/refresh-access.sh" --check
for command in dkms modprobe depmod install systemd-sysusers udevadm cmp; do
    command -v "$command" >/dev/null || fail "Required command missing: $command"
done
# Fail before touching the system if any managed file would overwrite different contents.
destination="/usr/src/$name-$version"
for file in excalibur.c Makefile dkms.conf LICENSE; do
    if [[ -e "$destination/$file" ]] && ! cmp -s "$source_dir/$file" "$destination/$file"; then
        fail "Existing driver source differs; preserved without overwrite: $destination/$file"
    fi
done
policy_sources=("$payload/usr/lib/e-helper/grant-driver-access" "$payload/usr/lib/udev/rules.d/90-e-helper.rules" "$payload/usr/lib/sysusers.d/e-helper.conf")
policy_targets=(/usr/lib/e-helper/grant-driver-access /usr/lib/udev/rules.d/90-e-helper.rules /usr/lib/sysusers.d/e-helper.conf)
for i in "${!policy_targets[@]}"; do
    [[ -f "${policy_sources[$i]}" ]] || fail "Missing policy source: ${policy_sources[$i]}"
    if [[ -e "${policy_targets[$i]}" ]] && ! cmp -s "${policy_sources[$i]}" "${policy_targets[$i]}"; then
        existing=$(sha256sum "${policy_targets[$i]}"); existing=${existing%% *}
        if [[ "$i" = 0 && ( "$existing" = b38914f35f1cbe9cc3947b204037469606df462c114925ceec65b47cc802cd03 || "${existing}" = f38f68015b484e9b204755ed89d75652f13835dfdccf77f95180a99305d41b87 ) ]]; then continue; fi
        fail "Existing access policy differs; preserved without overwrite: ${policy_targets[$i]}"
    fi
done
for file in excalibur.c Makefile dkms.conf LICENSE; do
    cmp -s "$source_dir/$file" "$destination/$file" || fail "Verified driver payload was not deployed: $file"
done
status=$(dkms status -m "$name" -v "$version" -k "$release" 2>/dev/null || true)
[[ -d "/var/lib/dkms/$name/$version" ]] || dkms add -m "$name" -v "$version"
# A pre-merge policy revision can retain version 1.0.1. Do not reuse an old
# DKMS binary that still exposes the broader upstream DMI list. --force here
# rebuilds/replaces on-disk DKMS artifacts; it NEVER force-loads a kernel module.
policy=$(modinfo -k "$release" -F ehelper_policy excalibur 2>/dev/null || true)
if [[ "$policy" != exact-dmi-3 && ( "$status" = *': installed'* || "$status" = *': built'* ) ]]; then
    dkms build -m "$name" -v "$version" -k "$release" --force
    dkms install -m "$name" -v "$version" -k "$release" --force
else
    if [[ "$status" != *': installed'* && "$status" != *': built'* ]]; then dkms build -m "$name" -v "$version" -k "$release"; fi
    if [[ "$status" != *': installed'* ]]; then dkms install -m "$name" -v "$version" -k "$release"; fi
fi
[[ $(modinfo -k "$release" -F ehelper_policy excalibur) = exact-dmi-3 ]] || fail "Installed module lacks the restricted model policy"
[[ $(modinfo -k "$release" -F version excalibur) = "$version" ]] || fail "Installed module version does not match $version"
[[ $(modinfo -k "$release" -F vermagic excalibur) == "$release "* ]] || fail "Installed module does not match running kernel"
for i in "${!policy_targets[@]}"; do
    cmp -s "${policy_sources[$i]}" "${policy_targets[$i]}" || fail "Verified policy payload was not deployed"
done
systemd-sysusers /usr/lib/sysusers.d/e-helper.conf
bash "$setup/refresh-access.sh"
udevadm control --reload-rules
# Explicit reload requires the opt-in flag; a matching active version is kept.
bash "$setup/activate-excalibur.sh" "${options[@]}"
udevadm settle --timeout=15
udevadm trigger --action=add --subsystem-match=leds --sysname-match='excalibur::kbd_backlight-*'
udevadm trigger --action=add --subsystem-match=hwmon --attr-match=name=excalibur_wmi
udevadm settle --timeout=15
[[ -f /sys/class/leds/excalibur::kbd_backlight-left/color ]] || fail "Module loaded but LED interface is absent; inspect kernel log for excalibur probe errors"
found=false
for device in /sys/class/hwmon/hwmon*; do
    if [[ $(cat "$device/name" 2>/dev/null) == excalibur_wmi ]]; then
        found=true
        printf 'Excalibur hwmon: %s\n' "$device"
        for attribute in fan1_input fan2_input pwm1; do printf '%s: ' "$attribute"; cat "$device/$attribute"; done
    fi
done
[[ "$found" == true ]] || fail "Module loaded but hwmon interface is absent"
printf '\n%s\n' 'Excalibur installation complete. No RGB, power profile or fan target was applied.'
printf '%s\n' 'Hardware access is active in your current session. Launch:'
printf '%s\n' 'e-helper'
