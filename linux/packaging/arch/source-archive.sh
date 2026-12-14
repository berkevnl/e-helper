#!/bin/sh
set -eu
root=$(CDPATH= cd -- "$(dirname -- "$0")/../../.." && pwd)
tar --exclude='.git' --exclude='.agents' --exclude='.aws' --exclude='.codex' --exclude='.build-cache' --exclude='bin' --exclude='obj' --exclude='out' --exclude='./linux/packaging/arch/src' --exclude='./linux/packaging/arch/pkg' --exclude='__pycache__' --exclude='*.pyc' --exclude='*.log' --exclude='core' --exclude='*.ko' --exclude='*.o' --exclude='*.mod' --exclude='*.mod.c' --exclude='.*.cmd' --exclude='Module.symvers' --exclude='modules.order' --exclude='*.tar.gz' --exclude='*.pkg.tar.*' \
  --transform='s,^\.,e-helper-linux-0.1.0,' -czf "$root/linux/packaging/arch/e-helper-linux-0.1.0.tar.gz" -C "$root" .
