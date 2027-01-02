#!/usr/bin/env bash
# Bootstrap trust is explicit: caller pins the validator AND entire staged tree
# before sudo. Every later script/source/policy is read from a root-private copy.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")/.." && pwd)
[[ $(id -u) = 0 ]] || { echo 'Use linux/install.sh as your regular user.' >&2; exit 1; }
stage=${1:?Missing staged installation}
engine_hash=${2:?Missing validator digest}
payload_hash=${3:?Missing payload digest}
[[ "$engine_hash" =~ ^[0-9a-f]{64}$ && "$payload_hash" =~ ^[0-9a-f]{64}$ ]] || exit 2
options=()
if (($# > 3)); then
    [[ "$#" = 4 && "$4" = --reload-driver ]] || { echo 'Unexpected deployment option.' >&2; exit 2; }
    options+=(--reload-driver)
fi
snapshot=$(mktemp -d /var/tmp/e-helper-install.XXXXXX)
trap 'rm -rf -- "$snapshot"' EXIT
# The single bootstrap copy is not executed unless it matches the pre-sudo hash.
install -m644 "$base/scripts/install_files.py" "$snapshot/validator.py"
actual=$(sha256sum "$snapshot/validator.py"); actual=${actual%% *}
[[ "$actual" = "$engine_hash" ]] || { echo 'Validator changed before elevation; stopped.' >&2; exit 1; }
python3 "$snapshot/validator.py" snapshot --stage "$stage" --root "$snapshot/payload" --expected-digest "$payload_hash"
payload="$snapshot/payload"
setup="$payload/usr/lib/e-helper/setup"
actual=$(sha256sum "$setup/install_files.py"); actual=${actual%% *}
[[ "$actual" = "$engine_hash" ]] || { echo 'Staged validator does not match the authorized validator.' >&2; exit 1; }
python3 "$snapshot/validator.py" check --stage "$payload"
bash "$setup/refresh-access.sh" --check
if command -v pacman >/dev/null && pacman -Q e-helper-linux >/dev/null 2>&1; then
    echo 'Package-managed installation detected; update it with pacman.' >&2; exit 1
fi
python3 "$snapshot/validator.py" install --stage "$payload"
bash "$setup/install-excalibur.sh" --install --payload "$payload" "${options[@]}"
command -v update-desktop-database >/dev/null && update-desktop-database /usr/share/applications || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t /usr/share/icons/hicolor || true
printf '\nE-Helper installed. Launch E-Helper from the application menu.\nHardware access is active now; no logout required.\n'
