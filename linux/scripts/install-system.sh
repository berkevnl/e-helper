#!/usr/bin/env bash
# Privileged deployment only. GUI and SDK builds never run as root.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")/.." && pwd)
[[ $(id -u) = 0 ]] || { echo 'Use linux/install.sh as your regular user.' >&2; exit 1; }
stage=${1:?Missing staged installation}
options=()
if (($# > 1)); then
    [[ "$#" = 2 && "$2" = --reload-driver ]] || { echo 'Unexpected deployment option.' >&2; exit 2; }
    options+=(--reload-driver)
fi
# A root-private snapshot prevents payload changes after preflight. The Python
# deployer also rejects symlinks, special files, hardlinks and unapproved targets.
snapshot=$(mktemp -d /var/tmp/e-helper-install.XXXXXX)
trap 'rm -rf -- "$snapshot"' EXIT
python3 "$base/scripts/install_files.py" check --stage "$stage"
cp -r -- "$stage/." "$snapshot/"
python3 "$base/scripts/install_files.py" check --stage "$snapshot"
bash "$base/scripts/refresh-access.sh" --check
if command -v pacman >/dev/null && pacman -Q e-helper-linux >/dev/null 2>&1; then
    echo 'Package-managed installation detected. Update it with pacman; direct installation stopped.' >&2
    exit 1
fi
# Install only preflighted paths. A later DKMS failure is reported as failure;
# no claim is made that a multi-step system installation is fully atomic.
python3 "$base/scripts/install_files.py" install --stage "$snapshot"
bash "$base/drivers/install-excalibur.sh" --install "${options[@]}"
command -v update-desktop-database >/dev/null && update-desktop-database /usr/share/applications || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t /usr/share/icons/hicolor || true
printf '\nE-Helper installed. Launch E-Helper from the application menu.\nHardware access is active now; no logout required.\n'
