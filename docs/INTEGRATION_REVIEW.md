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
