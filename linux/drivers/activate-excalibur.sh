#!/usr/bin/env bash
# Pure decision helper is also sourced by unprivileged regression tests.
activation_action() {
    local loaded=$1 running=$2 expected=$3 reload=$4 source_match=${5:-1}
    [[ "$loaded" = 0 || "$loaded" = 1 ]] || return 2
    [[ "$reload" = 0 || "$reload" = 1 ]] || return 2
    [[ -n "$expected" && ( "$source_match" = 0 || "$source_match" = 1 ) ]] || return 2
    if [[ "$loaded" = 0 ]]; then printf 'load\n'
    elif [[ "$running" = "$expected" && "$source_match" = 1 ]]; then printf 'keep\n'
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
    local installed_source active_source='' source_match=1
    installed_source=$(modinfo -F srcversion excalibur 2>/dev/null || true)
    if [[ "$loaded" = 1 ]]; then active_source=$(cat /sys/module/excalibur/srcversion 2>/dev/null || true); fi
    if [[ -n "$installed_source" && -n "$active_source" && "$installed_source" != "$active_source" ]]; then source_match=0; fi
    action=$(activation_action "$loaded" "$running" "$expected" "$reload" "$source_match")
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
    if [[ -n "$installed_source" ]]; then
        [[ $(cat /sys/module/excalibur/srcversion 2>/dev/null || true) = "$installed_source" ]] || { echo 'Active module source does not match the installed binary.' >&2; return 1; }
    fi
    printf 'Driver %s is active; no reboot is needed for this activation.\n' "$expected"
}

if [[ ${BASH_SOURCE[0]} = "$0" ]]; then activate_excalibur "$@"; fi
