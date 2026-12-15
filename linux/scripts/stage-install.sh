#!/usr/bin/env bash
# Assemble a complete installation tree; this script never loads modules.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")/.." && pwd)
target=${1:?Usage: stage-install.sh DESTDIR [PUBLISH_ROOT]}
publish=${2:-"$base/out"}
[[ "$target" = /* && "$target" != / ]] || { echo 'DESTDIR must be an absolute staging directory' >&2; exit 1; }
for app in gui cli; do
    [[ -d "$publish/$app" ]] || { echo "Build missing: $publish/$app" >&2; exit 1; }
    install -dm755 "$target/usr/lib/e-helper/$app"
    cp -a "$publish/$app/." "$target/usr/lib/e-helper/$app/"
done
install -dm755 "$target/usr/bin"
printf '#!/bin/sh\nexec dotnet /usr/lib/e-helper/gui/e-helper.dll "$@"\n' > "$target/usr/bin/e-helper"
printf '#!/bin/sh\nexec dotnet /usr/lib/e-helper/cli/e-helper-cli.dll "$@"\n' > "$target/usr/bin/e-helper-cli"
chmod 755 "$target/usr/bin/"{e-helper,e-helper-cli}
install -Dm755 "$base/packaging/udev/grant-driver-access" "$target/usr/lib/e-helper/grant-driver-access"
install -Dm644 "$base/packaging/udev/90-e-helper.rules" "$target/usr/lib/udev/rules.d/90-e-helper.rules"
install -Dm644 "$base/packaging/sysusers/e-helper.conf" "$target/usr/lib/sysusers.d/e-helper.conf"
install -Dm644 "$base/packaging/e-helper.desktop" "$target/usr/share/applications/e-helper.desktop"
install -Dm644 "$base/../src/EHelper/Assets/logo.png" "$target/usr/share/icons/hicolor/512x512/apps/e-helper.png"
install -Dm644 "$base/../LICENSE" "$target/usr/share/licenses/e-helper-linux/LICENSE"
install -Dm644 "$base/docs/THIRD-PARTY-NOTICES.txt" "$target/usr/share/licenses/e-helper-linux/THIRD-PARTY-NOTICES.txt"
for doc in README.md PROTOCOL.md DRIVER-LICENSE.md; do install -Dm644 "$base/docs/$doc" "$target/usr/share/doc/e-helper-linux/$doc"; done
for file in excalibur.c Makefile dkms.conf LICENSE; do
    install -Dm644 "$base/drivers/excalibur/$file" "$target/usr/src/excalibur-wmi-1.0.1/$file"
done

# Root executes these only after the complete payload has been frozen/verified.
for file in install_files.py; do
    install -Dm644 "$base/scripts/$file" "$target/usr/lib/e-helper/setup/$file"
done
for file in refresh-access.sh uninstall.sh; do
    install -Dm755 "$base/scripts/system/$file" "$target/usr/lib/e-helper/setup/$file"
done
for file in install-excalibur.sh activate-excalibur.sh; do
    install -Dm755 "$base/drivers/$file" "$target/usr/lib/e-helper/setup/$file"
done
