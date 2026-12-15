#!/usr/bin/env python3
"""Restricted file deployment/removal. No module, user, service or hardware actions."""
import argparse
import hashlib
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import tempfile

VERSION = '1.0.1'
MANIFEST = 'usr/lib/e-helper/install-manifest.sha256'
FIXED = {
    'usr/bin/e-helper', 'usr/bin/e-helper-cli',
    'usr/lib/e-helper/grant-driver-access',
    'usr/lib/udev/rules.d/90-e-helper.rules', 'usr/lib/sysusers.d/e-helper.conf',
    'usr/share/applications/e-helper.desktop',
    'usr/share/icons/hicolor/512x512/apps/e-helper.png',
    'usr/share/licenses/e-helper-linux/LICENSE',
    'usr/share/licenses/e-helper-linux/THIRD-PARTY-NOTICES.txt',
    'usr/share/doc/e-helper-linux/README.md', 'usr/share/doc/e-helper-linux/PROTOCOL.md',
    'usr/share/doc/e-helper-linux/DRIVER-LICENSE.md',
}
DRIVER_FILES = {'excalibur.c', 'Makefile', 'dkms.conf', 'LICENSE'}
# Earlier permission refreshes upgraded this helper without updating the original
# install manifest. Recognize only these exact reviewed versions at this one path;
# a differing/user-modified helper must still stop the entire installation.
LEGACY_HASHES = {
    'usr/lib/e-helper/grant-driver-access': {
        'b38914f35f1cbe9cc3947b204037469606df462c114925ceec65b47cc802cd03',
        'f38f68015b484e9b204755ed89d75652f13835dfdccf77f95180a99305d41b87',
    },
}


def allowed(name):
    path = PurePosixPath(name)
    if str(path) != name or path.is_absolute() or any(p in ('.', '..') for p in path.parts):
        return False
    if not re.fullmatch(r'[A-Za-z0-9_./+@-]+', name):
        return False
    return (name in FIXED or
            (name.startswith(('usr/lib/e-helper/gui/', 'usr/lib/e-helper/cli/')) and len(path.parts) >= 5) or
            (path.parent in {PurePosixPath(f'usr/src/excalibur-wmi-{v}') for v in ('1.0.0', VERSION)} and path.name in DRIVER_FILES))


def safe_path(root, name):
    if not allowed(name) and name != MANIFEST:
        raise ValueError(f'Unapproved installation path: {name}')
    target = root / name
    for path in [root, *target.relative_to(root).parents]:
        # Relative parents are checked below; never follow an installed symlink.
        candidate = path if path == root else root / path
        if root == Path('/') and candidate.exists():
            metadata = candidate.stat()
            if metadata.st_uid != 0 or metadata.st_mode & 0o022:
                raise ValueError(f'Unsafe destination directory owner/mode: {candidate}')
        if candidate.is_symlink():
            raise ValueError(f'Symlink directory refused: {candidate}')
    if target.is_symlink():
        raise ValueError(f'Symlink target refused: {target}')
    if root == Path('/') and target.exists():
        metadata = target.stat()
        if metadata.st_uid != 0 or metadata.st_mode & 0o022:
            raise ValueError(f'Unsafe destination file owner/mode: {target}')
    if target.exists() and not target.is_file():
        raise ValueError(f'Non-regular target refused: {target}')
    return target


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def read_manifest(root):
    path = safe_path(root, MANIFEST)
    if not path.exists():
        return {}
    result = {}
    for line in path.read_text().splitlines():
        match = re.fullmatch(r'([0-9a-f]{64})  ([A-Za-z0-9_./+@-]+)', line)
        if not match or not allowed(match[2]) or match[2] in result:
            raise ValueError('Malformed or unsafe installation manifest')
        result[match[2]] = match[1]
    return result


