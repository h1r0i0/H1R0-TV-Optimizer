# Adaptive Android compatibility — stage 1

Priority device: Xiaomi Mi Box S first generation (MDZ-22-AB / MIBOX4). Actual firmware is still unknown. Android TV versions 5–16 are a research target, not a support guarantee.

`AndroidCapabilities.CollectAsync(Device, CancellationToken)` uses the selected, authorized ADB transport. No writes. It returns SDK, model, fingerprint, Android user, read evidence and a HOME resolver method (`CmdPackage`, `Pm`, `Unknown`). It verifies that the fingerprint/user did not change during the scan. Missing identity is not proof of compatibility. A transport ID pins a running ADB server connection, not a cloned-device identity.

Evidence:
- ObservedRead: a narrowly defined read returned expected data.
- AdvertisedOnly: help text lists command syntax, not permission or safety.
- Unknown: no reliable evidence; this is not a negative support assertion.

Capability names: android-tv, package-inventory, home-resolver, package-disable-syntax, package-default-state-syntax, home-selection-syntax, home-role-read, home-role-selection-syntax, private-dns-mode-read.

Integration contract for Codex: consume the snapshot for diagnostics and UI, select read adapters by observed method, and maintain strict per-operation identity, state, rollback and protection checks. No system package disable, DNS write or HOME replacement based on capability evidence alone. Unrecognized or missing evidence must remain visible as unknown. Do not retain snapshots across reconnect, firmware/user changes or ADB replacement. Do not attempt arbitrary command strings from the AI, user or firmware output.

Next: additional legacy read adapters; matrix of real Android TV images; use the existing exact firmware catalog only for verified mutation rules. Mi Box Android 9/12 must be tested separately. The current launcher APK minSdk is 26; support for Android 5–7 cannot be claimed. Firmware flashing remains hardware-specific. Unit tests are not physical tests, no release approval.

Previous combined CI: Windows 48/48; emulator ordinary launcher, D-pad and rollback passed, permanent HOME after reboot failed (stock state returned to 0). This module does not claim to fix reboot persistence.
