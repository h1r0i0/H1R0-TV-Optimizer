# H1R0 TV Bridge update channel

The Windows owner runs H1R0-Bridge-Setup-v2.ps1 once. Local scripts and the configured private ADB address stay on the PC. TRIGGERcmd commands accept no parameters.

- Bridge Run retrieves plan.json, validates its schema and monotonic revision, then runs up to eight locally allowlisted operation IDs. Increment revision for every plan change. No arbitrary shell strings, URLs or arguments are accepted.
- Bridge Sync validates and caches the plan without ADB actions. Bridge Check reads local ADB connection status.
- Supported IDs: devices, connect, model, firmware, home, memory, preview, files, key-up, key-down, key-left, key-right, key-ok, key-back, key-home, apps, disk, uptime. HOME key input is not a change to the default HOME role.
- Bridge Upgrade reads runner-update.json. Revision 2 is the initial local runner. To propose a future code update, publish Bridge.ps1 and update runner-update.json to a greater integer revision with SHA-256 of the exact downloaded bytes. The local fixed updater checks syntax and checksum, opens the code for review, requires the owner's local Yes, and backs up the old runner before replacement. The candidate is never executed by the updater. SHA-256 is integrity, not a publisher signature. No automatic unattended code upgrades.

No tokens, private IPs, screenshots or personal logs belong in this public branch. No root, open internet ADB, firmware changes, automatic APK install, or scheduled execution. The initial local bridge is not yet physically tested.
