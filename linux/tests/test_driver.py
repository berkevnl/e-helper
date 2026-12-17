#!/usr/bin/env python3
"""Compile actual driver routines against pthread/mock WMI for concurrency tests."""
from pathlib import Path
import re
import subprocess
import tempfile

base = Path(__file__).resolve().parents[1]
source = (base / 'drivers/excalibur/excalibur.c').read_text()
functions = ['excalibur_set', 'excalibur_query', 'excalibur_commit_zone', 'lcdev_to_drv',
             'lcdev_to_zone', 'excalibur_kbd_brightness_get', 'excalibur_kbd_brightness_set', 'excalibur_decode_fanspeed',
             'excalibur_hwmon_read', 'excalibur_hwmon_write']
with tempfile.TemporaryDirectory() as name:
    directory = Path(name)
    types = re.findall(r'^#define EXCALIBUR_.*$', source, re.M)
    for struct in ['excalibur_wmi_args', 'excalibur_zone', 'excalibur_wmi_data']:
        types.append(re.search(r'^struct ' + struct + r' \{.*?^\};', source, re.M | re.S)[0])
    for enum in ['excalibur_power_plan']:
        types.append(re.search(r'^enum ' + enum + r' \{.*?^\};', source, re.M | re.S)[0])
    types.append('static DEFINE_MUTEX(excalibur_mailbox_lock);')
    (directory / 'driver_types.h').write_text('\n'.join(types))
    bodies = []
    for function in functions:
        bodies.append(re.search(r'^static [^\n]*\b' + function + r'\(.*?^\}', source, re.M | re.S)[0])
    (directory / 'driver_functions.h').write_text('\n'.join(bodies))
    output = directory / 'transactions'
    subprocess.run(['cc', '-std=gnu11', '-Wall', '-Wextra', '-Werror', '-pthread', '-I', name,
                    str(base / 'tests/driver_transactions.c'), '-o', str(output)], check=True)
    subprocess.run([str(output)], check=True, timeout=20, cwd=directory)
# Ensure the model match cannot silently inherit a substring or guessed quirk.
assert 'DMI_MATCH(' not in source
assert 'DMI_EXACT_MATCH(DMI_BIOS_VERSION, "CP231")' in source
assert 'return -ENODEV;' in source
assert 'brightness_set =' not in source
assert 'brightness_set_blocking =' in source
print('PASS: CP231 exact DMI entry, unknown-model refusal and sleepable LED callbacks')

dmi = source[source.index('static const struct dmi_system_id excalibur_dmi_list'):source.index(' * WMI low-level helpers')]
assert dmi.count('DMI_EXACT_MATCH(DMI_PRODUCT_NAME') == 3
assert all(model not in dmi for model in ['G650', 'G750', 'G670', 'G900', 'G911'])
print('PASS: packaged and direct-install driver share the same three model/BIOS entries')
