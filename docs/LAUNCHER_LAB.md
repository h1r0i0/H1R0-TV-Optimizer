# Launcher: isolated HOME experiment

Branch chatgpt/launcher-home-fix is reserved for ChatGPT. The existing normal
application guards remain intact. Codex can continue independent work in main.

Prior SDK probes showed that Android can accept the HOME selection yet still
resolve the priority-2 stock activity over H1R0's priority-0 activity. Repeated
testing of similar images without changing this variable did not solve it.
Public reports describe temporary package disabling as one possible route:
https://github.com/Gathin23/cleanyourtv/blob/main/docs/TROUBLESHOOTING.md
https://tvbloat.com/android-tv-launcher-replacement/

This is not a validated fix on a physical TV. The experiment is explicitly
limited to the GitHub-hosted disposable API 36 emulator, exact fingerprint,
user 0, and exact known stock component. It checks the replacement is visible
before making a change, records the original enabled state, temporarily
disables the stock package for that user only, verifies actual HOME from
Settings, and restores the exact state and original HOME even on failure.
No package is uninstalled, no partition is changed, and no production
permission/allowlist has been expanded.

A positive result would establish a technical path for this image only.
Before considering support on real TVs, test dependencies, HDMI, settings,
remote, reboot, connectivity, recovery and owner consent per firmware.
If stock must remain enabled, continue to offer normal app launch and
native default-HOME selection only when supported; do not call that a
successful replacement.

CI result: not yet verified.
