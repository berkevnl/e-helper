#!/usr/bin/env python3
"""Filesystem/privilege-boundary regressions using isolated, unprivileged roots."""
import hashlib
import importlib.util
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

BASE = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('install_files', BASE / 'scripts/install_files.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class InstallationTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.base = Path(self.temporary.name)
        self.root = self.base / 'root'
        self.stage = self.base / 'stage'
        self.root.mkdir()
        self.stage.mkdir()
        for name in ['usr/bin/e-helper', 'usr/bin/e-helper-cli',
                     'usr/lib/e-helper/gui/e-helper.dll', 'usr/lib/e-helper/cli/e-helper-cli.dll']:
            self.put(self.stage, name, 'first')

    def put(self, root, name, value):
        path = root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(value)
        path.chmod(0o644)
        return path

    def test_install_update_uninstall_preserves_unmanaged_files(self):
        module.install(self.stage, self.root)
        extra = self.put(self.root, 'usr/lib/e-helper/gui/user-file', 'personal')
        self.put(self.stage, 'usr/bin/e-helper', 'second')
        module.install(self.stage, self.root)
        self.assertEqual((self.root / 'usr/bin/e-helper').read_text(), 'second')
        module.uninstall(self.root)
        self.assertEqual(extra.read_text(), 'personal')
        self.assertFalse((self.root / 'usr/bin/e-helper').exists())

    def test_preflight_is_read_only(self):
        module.install(self.stage, self.root, check=True)
        self.assertEqual(list(self.root.iterdir()), [])

    def test_modified_managed_file_stops_all_writes(self):
        module.install(self.stage, self.root)
        changed = self.put(self.root, 'usr/bin/e-helper', 'personal')
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)
        with self.assertRaises(ValueError):
            module.uninstall(self.root)
        self.assertEqual(changed.read_text(), 'personal')
        self.assertTrue((self.root / 'usr/bin/e-helper-cli').exists())

    def test_existing_unmanaged_file_is_not_overwritten(self):
        self.put(self.root, 'usr/bin/e-helper', 'other installation')
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)

    def test_symlink_payload_is_rejected(self):
        (self.stage / 'usr/bin/e-helper').unlink()
        (self.stage / 'usr/bin/e-helper').symlink_to('/etc/passwd')
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)

    def test_symlink_payload_directory_is_rejected(self):
        (self.stage / 'usr/link').symlink_to('/etc', target_is_directory=True)
        with self.assertRaises(ValueError):
            module.inventory(self.stage)

    def test_symlink_destination_and_parent_are_rejected(self):
        outside = self.base / 'outside'
        outside.mkdir()
        (self.root / 'usr').symlink_to(outside, target_is_directory=True)
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)
        self.assertEqual(list(outside.iterdir()), [])

    def test_unsafe_manifest_cannot_remove_outside_allowlist(self):
        self.put(self.root, module.MANIFEST, '0' * 64 + '  etc/sudoers\n')
        with self.assertRaises(ValueError):
            module.uninstall(self.root)

    def test_manifest_symlink_is_rejected(self):
        manifest = self.root / module.MANIFEST
        manifest.parent.mkdir(parents=True)
        manifest.symlink_to(self.base / 'outside')
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)

    def test_unapproved_payload_and_path_traversal_are_rejected(self):
        self.put(self.stage, 'etc/sudoers', 'not allowed')
        with self.assertRaises(ValueError):
            module.inventory(self.stage)
        for name in ['../etc/passwd', '/etc/passwd', 'usr/bin/../../etc/passwd', 'usr//bin/e-helper']:
            self.assertFalse(module.allowed(name))

    def test_special_file_hardlink_and_setuid_are_rejected(self):
        path = self.stage / 'usr/bin/e-helper'
        path.chmod(0o4755)
        with self.assertRaises(ValueError):
            module.inventory(self.stage)
        path.chmod(0o644)
        os.link(path, self.stage / 'usr/bin/another')
        with self.assertRaises(ValueError):
            module.inventory(self.stage)
        (self.stage / 'usr/bin/another').unlink()
        os.mkfifo(self.stage / 'usr/bin/fifo')
        with self.assertRaises(ValueError):
            module.inventory(self.stage)

    def test_stale_library_pruned_but_dkms_source_preserved(self):
        self.put(self.stage, 'usr/lib/e-helper/gui/stale.dll', 'old')
        driver = f'usr/src/excalibur-wmi-{module.VERSION}/excalibur.c'
        self.put(self.stage, driver, 'driver')
        module.install(self.stage, self.root)
        (self.stage / 'usr/lib/e-helper/gui/stale.dll').unlink()
        module.uninstall(self.root)
        self.assertTrue((self.root / driver).exists())
        module.uninstall(self.root, remove_driver=True)
        self.assertFalse((self.root / driver).exists())

    def test_update_removes_only_unmodified_stale_library(self):
        self.put(self.stage, 'usr/lib/e-helper/gui/stale.dll', 'old')
        module.install(self.stage, self.root)
        (self.stage / 'usr/lib/e-helper/gui/stale.dll').unlink()
        module.install(self.stage, self.root)
        self.assertFalse((self.root / 'usr/lib/e-helper/gui/stale.dll').exists())

    def test_legacy_driver_manifest_is_readable_without_overwriting_source(self):
        source = self.put(self.root, 'usr/src/excalibur-wmi-1.0.0/excalibur.c', 'legacy')
        self.put(self.root, module.MANIFEST, hashlib.sha256(b'legacy').hexdigest() + '  usr/src/excalibur-wmi-1.0.0/excalibur.c\n')
        module.install(self.stage, self.root)
        self.assertEqual(source.read_text(), 'legacy')

    def test_remove_driver_never_removes_legacy_registration_sources(self):
        source = self.put(self.root, 'usr/src/excalibur-wmi-1.0.0/excalibur.c', 'legacy')
        self.put(self.root, module.MANIFEST, hashlib.sha256(b'legacy').hexdigest() + '  usr/src/excalibur-wmi-1.0.0/excalibur.c\n')
        module.uninstall(self.root, remove_driver=True)
        self.assertEqual(source.read_text(), 'legacy')

    def test_destdir_traversal_is_rejected_by_cli(self):
        result = subprocess.run(['python3', str(BASE / 'scripts/install_files.py'), 'check',
                                 '--stage', str(self.stage), '--root', str(self.root) + '/..'],
                                capture_output=True, text=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('canonical', result.stderr)

    def test_upstream_ui_layout_comparison_is_manual_only(self):
        repository = BASE.parent
        for name in ['linux/install.sh', '.github/workflows/linux.yml', 'linux/packaging/arch/PKGBUILD']:
            self.assertNotIn('verify-ui-layout.py', (repository / name).read_text(), name)
        self.assertTrue((BASE / 'scripts/verify-ui-layout.py').is_file())

    def test_exact_legacy_helpers_upgrade_with_stale_or_missing_manifest(self):
        helper = 'usr/lib/e-helper/grant-driver-access'
        for fixture in (BASE / 'tests/fixtures').glob('grant-driver-access.*'):
            content = fixture.read_text()
            self.assertIn(hashlib.sha256(content.encode()).hexdigest(), module.LEGACY_HASHES[helper])
            for manifest in (False, True):
                with self.subTest(fixture=fixture.name, manifest=manifest):
                    self.put(self.stage, helper, 'new helper')
                    self.put(self.root, helper, content)
                    manifest_path = self.root / module.MANIFEST
                    if manifest:
                        self.put(self.root, module.MANIFEST, '0' * 64 + '  ' + helper + '\n')
                    elif manifest_path.exists():
                        manifest_path.unlink()
                    module.install(self.stage, self.root)
                    self.assertEqual((self.root / helper).read_text(), 'new helper')
                    self.assertEqual(module.read_manifest(self.root)[helper], hashlib.sha256(b'new helper').hexdigest())

    def test_modified_legacy_helper_is_still_preserved(self):
        helper = 'usr/lib/e-helper/grant-driver-access'
        original = (BASE / 'tests/fixtures/grant-driver-access.uid-v1').read_text()
        modified = original + '# local administrator change\n'
        self.put(self.stage, helper, 'new helper')
        self.put(self.root, helper, modified)
        self.put(self.root, module.MANIFEST, '0' * 64 + '  ' + helper + '\n')
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)
        self.assertEqual((self.root / helper).read_text(), modified)
        self.assertFalse((self.root / 'usr/bin/e-helper').exists())

    def test_legacy_exception_never_applies_to_other_paths(self):
        content = (BASE / 'tests/fixtures/grant-driver-access.uid-v1').read_text()
        self.put(self.root, 'usr/bin/e-helper', content)
        with self.assertRaises(ValueError):
            module.install(self.stage, self.root)

    def test_module_activation_is_opt_in_and_idempotent(self):
        script = str(BASE / 'drivers/activate-excalibur.sh')
        for loaded, running, reload, expected in [
            ('0', '', '0', 'load'), ('0', '', '1', 'load'),
            ('1', '1.0.1', '0', 'keep'), ('1', '1.0.1', '1', 'keep'),
            ('1', '', '0', 'pending'), ('1', '1.0.0', '0', 'pending'),
            ('1', '', '1', 'reload'), ('1', '1.0.0', '1', 'reload'),
        ]:
            with self.subTest(loaded=loaded, running=running, reload=reload):
                result = subprocess.run(['bash', '-c', 'source "$1"; activation_action "$2" "$3" "$4" "$5"',
                                         'activation-test', script, loaded, running, '1.0.1', reload],
                                        check=True, capture_output=True, text=True)
                self.assertEqual(result.stdout.strip(), expected)

    def test_invalid_activation_flags_are_rejected_without_commands(self):
        script = str(BASE / 'drivers/activate-excalibur.sh')
        result = subprocess.run(['bash', '-c', 'source "$1"; activation_action 1 old 1.0.1 force',
                                 'activation-test', script], capture_output=True, text=True)
        self.assertEqual(result.returncode, 2)
        self.assertEqual(result.stdout, '')

    def test_reload_requires_install_mode_and_help_is_side_effect_free(self):
        for arguments in [['--check', '--reload-driver'], ['--build-only', '--reload-driver'], ['--check', '--build-only']]:
            result = subprocess.run(['bash', str(BASE / 'install.sh'), *arguments], capture_output=True, text=True)
            self.assertEqual(result.returncode, 2)
        result = subprocess.run(['bash', str(BASE / 'install.sh'), '--help'], capture_output=True, text=True, check=True)
        self.assertIn('--reload-driver', result.stdout)

    def test_deprecated_dkms_clean_directive_removed(self):
        self.assertNotRegex((BASE / 'drivers/excalibur/dkms.conf').read_text(), r'(?m)^CLEAN=')

    def test_staging_uses_explicit_fresh_publish_directory(self):
        published = self.base / 'published'
        for directory, name in [('gui', 'e-helper.dll'), ('cli', 'e-helper-cli.dll')]:
            self.put(published, directory + '/' + name, 'fresh build')
        destination = self.base / 'staged'
        subprocess.run(['bash', str(BASE / 'scripts/stage-install.sh'), str(destination), str(published)], check=True)
        module.inventory(destination)
        self.assertEqual((destination / 'usr/lib/e-helper/gui/e-helper.dll').read_text(), 'fresh build')
        self.assertEqual((destination / 'usr/lib/e-helper/cli/e-helper-cli.dll').read_text(), 'fresh build')

    def test_scripts_have_valid_syntax(self):
        for script in [BASE / 'install.sh', BASE / 'uninstall.sh', *BASE.glob('scripts/*.sh'), *BASE.glob('drivers/*.sh'), BASE / 'packaging/arch/PKGBUILD', BASE / 'packaging/arch/e-helper-linux.install']:
            subprocess.run(['bash', '-n', str(script)], check=True)
        subprocess.run(['sh', '-n', str(BASE / 'packaging/udev/grant-driver-access')], check=True)


if __name__ == '__main__':
    unittest.main(verbosity=2)
