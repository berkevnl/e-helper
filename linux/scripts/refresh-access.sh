#!/usr/bin/env bash
# Run only the installed root-owned implementation, never mutable repo policy.
set -euo pipefail
helper=/usr/lib/e-helper/setup/refresh-access.sh
[[ -f "$helper" && ! -L "$helper" ]] || { echo 'Install E-Helper first; the trusted access helper is absent.' >&2; exit 1; }
if [[ $(id -u) = 0 ]]; then exec bash "$helper" "$@"; fi
exec sudo bash "$helper" "$@"
