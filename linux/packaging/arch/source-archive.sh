#!/usr/bin/env bash
# Only a Git tree is exportable. Untracked .env/.ssh/cache files are never read.
set -euo pipefail
base=$(cd -- "$(dirname -- "$0")/../../.." && pwd)
root=$(git -C "$base" rev-parse --show-toplevel) || { echo 'Source archives require a Git checkout.' >&2; exit 1; }
revision=${1:-HEAD}
tree=$(git -C "$root" rev-parse --verify --end-of-options "$revision^{tree}")
archive="$root/linux/packaging/arch/e-helper-linux-0.1.0.tar.gz"
mkdir -p "$(dirname -- "$archive")"
temporary=$(mktemp "${archive}.XXXXXX")
trap 'rm -f -- "$temporary"' EXIT
git -C "$root" archive --format=tar.gz --mtime=1970-01-01T00:00:00Z --prefix=e-helper-linux-0.1.0/ --output="$temporary" "$tree"
mv -- "$temporary" "$archive"
checksum=$(sha256sum "$archive"); checksum=${checksum%% *}
printf '%s\n' "$checksum" > "$archive.sha256"
printf 'Git tree: %s\nSHA256: %s\n' "$tree" "$checksum"
