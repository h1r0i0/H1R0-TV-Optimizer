# Independent integration review

Base audited: Codex main c04d8e1; ChatGPT 0913484. No newer Codex commit was visible at the initial check. These findings describe the existing code, not unpushed work.

| ID | Severity | Evidence | Required verification |
|---|---|---|---|
| ADB-01 | High before enabling real-device mutations | src/Core/DnsFiltering.cs: AndroidDnsDevice.ShellAsync and DnsFiltering.WriteAsync use serial-addressed commands; identity checks and writes are separate ADB invocations. src/Core/RecoveryJournal.cs: OptimizationService.ApplyCoreAsync likewise checks identity before a separate write. A disconnect/replacement between calls is not excluded by the current checks. | Pin an authorized transport for each transaction; simulate replacement between validation and mutation; refuse all further writes on disconnect. Persistent recovery also needs instance evidence; a transport id alone is not durable across server restart. |
| CAP-01 | Medium | c4bac07 AndroidCapabilities checks final fingerprint/user, not final manufacturer/model or a durable instance. Advertised commands are not permissions. | Codex owns adaptive code. Test stale, unknown, ambiguous and changed device evidence. Do not treat IdentityObserved as durable identity or write authorization. |
| HOME-01 | High for HOME feature | 49300763844: stock state returned to 0 after unlocked reboot, native resolver won; independent recovery passed. | Preserve lab persistence failure until a real verified fix; do not silently re-disable stock. Standard product test must independently assert refusal and intact native HOME. |
| HOME-02 | Medium | Legacy recovery records without OriginalRole/InstanceHash cannot prove original state. | Preserve record, explain manual review; never auto-fill absent identity evidence. |

Windows build 7f691af passed 48/48; later runs checked separately. No physical device or live provider claim. Findings will be reconciled against Codex's actual commits when visible; this is a point-in-time audit.

## ADB-01 follow-up

Real AndroidPackageDevice and AndroidDnsDevice now create a scoped device under the existing journal lock at the start of each mutation/rollback transaction. Manual and automatic package changes, grouped restoration, DNS apply and DNS restore all use the same pinned transport through final verification and in-operation recovery. No fallback to serial, no re-pin within a transaction. Tests assert missing transport rejects before any write/journal creation, and a disconnected scoped read never retries on serial. This is a code-level improvement, pending CI. ADB server restart / transport-ID reuse, cloned-device identity, and durable recovery identity remain open; the guard does not authorize new physical-device mutations.

## Codex adaptive engine review — d11e874fc0adac4840e4047e5bdd3aca5c35d47b

Reviewed exact main revision after it became visible. Positive: read-only routes, explicit unknown evidence, transport re-check, serial and active-user re-check, no new write authorization. New capability matrix CI 49402656877 had not completed at review. This is static code review; no physical-TV claims.

| ID | Severity | Source / reproducible input | Expected fix / test |
|---|---|---|---|
| CAP-02 | Medium | AndroidCapabilities.cs Probe("cpu") accepts `cpu 1 2 3 4`, and AndroidCapabilityTests explicitly expects ObservedRead for that input. PerformanceSampler.ParseCpu requires eight numeric counters, so that route cannot provide the existing CPU metric. | Distinguish readable counters from compatible CPU sampling, or use the actual parser and classify incomplete input unknown. Regression for four counters and valid eight counters. |
| CAP-03 | Medium | Probe("processes") checks only a header containing PID; test fixture `USER PID PPID VSZ` has no process row yet is marked ObservedRead. | Verify at least one valid process row, or document header-only evidence as syntax rather than usable data. Include a header-only negative case. |
| CAP-04 | Medium | Storage probe falls back from `df -k /data` to `df /data`, passing both to PerformanceSampler.ParseStorage, which divides raw available blocks by 1024 without checking header units. An old vendor df can report 512-byte blocks, leading to a wrong MiB figure if this route is reused. | Require confirmed 1 KiB units, or parse and normalize explicit block units; unknown units stay unknown. Test 512B vs 1KiB and malformed headers. |
| CAP-05 | Low / medium | Final identity checks compare fingerprint, serial and user, plus current transport ID, but not manufacturer/model/product/revision. Initial serial rejection is case-sensitive for `unknown` and does not reject placeholders such as `UNKNOWN`. | Normalize known placeholder values and re-check fields consumed by matching, including revision. Treat identity evidence as read-only, not durable identity. |
| MERGE-01 | Integration | Codex's src/Core/Adb.cs, scripts/Test-AndroidTv.sh and tests/Tests/Program.cs diverge from ChatGPT branch. Main script still uses unguarded startup property reads and 300s boot wait; our branch has bounded read retries, explicit standard/lab modes and full persistence test. | Merge specific capability-probe entrypoint and workflow without overwriting HOME tests, startup fixes, timeout policy or new unit registration. Keep each CI job's distinct assertions. |

Do not change Codex-owned files while implementation is in progress. Recheck each ID against its final SHA before making fixes in the integration branch, avoiding duplicate fixes. The earlier CAP-01 is partially addressed by serial and transport checks, not durable identity. Read-only probing on real legacy versions still depends on actual images and completed tests.

## CI follow-up for d11e874

- Windows: [48/48](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49402655670).
- Official TV emulator API 26 / Android 8 and API 28 / Android 9 passed the read-only capability assertions in [matrix 49402656877](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49402656877).
- API 31 / Android 12 failed its required capability assertion; the logged storage evidence was Unknown. This is a reproduced coverage gap, not proof of the exact root cause of CAP-04. Capture bounded raw df headers and rows on the disposable emulator, inspect actual format and add a regression; do not make a passing assertion by removing storage from required capabilities.
- API 36 Google TV was still being tested at this review point.
- Our transport-guard changes at c69fd56 passed [55/55 Windows tests](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49402716214). The actual Android standard/lab jobs are separate and still require verification. The physical MDZ-22-AB has not been tested.
- Our 6873f4a limits decoded launcher wallpapers on low-memory devices. New APK tests queued; no changes to AndroidCapabilities.

## Shared HOME journal guard

Canonical HOME directory is `home` alongside the SQLite recovery journal. HomeSwitcher validates the requested directory and derives record paths using the same RecoveryJournal helper as the package/DNS guards. Integration tests now use the production directory, and the guard test rejects an alternate directory. Existing production record naming is unchanged. No physical-device mutation authorized by this change.
