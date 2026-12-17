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
        for name in module.SETUP_FILES:
            self.put(self.stage, 'usr/lib/e-helper/setup/' + name, 'root helper fixture')
        for name in module.DRIVER_FILES:
            self.put(self.stage, f'usr/src/excalibur-wmi-{module.VERSION}/' + name, 'driver fixture')
        for name in ['usr/lib/e-helper/grant-driver-access', 'usr/lib/udev/rules.d/90-e-helper.rules', 'usr/lib/sysusers.d/e-helper.conf']:
            self.put(self.stage, name, 'policy fixture')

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

    def test_hardlinked_destination_stops_install_before_mutation(self):
        module.install(self.stage, self.root)
        target = self.root / 'usr/bin/e-helper'
        alias = self.base / 'outside-file'
        os.link(target, alias)
        before = (self.root / module.MANIFEST).read_bytes()
        self.put(self.stage, 'usr/bin/e-helper-cli', 'updated')
        with self.assertRaisesRegex(ValueError, 'Hardlinked target'):
            module.install(self.stage, self.root)
        self.assertEqual(alias.read_text(), 'first')
        self.assertEqual((self.root / 'usr/bin/e-helper-cli').read_text(), 'first')
        self.assertEqual((self.root / module.MANIFEST).read_bytes(), before)

    def test_hardlinked_manifest_stops_uninstall_before_mutation(self):
        module.install(self.stage, self.root)
        manifest = self.root / module.MANIFEST
        alias = self.base / 'outside-manifest'
        os.link(manifest, alias)
        before = alias.read_bytes()
        with self.assertRaisesRegex(ValueError, 'Hardlinked target'):
            module.uninstall(self.root)
        self.assertEqual(alias.read_bytes(), before)
        self.assertTrue((self.root / 'usr/bin/e-helper').exists())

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

    def test_snapshot_is_independent_of_later_repo_or_stage_changes(self):
        frozen = self.base / 'frozen'
        module.snapshot(self.stage, frozen, module.payload_digest(self.stage))
        self.put(self.stage, 'usr/lib/e-helper/setup/install-excalibur.sh', 'changed after freeze')
        self.assertEqual((frozen / 'usr/lib/e-helper/setup/install-excalibur.sh').read_text(), 'root helper fixture')
        module.inventory(frozen)

    def test_snapshot_rejects_payload_changed_after_hashing(self):
        expected = module.payload_digest(self.stage)
        self.put(self.stage, f'usr/src/excalibur-wmi-{module.VERSION}/excalibur.c', 'replaced source')
        with self.assertRaises(ValueError):
            module.snapshot(self.stage, self.base / 'frozen', expected)

    def test_snapshot_rejects_symlinks_hardlinks_and_special_files(self):
        source = self.stage / 'usr/lib/e-helper/setup/install-excalibur.sh'
        expected = module.payload_digest(self.stage)
        source.unlink(); source.symlink_to('/etc/passwd')
        with self.assertRaises((ValueError, OSError)):
            module.snapshot(self.stage, self.base / 'frozen-link', expected)
        source.unlink(); source.write_text('root helper fixture'); source.chmod(0o644)
        os.link(source, self.base / 'alias')
        with self.assertRaises((ValueError, OSError)):
            module.snapshot(self.stage, self.base / 'frozen-hardlink', expected)
        (self.base / 'alias').unlink()
        os.mkfifo(self.stage / 'fifo')
        with self.assertRaises((ValueError, OSError)):
            module.snapshot(self.stage, self.base / 'frozen-fifo', expected)

    def test_root_helpers_and_driver_are_required(self):
        missing = self.stage / 'usr/lib/e-helper/setup/refresh-access.sh'
        missing.unlink()
        with self.assertRaises(ValueError):
            module.inventory(self.stage)

    def test_private_admin_umask_does_not_make_gui_root_only(self):
        previous = os.umask(0o077)
        try:
            module.install(self.stage, self.root)
        finally:
            os.umask(previous)
        self.assertEqual((self.root / 'usr/lib/e-helper/gui').stat().st_mode & 0o777, 0o755)
        self.assertEqual((self.root / 'usr/lib/e-helper/gui/e-helper.dll').stat().st_mode & 0o777, 0o644)

    def test_build_privacy_and_dependency_gates(self):
        import xml.etree.ElementTree as ET
        props = ET.parse(BASE / 'Directory.Build.props').getroot()
        self.assertEqual(props.find('.//RestorePackagesWithLockFile').text, 'true')
        mapping = ET.parse(BASE / 'NuGet.Config').find('packageSourceMapping/packageSource')
        self.assertEqual(mapping.get('key'), 'nuget.org')
        self.assertEqual(mapping.find('package').get('pattern'), '*')
        self.assertIn('export AVALONIA_TELEMETRY_OPTOUT=1', (BASE / 'install.sh').read_text())
        pkg = (BASE / 'packaging/arch/PKGBUILD').read_text()
        self.assertEqual(pkg.count('export AVALONIA_TELEMETRY_OPTOUT=1'), 2)
        ci = (BASE.parent / '.github/workflows/linux.yml').read_text()
        self.assertIn('timeout-minutes: 20', ci)
        self.assertIn('AVALONIA_TELEMETRY_OPTOUT: "1"', ci)
        self.assertIn('--locked-mode', ci)
        for directory in ['src/EHelper.Avalonia', 'src/EHelper.Cli', 'src/EHelper.Linux', 'src/EHelper.Shared', 'tests/EHelper.Tests']:
            self.assertTrue((BASE / directory / 'packages.lock.json').is_file())

    def test_archive_exports_only_git_tree_with_actual_checksum(self):
        import shutil, tarfile
        repository = self.base / 'git-source'
        scripts = repository / 'linux/packaging/arch'
        scripts.mkdir(parents=True)
        shutil.copy2(BASE / 'packaging/arch/source-archive.sh', scripts / 'source-archive.sh')
        (repository / 'tracked.txt').write_text('public source')
        (repository / '.env').write_text('NOT_REAL_SECRET=must-not-export')
        (repository / '.ssh').mkdir()
        (repository / '.ssh/id_fixture').write_text('not a real key; must-not-export')
        subprocess.run(['git', 'init', '-q', str(repository)], check=True)
        subprocess.run(['git', '-C', str(repository), 'add', 'tracked.txt'], check=True)
        tree = subprocess.check_output(['git', '-C', str(repository), 'write-tree'], text=True).strip()
        subprocess.run(['bash', str(scripts / 'source-archive.sh'), tree], check=True, capture_output=True)
        archive = scripts / 'e-helper-linux-0.1.0.tar.gz'
        with tarfile.open(archive) as source:
            names = [member.name for member in source.getmembers() if member.isfile()]
        self.assertEqual(names, ['e-helper-linux-0.1.0/tracked.txt'])
        expected = archive.with_suffix(archive.suffix + '.sha256').read_text().strip()
        self.assertEqual(expected, hashlib.sha256(archive.read_bytes()).hexdigest())
        result = subprocess.run(['bash', '-c', 'startdir=$1; source "$2"; printf "%s" "${sha256sums[0]}"',
                                 'checksum-test', str(scripts), str(BASE / 'packaging/arch/PKGBUILD')],
                                check=True, capture_output=True, text=True)
        self.assertEqual(result.stdout, expected)
        self.assertNotIn("sha256sums=('SKIP')", (BASE / 'packaging/arch/PKGBUILD').read_text())

    def test_same_version_changed_kernel_source_requires_activation(self):
        script = str(BASE / 'drivers/activate-excalibur.sh')
        for reload, expected in [('0', 'pending'), ('1', 'reload')]:
            result = subprocess.run(['bash', '-c', 'source "$1"; activation_action 1 1.0.1 1.0.1 "$2" 0',
                                     'activation-test', script, reload], capture_output=True, text=True, check=True)
            self.assertEqual(result.stdout.strip(), expected)

    def test_root_install_uses_only_the_frozen_payload(self):
        root_script = (BASE / 'scripts/install-system.sh').read_text()
        self.assertIn('--expected-digest "$payload_hash"', root_script)
        self.assertIn('bash "$setup/install-excalibur.sh" --install --payload "$payload"', root_script)
        self.assertNotIn('bash "$base/drivers/install-excalibur.sh"', root_script)
        driver = (BASE / 'drivers/install-excalibur.sh').read_text()
        self.assertNotIn('$project/packaging/', driver)
        self.assertNotIn('install -Dm644 -o root -g root "$source_dir/', driver)
        refresh = (BASE / 'scripts/system/refresh-access.sh').read_text()
        self.assertNotIn('$base/packaging/', refresh)
        wrapper = (BASE / 'uninstall.sh').read_text()
        self.assertIn('/usr/lib/e-helper/setup/uninstall.sh', wrapper)

    def test_scripts_have_valid_syntax(self):
        for script in [BASE / 'install.sh', BASE / 'uninstall.sh', *BASE.glob('scripts/*.sh'), *BASE.glob('scripts/system/*.sh'), *BASE.glob('drivers/*.sh'), BASE / 'packaging/arch/PKGBUILD', BASE / 'packaging/arch/e-helper-linux.install']:
            subprocess.run(['bash', '-n', str(script)], check=True)
        subprocess.run(['sh', '-n', str(BASE / 'packaging/udev/grant-driver-access')], check=True)


if __name__ == '__main__':
    unittest.main(verbosity=2)
