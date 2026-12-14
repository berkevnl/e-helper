#!/usr/bin/env bash
# Single entry point: ordinary-user build/test, then narrowly scoped installation.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")" && pwd)
cd "$base"
mode=${1:---install}
case "$mode" in --install|--build-only|--check) ;; *) echo "Usage: $0 [--install|--build-only|--check]" >&2; exit 1;; esac
[[ $(id -u) != 0 ]] || { echo "Run as your regular user: bash $base/install.sh" >&2; exit 1; }
if [[ "$mode" = --check ]]; then
    bash drivers/install-excalibur.sh --check
    for command in dotnet make gcc dkms python3; do command -v "$command" || exit 1; done
    exit 0
fi
# Install only missing prerequisites on Arch; never perform an unsolicited upgrade.
packages=(dotnet-sdk dotnet-runtime base-devel dkms python fontconfig freetype2 libx11 libice libsm wayland libxkbcommon libglvnd)
missing=()
if command -v pacman >/dev/null; then
    for package in "${packages[@]}"; do pacman -Q "$package" >/dev/null 2>&1 || missing+=("$package"); done
    if [[ ! -d /lib/modules/$(uname -r)/build ]]; then
        pkgbase=$(cat "/lib/modules/$(uname -r)/pkgbase")
        [[ "$pkgbase" =~ ^[a-zA-Z0-9._+-]+$ ]] || exit 1
        missing+=("$pkgbase-headers")
    fi
    if ((${#missing[@]})); then
        [[ "$mode" != --build-only ]] || { printf 'Missing prerequisite: %s\n' "${missing[@]}"; exit 1; }
        sudo pacman -S --needed "${missing[@]}"
    fi
fi
bash drivers/install-excalibur.sh --check
export DOTNET_CLI_HOME="$base/.build-cache/dotnet"
export NUGET_PACKAGES="$base/.build-cache/nuget"
python3 scripts/verify-ui-layout.py
python3 tests/test_installation.py
python3 tests/test_driver.py
dotnet restore E-Helper.Linux.slnx --force
dotnet build E-Helper.Linux.slnx --no-restore -c Release -m:1 -nr:false -p:UseSharedCompilation=false
dotnet run --project tests/EHelper.Tests -c Release --no-build
for app in Avalonia Cli; do
    output=gui; [[ "$app" != Cli ]] || output=cli
    dotnet publish "src/EHelper.$app" -c Release --no-restore --self-contained false -m:1 -nr:false -p:UseSharedCompilation=false -o "out/$output"
done
bash drivers/install-excalibur.sh --build
stage=$(mktemp -d "$base/out/install-stage.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
bash scripts/stage-install.sh "$stage"
if [[ "$mode" = --build-only ]]; then echo 'Application, CLI, tests, kernel module and installation layout built successfully.'; exit 0; fi
sudo bash scripts/install-system.sh "$stage"
