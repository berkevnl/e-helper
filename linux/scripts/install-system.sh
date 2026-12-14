#!/usr/bin/env bash
# Privileged deployment only. No SDK build and no graphical process runs as root.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")/.." && pwd)
[[ $(id -u) = 0 ]] || { echo 'Use linux/install.sh as your regular user.' >&2; exit 1; }
stage=${1:?Missing staged installation}
[[ -d "$stage/usr/lib/e-helper/gui" && -d "$stage/usr/src/excalibur-wmi-1.0.0" ]] || exit 1
manifest=/usr/lib/e-helper/install-manifest.sha256
# Preflight every destination before changing anything. Existing untracked,
# differing files are preserved, as are modifications to managed files.
while IFS= read -r -d '' file; do
    relative=${file#"$stage/"}; destination=/$relative
    parent=$(dirname -- "$destination")
    while [[ "$parent" != / ]]; do
        [[ ! -L "$parent" ]] || { echo "Refusing symlink parent: $parent" >&2; exit 1; }
        parent=$(dirname -- "$parent")
    done
    [[ ! -L "$destination" ]] || { echo "Refusing symlink: $destination" >&2; exit 1; }
    if [[ -e "$destination" ]] && ! cmp -s "$file" "$destination"; then
        expected=''
        if [[ -f "$manifest" ]]; then expected=$(awk -v p="$relative" '$2 == p {print $1}' "$manifest"); fi
        actual=$(sha256sum "$destination"); actual=${actual%% *}
        [[ -n "$expected" && "$actual" = "$expected" ]] || { echo "Existing modified file preserved: $destination" >&2; exit 1; }
    fi
done < <(find "$stage" -type f -print0)
# Existing driver installer performs model/BIOS/kernel validation, DKMS and
# narrow udev setup, and loads only the explicitly requested reviewed module.
bash "$base/drivers/install-excalibur.sh" --install
while IFS= read -r -d '' file; do
    relative=${file#"$stage/"}
    install -D -o root -g root -m "$(stat -c %a "$file")" "$file" "/$relative"
done < <(find "$stage" -type f -print0)
(cd "$stage" && find usr -type f -print0 | sort -z | xargs -0 sha256sum) > "$manifest"
chmod 644 "$manifest"
command -v update-desktop-database >/dev/null && update-desktop-database /usr/share/applications || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t /usr/share/icons/hicolor || true
printf '\nE-Helper installed. Launch E-Helper from the application menu.\n'
printf 'Hardware access is active now; no logout required.\n'
