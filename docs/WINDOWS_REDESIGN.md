# Windows redesign — integration step 1

Owner asked for a dark custom title bar, rounded elements, more depth and clearer navigation. Claude Windows-v2 archive was reviewed locally: six grouped sections and theme resources are useful proposals, but the replacement MainWindow is based on an older command set, uses an incorrect SystemCommands namespace, and was not compiled. Do not copy the full archive over the live window.

This change implements the dark title bar with WPF WindowChrome and explicit SystemCommands handlers for minimize/maximize/restore/close. Existing command bindings and all tab content are preserved. No new Core behavior. Verify build, launch, title-bar buttons, keyboard focus, resize, maximize/restore, drag/snap, taskbar clearance and 100/125/150% DPI. Native Windows 11 Snap Layout hover behavior is not claimed. Full theme, navigation regrouping, icons and new Codex modules remain for subsequent integration after review. No runtime screenshots yet.