def inventory(stage):
    if stage.is_symlink() or not stage.is_dir():
        raise ValueError('Stage must be a real directory')
    files = {}
    for directory, dirs, names in os.walk(stage, followlinks=False):
        for name in dirs:
            path = Path(directory) / name
            if path.is_symlink():
                raise ValueError(f'Symlink in payload: {path}')
        for name in names:
            path = Path(directory) / name
            mode = path.lstat().st_mode
            relative = path.relative_to(stage).as_posix()
            if (not stat.S_ISREG(mode) or path.stat().st_nlink != 1 or not allowed(relative) or
                    (relative.startswith('usr/src/') and not relative.startswith(f'usr/src/excalibur-wmi-{VERSION}/'))):
                raise ValueError(f'Unsafe payload: {relative}')
            if mode & (stat.S_ISUID | stat.S_ISGID | stat.S_IWGRP | stat.S_IWOTH):
                raise ValueError(f'Unsafe payload mode: {relative}')
            files[relative] = path
    required = {'usr/lib/e-helper/gui/e-helper.dll', 'usr/lib/e-helper/cli/e-helper-cli.dll',
                'usr/bin/e-helper', 'usr/bin/e-helper-cli'}
    if not required <= files.keys():
        raise ValueError('Incomplete installation payload')
    return files


def install(stage, root, check=False):
    files, old = inventory(stage), read_manifest(root)
    # Validate all destinations and old manifest entries before any mutation.
    for name, source in files.items():
        target = safe_path(root, name)
        if target.exists():
            current = digest(target)
            accepted = {digest(source), old.get(name)} | LEGACY_HASHES.get(name, set())
            if current not in accepted:
                raise ValueError(f'Existing modified/unmanaged file preserved: {target}')
    stale = []
    for name, expected in old.items():
        target = safe_path(root, name)
        if name not in files and target.exists():
            if digest(target) != expected:
                raise ValueError(f'Modified stale file preserved: {target}')
            # Previous DKMS source versions may still be registered; never prune them.
            if not name.startswith('usr/src/'):
                stale.append(target)
    if check:
        return
    for name, source in files.items():
        target = safe_path(root, name)
        target.parent.mkdir(parents=True, exist_ok=True, mode=0o755)
        fd, temporary = tempfile.mkstemp(prefix='.e-helper-', dir=target.parent)
        try:
            with os.fdopen(fd, 'wb') as output, source.open('rb') as input_file:
                shutil.copyfileobj(input_file, output)
            os.chmod(temporary, 0o755 if source.stat().st_mode & 0o111 else 0o644)
            os.replace(temporary, target)
        finally:
            if os.path.exists(temporary):
                os.unlink(temporary)
    for target in stale:
        target.unlink()
    manifest = safe_path(root, MANIFEST)
    fd, temporary = tempfile.mkstemp(prefix='.manifest-', dir=manifest.parent)
    try:
        with os.fdopen(fd, 'w') as output:
            for name in sorted(files):
                output.write(f'{digest(root / name)}  {name}\n')
        os.chmod(temporary, 0o644)
        os.replace(temporary, manifest)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)


def uninstall(root, check=False, remove_driver=False):
    files = read_manifest(root)
    if not files:
        raise ValueError('No direct-install manifest; use the package manager for package installations')
    remove, keep = [], {}
    for name, expected in files.items():
        target = safe_path(root, name)
        if name.startswith('usr/src/') and (not remove_driver or not name.startswith(f'usr/src/excalibur-wmi-{VERSION}/')):
            keep[name] = expected
        elif target.exists():
            if digest(target) != expected:
                raise ValueError(f'Modified file preserved; uninstall stopped: {target}')
            remove.append(target)
    if check:
        return
    for target in remove:
        target.unlink()
    manifest = safe_path(root, MANIFEST)
    if keep:
        manifest.write_text(''.join(f'{value}  {name}\n' for name, value in sorted(keep.items())))
    else:
        manifest.unlink()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['check', 'install', 'uninstall', 'check-uninstall'])
    parser.add_argument('--stage', type=Path)
    parser.add_argument('--root', type=Path, default=Path('/'), help='Isolated test DESTDIR; no hardware actions')
    parser.add_argument('--remove-driver', action='store_true')
    args = parser.parse_args()
    root = args.root.absolute()
    if root.resolve() != root:
        parser.error('DESTDIR must be canonical and may not contain symlink/traversal components')
    if root == Path('/') and os.geteuid() != 0:
        parser.error('System deployment requires root; use the ordinary-user installer')
    if args.action in ('check', 'install'):
        if not args.stage:
            parser.error('--stage is required')
        install(args.stage.absolute(), root, args.action == 'check')
    else:
        uninstall(root, args.action == 'check-uninstall', args.remove_driver)


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError) as error:
        raise SystemExit(str(error))
