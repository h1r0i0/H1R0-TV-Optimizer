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

CI result: PASS (isolated shell experiment, exact HOME key and rollback):
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49275890703
Windows CI: 26/26, packaging and installation passed:
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49275890599

## Application integration

The application now uses the existing HomeSwitcher transaction, with a
stock enabled-state snapshot and pending marker persisted before mutation.
Isolation is limited to emulator-5554, user 0, the exact fingerprint,
ro.kernel.qemu=1 and the known stock component. The original package is
never uninstalled. Native selection remains guarded. Physical-device
isolation is not enabled.

A failed activation attempts immediate rollback; an incomplete record is
retried on reconnect/poll of the selected emulator or on preview.
An explicit restore writes a pending record before returning stock.
No automatic restore is possible while ADB is unavailable or the PC is off.

The integration test now exercises the C# implementation, exact stock
state, actual HOME from Settings, service restart with a simulated
interrupted journal, real emulator reboot and recovery. The isolated
shell probe is retained as historical evidence; regular CI runs the full
integration instead. First integrated CI:
- Windows build and 30/30 tests passed: https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49278399984
- Android TV: initial switch, D-pad and interrupted-journal restoration passed.
  Reboot assertion failed at Program.cs:96; diagnostics showed FallbackHome
  and the stock HOME candidate again. The failure does not establish the
  exact package-state transition or when Android finished unlocking:
  https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49278400057
- Follow-up: wait for a changed boot ID, completed boot and RUNNING_UNLOCKED
  (the latter is used in AOSP CTS), then capture package state and resolver.
  Verify HOME from Settings, attempt rollback even on failure, preserve
  any incomplete journal, and do not turn a persistence failure into a pass.
  Windows poll recovery is rate-limited instead of suppressed permanently.
  New CI results are not yet available.

AOSP CTS readiness reference:
https://android.googlesource.com/platform/cts/+/f7679a054c594286f0b2692e69a2d7ebe2831685/tests/tests/content/src/android/content/pm/cts/PackageManagerShellCommandTest.java

This branch includes the main snapshot ebd68dd (Codex batch optimization,
diagnostics, recovery). No changes are pushed to main by this integration.
Physical HDMI and remote hardware remain unverified.

## Response to independent audit (main 8469b60)

- Normal Windows Core no longer compiles the stock-disable command. Only the disposable Android TV integration run explicitly builds with H1R0HomeLab=true. The standard test suite asserts isolation is disabled. Production packages must never use this property.
- APK install shares the recovery lock, rejects installation while a HOME record exists, and activation revalidates the installed APK immediately before isolation.
- Pending recovery retry was already corrected in ef2cfba. Unlocked reboot diagnostics and rollback were added there as well.
- Explicit role vs resolver restoration, transport binding, external-role change before rollback, cross-module pending-state protection and actual interruption injection remain open audit findings. No release approval or physical-TV enablement.
- Next CI results not yet known.

## Role audit follow-up

The resolver and the explicit HOME role are now separate checks. The lab
requires a single original holder matching the stock package before any
mutation; implicit/empty or unparseable roles are rejected, not rewritten.
The original holder is persisted and checked during activation and rollback.
An externally selected third HOME is rejected before changing stock state.
Legacy records without role evidence require manual review. A parser test
covers distinct users, empty and ambiguous role output. New CI is pending.
This is not complete role-state restoration for all firmware: fallback
policy, transport identity and cross-module pending-state safety remain
review items. No physical-device isolation or release approval.

## ADB transport and reboot follow-up

HOME transactions bind an authorized transport_id, use -t without serial
fallback, and reject stale previews. Fake-ADB tests cover disconnect and
ambiguous IDs. Server restarts and clone identity are still open.
The previous unlocked reboot CI confirmed stock state=0, not 3; the
independent rollback succeeded. Persistence is NOT confirmed. Do not
re-disable stock on boot merely to pass. See:
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49280257336
Windows isolation-gate CI passed 31/31:
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49280688849
Codex network test additions in main are independent of the HOME test
insertion. The branch remains separate and does not overwrite main.
Legacy laboratory journal recovery and cross-module pending guards remain open.

## Startup and timeout follow-up

Windows at 5d45dc9 passed 34/34. Android CI at that SHA failed during
read-only startup model lookup (exit 255), before the launcher integration
ran. e3688d4 failed at the third preview on a 15-second ADB timeout.
Startup now waits for user unlock and retries bounded read-only probes;
cold Activity Manager starts have a 45-second deadline. No mutation is
retried automatically. HOME persistence remains a failing requirement,
not a skipped test. New CI is pending.
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49281662294
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49281193243

## Combined integration and additional identity guard

Merged main 9e5372e into the launcher branch (36e17b9), preserving Codex
network, OTA, optimization and tests plus the HOME changes. Main unchanged.
The startup edit at 512c8f7 accidentally expanded a JavaScript replacement
metasequence into duplicate shell fragments, causing a bash syntax failure.
Reconstructed the script from 5d45dc9 with literal replacements and added
an early bash -n check for each emulator script.

