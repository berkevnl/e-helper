#!/usr/bin/env bash
# Ordinary-user build/test; only system deployment requests sudo.
set -euo pipefail
export AVALONIA_TELEMETRY_OPTOUT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
base=$(cd -- "$(dirname -- "$0")" && pwd)
cd "$base"
mode=--install
mode_seen=false
reload=false
for argument in "$@"; do
    case "$argument" in
        --install|--build-only|--check)
            [[ "$mode_seen" = false ]] || { echo 'Choose only one installation mode.' >&2; exit 2; }
            mode=$argument; mode_seen=true ;;
        --reload-driver) reload=true ;;
        --help|-h) printf 'Usage: %s [--install|--build-only|--check] [--reload-driver]\n' "$0"; exit 0 ;;
        *) echo "Unknown option: $argument" >&2; exit 2 ;;
    esac
done
[[ "$reload" = false || "$mode" = --install ]] || { echo '--reload-driver is only valid for installation.' >&2; exit 2; }
[[ $(id -u) != 0 ]] || { echo "Run as your regular user: bash $base/install.sh" >&2; exit 1; }
if [[ "$mode" = --check ]]; then
    bash drivers/install-excalibur.sh --check
    for command in dotnet make gcc dkms python3; do command -v "$command" || exit 1; done
    exit 0
fi
# Install only missing Arch prerequisites, never an unsolicited full upgrade.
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
python3 tests/test_installation.py
python3 tests/test_driver.py
dotnet restore E-Helper.Linux.slnx --locked-mode --force
dotnet build E-Helper.Linux.slnx --no-restore -c Release -m:1 -nr:false -p:UseSharedCompilation=false
dotnet run --project tests/EHelper.Tests -c Release --no-build
# Fresh outputs avoid truncating an executable/assembly currently mapped by an
# older running development window. Failed builds never deploy stale out/gui.
mkdir -p out
publish=$(mktemp -d "$base/out/build.XXXXXX")
stage=''
cleanup() {
    [[ -z "$stage" ]] || rm -rf -- "$stage"
    if [[ "$mode" != --build-only ]]; then rm -rf -- "$publish"; fi
}
trap cleanup EXIT
for app in Avalonia Cli; do
    output=gui; [[ "$app" != Cli ]] || output=cli
    dotnet publish "src/EHelper.$app" -c Release --no-restore --self-contained false -m:1 -nr:false -p:UseSharedCompilation=false -o "$publish/$output"
done
bash drivers/install-excalibur.sh --build
stage=$(mktemp -d "$base/out/install-stage.XXXXXX")
bash scripts/stage-install.sh "$stage" "$publish"
python3 scripts/install_files.py check --stage "$stage" --root "$publish/.install-check"
if [[ "$mode" = --build-only ]]; then
    printf 'Application, CLI, tests, kernel module and installation layout built successfully.\nGUI: %s/gui/e-helper\nCLI: %s/cli/e-helper-cli\n' "$publish" "$publish"
    exit 0
fi
options=()
[[ "$reload" = false ]] || options+=(--reload-driver)
engine_hash=$(sha256sum scripts/install_files.py); engine_hash=${engine_hash%% *}
payload_hash=$(python3 scripts/install_files.py digest --stage "$stage")
sudo bash scripts/install-system.sh "$stage" "$engine_hash" "$payload_hash" "${options[@]}"
