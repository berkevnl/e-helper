#!/usr/bin/env bash
# Local, read-only evidence. No uploads, installation, profile/RGB writes or reboot.
set -euo pipefail
[[ $(id -u) != 0 ]] || { echo 'Run as your normal user; --kernel-log requests sudo only for dmesg.' >&2; exit 1; }
base=$(cd -- "$(dirname -- "$0")/.." && pwd)
kernel_log=false
phase=running
for argument in "$@"; do
    case "$argument" in
        --kernel-log) kernel_log=true ;;
        --after-uninstall) phase=after-uninstall ;;
        *) echo 'Usage: collect-evidence.sh [--kernel-log] [--after-uninstall]' >&2; exit 2 ;;
    esac
done
umask 077
mkdir -p "$base/out"
directory=$(mktemp -d "$base/out/evidence-${phase}-$(date -u +%Y%m%dT%H%M%SZ).XXXXXX")
raw="$directory/raw.txt"
run() {
    printf '\n## Command: ' >> "$raw"
    printf '%q ' "$@" >> "$raw"
    printf '\n' >> "$raw"
    local status=0
    "$@" >> "$raw" 2>&1 || status=$?
    printf '\n[exit=%s]\n' "$status" >> "$raw"
}
printf 'E-Helper hardware evidence\nPhase: %s (operator-selected)\n' "$phase" > "$raw"
run date --iso-8601=seconds
run cat /sys/class/dmi/id/sys_vendor /sys/class/dmi/id/product_name /sys/class/dmi/id/bios_version
run uname -r
run git -C "$base/.." rev-parse HEAD
run bash -c 'modinfo excalibur | grep -E "^(filename|version|srcversion|vermagic|ehelper_policy):"'
run cat /sys/module/excalibur/version /sys/module/excalibur/srcversion
run dkms status -m excalibur-wmi
run bash -c 'file=$(modinfo -n excalibur) && sha256sum "$file"'
run uptime -s
run bash -c 'lsmod | grep -E "^excalibur[[:space:]]"'
# Numeric ownership avoids leaking the local account/group name.
run bash -c 'ls -ln /sys/class/leds/excalibur::kbd_backlight-*/{color,mode,brightness,raw}'
run bash -c 'for path in /sys/class/hwmon/hwmon*; do if [ "$(cat "$path/name" 2>/dev/null)" = excalibur_wmi ]; then ls -ln "$path/pwm1"; for attribute in fan1_input fan2_input pwm1; do printf "%s: " "$attribute"; cat "$path/$attribute"; done; fi; done'
if [[ "$kernel_log" = true ]]; then
    run bash -c 'sudo dmesg | grep -i excalibur'
else
    printf '\nKernel log: NOT CAPTURED (use --kernel-log for an explicit read-only sudo query).\n' >> "$raw"
fi
# Keep unredacted output private and temporary. No account/hostname/email/MAC
# is published automatically; user must still inspect the sanitized report.
python3 - "$raw" "$directory/report.txt" <<'PY'
import getpass, os, re, socket, sys
from pathlib import Path
text = Path(sys.argv[1]).read_text(errors='replace')
for value, replacement in [(str(Path.home()), '<HOME>'), (getpass.getuser(), '<USER>'), (socket.gethostname(), '<HOST>')]:
    if value:
        text = text.replace(value, replacement)
text = re.sub(r'(?i)\b[0-9a-f]{2}(?::[0-9a-f]{2}){5}\b', '<MAC>', text)
text = re.sub(r'[A-Za-z0-9_.+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}', '<EMAIL>', text)
Path(sys.argv[2]).write_text(text)
PY
rm -- "$raw"
printf 'Read-only report: %s/report.txt\nReview it before sharing. Video and uninstall transcripts are collected separately.\n' "$directory"
