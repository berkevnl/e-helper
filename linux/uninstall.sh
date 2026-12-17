#!/usr/bin/env bash
# Direct installation removal is implemented by the installed verified payload.
set -euo pipefail
helper=/usr/lib/e-helper/setup/uninstall.sh
[[ -f "$helper" && ! -L "$helper" ]] || { echo 'Trusted uninstaller absent. Package installations must be removed with pacman.' >&2; exit 1; }
if [[ $(id -u) = 0 ]]; then exec bash "$helper" "$@"; fi
exec sudo bash "$helper" "$@"
