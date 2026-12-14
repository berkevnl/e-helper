# Separate Excalibur kernel module

Source: https://github.com/thekayrasari/excalibur
Reviewed revision: ec785aecc0c191c03e580b369542209517a432e2
Source excalibur.c SHA256: 200017cfeabc3345439cb97c28c4db1d422a6beeddb72db06413ffc9629b5737

The C file, Makefile, DKMS configuration and original LICENSE are preserved.
C source declares GPL-2.0-or-later while repository LICENSE is MIT; both original
notices remain intact. This module is separate from the C#/Avalonia application.

Prepared and compiled for the running normal Arch kernel 7.3.8-arch1-1.
The binary is unsigned; the running kernel reports sig_enforce=N, lockdown=none.
It must not be force-loaded into a different kernel or the CachyOS EAC entry.

From the repository root, preflight without changing anything:

```sh
bash linux/install.sh --check
```

Install the application and module from the repository root, using a regular user terminal:

```sh
bash linux/install.sh
```

The installer registers DKMS for the running kernel, installs only the narrow
Excalibur access policy, explicitly loads the module, and verifies LED/hwmon
interfaces. It preserves differing existing source or policy files instead of
overwriting them. No unrelated packages, Python control panel, boot configuration,
firmware settings, Secure Boot keys or thermal controls are changed. It refuses
EAC/signature-enforced/lockdown kernels rather than bypassing their restrictions.
Module probe may initialize LED state; no profile, RGB or fan target is explicitly
applied by the installer.

After group membership is updated, use `newgrp e-helper` in your user terminal
(or log out/in), then run `out/gui/e-helper` normally, without sudo.