HOME previews and recovery now also persist a SHA-256 binding to the
selected user's shell-visible Android ID; the raw ID is not logged or saved.
Unknown, changed or legacy missing identity blocks the mutation. This is
an additional check for fresh instances, NOT clone-proof attestation or
proof of ADB server continuity. Android ID may change after resets and
may be identical on a cloned data partition. Legacy records must be kept
for manual review, not silently deleted or migrated. Physical-device
isolation and release approval remain blocked. New CI pending.
Reference: https://developer.android.com/reference/android/provider/Settings.Secure#ANDROID_ID

## Combined DNS/AI/dashboard integration and coordination

Merged main 334d77b (DNS, AI, app timing and dashboard) into the launcher
branch. The 38/38 Windows result at d8979f4 and 37/37 main result at
f0a6269 are separate; the combined revision needs fresh testing.
Android at d8979f4 timed out at the second preview with am start -W.
HOME now starts activities once without -W and polls the exact resumed
component, including resolved Settings before the HOME key. No retry of
mutation; failure remains failure. New package mutations are blocked when
there is a HOME journal in the production sibling home directory, including
legacy/unreadable records; HOME activation and APK installation also check
pending DNS and package recovery. Explicit rollback remains available.
The cross-module guard is intentionally conservative. The test-only HOME
folder may differ; production modules share the existing recovery.db/home
layout. Durable clone identity, legacy migration and reboot persistence
remain unverified. No changes to main or stable release.

## CI at 55eea7c

Windows passed 44/44 and package checks. Android passed discovery, profile review,
package restoration and two D-pad checks, then failed to make the second
preview the resumed activity. The previous am start -W timeout has changed
into an explicit foreground failure; it is not a successful HOME fix.
https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49292751008

## Combined handoff and ordinary app path

Merged Codex main c04d8e1 into this integration branch, retaining the exact
shared journal/catalog changes and new privacy/OTA/reconnect work. Prior
Windows results: 46/46 (d2876a8), 41/41 (9e279da). The latter is the internal
Codex package SHA, not the merged build.
Android CI 49294583346 passed interrupted-journal recovery, then failed
third preview. Final activity and window were the stock launcher's
ShowDialogsActivity; this is a foreground blocker, not a proven root cause
of the earlier reboot reset. No automatic dismissal or hidden bypass.
Foreground reporting now lists canonical resumed components, rejects an
ambiguous match and identifies a visible system dialog for the user.
A separate ordinary H1R0 app preview verifies the bundled installed APK,
uses LEANBACK_LAUNCHER, verifies the actual activity, and compares the native
HOME resolver before and after without writing HOME settings. It does not
require an emulator-only HOME mutation profile. First-generation Mi Box S
can use this path only after authorized installation and actual device checks.
Integration test checks unchanged HOME and no new recovery journal. No
physical device test performed; no release approval.

## Separate standard and experimental Android TV CI

Default pushes now run two independent jobs with a fresh AVD each.
The standard job compiles without H1R0HomeLab, checks real discovery,
package rollback, ordinary app launch and D-pad, then asserts the exact
stock-priority refusal, unchanged role/package/resolver, no journal and
actual native HOME key. The lab job compiles explicitly with the flag and
retains the complete earlier activation/reboot/recovery test. No skip,
continue-on-error or persistence assertion weakening. A lab failure remains
visible and blocks a claim of persistent HOME support. Probe dispatches
continue to run only the selected image probes. Standard results do not
certify the lab or physical hardware.

## Launcher wallpaper budget (Mi Box S priority)

Both existing and newly selected wallpapers now use a bounds-first decode,
power-of-two downsampling, a 1280px edge for low-RAM / <=128MiB app heaps
and 1920px otherwise, RGB_565 preference and an actual decoded allocation
check. Inputs above 100M pixels or 32768px per edge are rejected. Corrupted
or unallocatable stored art falls back to the normal background; failed
imports preserve the existing file. Pure Java limit tests run before APK
packaging. This limits bitmap allocation, not total launcher memory; actual
RAM, responsiveness and image-decoder behavior still need physical testing.
No HOME or system setting change, no universal engine change.

## Lite launcher default for every supported device

Default no wallpaper, no decoded app icons/banners, two rows per page (4–10
app cards), cached labels for one enumeration and sorting. Focus, favorites,
recents and hidden apps remain available; all apps are reachable by page.
On stop, detach wallpaper and view tree; do not keep an app-list cache,
force GC or start a resident helper. Optional wallpaper needs explicit opt-in
(import or settings) and is capped at 640px on low-RAM / <=128MiB heaps,
960px otherwise, with the existing allocation verification. Memory pressure
suppresses optional wallpapers for the current Activity instance. Pure
Java tests cover page bounds and bitmap limits. These are design limits,
not measured total PSS or proof of operation on all TV models. Physical
MDZ-22-AB RAM/latency tests and legacy APK compatibility remain open.

Standard emulator CI now logs three-sample median process PSS in MiB while
the launcher is foreground and after returning to native HOME. Missing,
ambiguous, zero or timed-out samples are reported as unavailable. This is
observational, not a hard RAM gate or a device-wide free-memory metric.
Use identical AVD/image, app inventory, resolution and phase for future
comparisons. No physical RAM measurements yet. Preserve this test hunk
when merging Codex's capability entrypoint in Program.cs.
