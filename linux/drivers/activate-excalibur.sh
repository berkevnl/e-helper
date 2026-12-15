#!/usr/bin/env bash
# Pure decision helper is also sourced by unprivileged regression tests.
activation_action() {
    local loaded=$1 running=$2 expected=$3 reload=$4
    [[ "$loaded" = 0 || "$loaded" = 1 ]] || return 2
    [[ "$reload" = 0 || "$reload" = 1 ]] || return 2
    [[ -n "$expected" ]] || return 2
    if [[ "$loaded" = 0 ]]; then printf 'load\n'
    elif [[ "$running" = "$expected" ]]; then printf 'keep\n'
    elif [[ "$reload" = 1 ]]; then printf 'reload\n'
    else printf 'pending\n'; fi
}

activate_excalibur() {
    set -euo pipefail
    [[ $(id -u) = 0 ]] || { echo 'Module activation requires the privileged installer.' >&2; return 1; }
    local reload=0 expected=1.0.1 loaded=0 running='' action
    if (($#)); then
        [[ "$#" = 1 && "$1" = --reload-driver ]] || { echo 'Usage: activate-excalibur.sh [--reload-driver]' >&2; return 2; }
        reload=1
    fi
    [[ $(modinfo -F version excalibur) = "$expected" ]] || { echo "Installed module is not $expected; no activation attempted." >&2; return 1; }
    if [[ -d /sys/module/excalibur ]]; then
        loaded=1
        running=$(cat /sys/module/excalibur/version 2>/dev/null || true)
    fi
    action=$(activation_action "$loaded" "$running" "$expected" "$reload")
    case "$action" in
        load) modprobe excalibur ;;
        reload)
            # Explicit opt-in only. Never force removal or kill desktop processes.
            modprobe -r excalibur || { echo 'Module removal failed; nothing was forced. Close E-Helper and retry.' >&2; return 1; }
            modprobe excalibur || { echo 'New module could not load. Inspect the kernel log; no fallback/force loading attempted.' >&2; return 1; }
            ;;
        keep) ;;
        pending)
            printf 'Driver %s is installed; the previous module remains active.\n' "$expected"
            printf 'To activate without reboot: close E-Helper, then run bash linux/install.sh --reload-driver.\n'
            return 0 ;;
    esac
    [[ $(cat /sys/module/excalibur/version) = "$expected" ]] || { echo 'Active module version does not match the installed version.' >&2; return 1; }
    printf 'Driver %s is active; no reboot is needed for this activation.\n' "$expected"
}

if [[ ${BASH_SOURCE[0]} = "$0" ]]; then activate_excalibur "$@"; fi
