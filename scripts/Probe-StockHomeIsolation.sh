#!/usr/bin/env bash
# Experiment on the disposable GitHub-hosted SDK emulator ONLY.
# Never called by the desktop application or physical-device scripts.
set -euo pipefail
[[ "${GITHUB_ACTIONS:-}" == true && "${RUNNER_ENVIRONMENT:-}" == github-hosted &&
   "${GITHUB_REF:-}" == refs/heads/chatgpt/launcher-home-fix && "${H1R0_HOME_ISOLATION_LAB:-0}" == 1 ]]
adb=$1
serial=$2
apk=$3
[[ "$serial" == emulator-5554 ]]
shell() { timeout 20 "$adb" -s "$serial" shell "$@"; }
prop() { shell getprop "$1" | tr -d '\r'; }
[[ "$(prop ro.kernel.qemu)" == 1 && "$(prop ro.product.manufacturer)" == Google &&
   "$(prop ro.product.model)" == sdk_google_atv64_x86_64 &&
   "$(prop ro.build.fingerprint)" == 'google/sdk_google_atv64_x86_64/emu64xa:16/BT2A.260319.001/15058170:user/dev-keys' ]]
user=$(shell am get-current-user | tr -d '\r')
[[ "$user" == 0 ]]
target='org.h1r0.tv.launcher/.HomeActivity'
stock='com.google.android.tvlauncher/.MainActivity'
pkg='com.google.android.tvlauncher'
home_args=(--user "$user" -a android.intent.action.MAIN -c android.intent.category.HOME)
resolved() { shell cmd package resolve-activity --brief "${home_args[@]}" | tr -d '\r' | tail -1; }
stock_enabled() { shell pm list packages -s -e --user "$user" "$pkg" | tr -d '\r' | grep -Fxq "package:$pkg"; }
state() {
    shell dumpsys package "$pkg" | tr -d '\r' | sed -nE 's/^[[:space:]]*User 0:.*[[:space:]]enabled=([0-9]+)([[:space:]].*)?$/\1/p'
}
visible() {
    shell dumpsys activity activities | awk -v who="u$user" -v want="$1" '
      /^[[:space:]]*(topResumedActivity|mResumedActivity)[[:space:]]*[:=]/ {
        for(i=1;i<NF;i++) if($i==who && $(i+1)==want) ok=1
      } END { exit !ok }'
}
wait_visible() {
    local i
    for i in 1 2 3 4 5 6 7 8; do
        if visible "$1"; then return 0; fi
        sleep 1
    done
    return 1
}
home_key() {
    shell am start -W --user "$user" -a android.settings.SETTINGS >/dev/null || return 1
    if visible "$1"; then return 1; fi
    shell input keyevent KEYCODE_HOME || return 1
    wait_visible "$1"
}
[[ "$(resolved)" == "$stock" ]] && stock_enabled
original=$(state)
[[ "$original" == 0 || "$original" == 1 ]]
"$adb" -s "$serial" install -R --user "$user" "$apk"
shell am start -W --user "$user" -a android.intent.action.MAIN -c android.intent.category.LEANBACK_LAUNCHER -n "$target"
wait_visible "$target"
echo 'PASS LAB: replacement installed and visible before any change'
record=$(mktemp "${RUNNER_TEMP:?}/h1r0-home-lab.XXXXXX")
printf '%s\n%s\n' "$stock" "$original" > "$record"
restore() {
    local saved saved_state command
    saved=$(sed -n '1p' "$record")
    saved_state=$(sed -n '2p' "$record")
    [[ "$saved" == "$stock" ]] || return 1
    case "$saved_state" in 0) command=default-state;; 1) command=enable;; *) return 1;; esac
    shell pm "$command" --user "$user" "$pkg" || return 1
    shell cmd package set-home-activity --user "$user" "$saved" || return 1
    [[ "$(state)" == "$saved_state" && "$(resolved)" == "$saved" ]] && stock_enabled && home_key "$saved"
}
trap 'status=$?; if restore; then echo "PASS LAB: exact stock package state and HOME restored"; else echo "FAIL LAB: rollback did not verify" >&2; status=1; fi; exit "$status"' EXIT
# Test a known alternative hypothesis only in this disposable image.
# The stock package is not uninstalled and no system partition is changed.
shell pm disable-user --user "$user" "$pkg"
[[ "$(state)" == 3 ]]
if stock_enabled; then echo 'Stock package still enabled' >&2; exit 1; fi
shell cmd package set-home-activity --user "$user" "$target"
[[ "$(resolved)" == "$target" ]]
home_key "$target"
echo 'PASS LAB: resolver and actual HOME key select H1R0 with stock temporarily disabled'
restore
trap - EXIT
rm -f "$record"
echo 'PASS LAB: complete rollback; stock package original enabled state and HOME key verified'
