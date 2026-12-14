#!/usr/bin/env bash
# Run only against a disposable TV instance started by the project probe workflows.
set -euo pipefail

adb=$1
serial=$2
apk=$3
case "$serial" in
    emulator-5554) ;;
    127.0.0.1:15555) [[ "${H1R0_LINEAGE_PROBE:-0}" == 1 ]] ;;
    *) [[ "${H1R0_WAYDROID_PROBE:-0}" == 1 && "$serial" =~ ^192\.168\.240\.[0-9]+:5555$ ]] ;;
esac
shell() { "$adb" -s "$serial" shell "$@"; }

user=$(shell am get-current-user | tr -d '\r')
[[ "$user" =~ ^[0-9]+$ ]]
home_args=(--user "$user" -a android.intent.action.MAIN -c android.intent.category.HOME)
target='org.h1r0.tv.launcher/.HomeActivity'
stock=$(shell cmd package resolve-activity --brief "${home_args[@]}" | tr -d '\r' | tail -1)
if [[ ! "$stock" =~ ^[a-zA-Z0-9_.]+/[a-zA-Z0-9_.\$]+$ || "$stock" == "$target" || "$stock" == *ResolverActivity ]]; then
    echo "NO CANDIDATE: initial HOME is ambiguous ($stock)"
    exit 0
fi
stock_package=${stock%%/*}
stock_enabled() {
    shell pm list packages -s -e --user "$user" "$stock_package" | tr -d '\r' | grep -Fxq "package:$stock_package"
}
if ! stock_enabled; then
    echo 'NO CANDIDATE: stock HOME is not an enabled system package'
    exit 0
fi

sdk=$(shell getprop ro.build.version.sdk | tr -d '\r')
[[ "$sdk" =~ ^[0-9]+$ ]]
if (( sdk < 28 )); then
    # Oreo has no -R. Only install into a fresh disposable image on which the package is absent.
    packages=$(shell pm list packages --user "$user" org.h1r0.tv.launcher | tr -d '\r')
    if grep -Fxq 'package:org.h1r0.tv.launcher' <<< "$packages"; then
        echo 'Fresh image required: H1R0 Launcher already installed' >&2
        exit 1
    fi
    "$adb" -s "$serial" install --user "$user" "$apk"
else
    "$adb" -s "$serial" install -R --user "$user" "$apk"
fi
shell cmd package query-activities "${home_args[@]}" |
    tr -d '\r' | awk '/^  Activity #/ || /priority=|packageName=|^[ ]+name=/ { print }'

resolved() { shell cmd package resolve-activity --brief "${home_args[@]}" | tr -d '\r' | tail -1; }
home_is_visible() {
    local expected=$1
    shell dumpsys activity activities | awk -v user="u$user" -v expected="$expected" '
        /^[[:space:]]*(topResumedActivity|mResumedActivity)[[:space:]]*[:=]/ {
            for (i=1; i<NF; i++) if ($i==user && $(i+1)==expected) ok=1;
        }
        END { exit !ok }
    '
}
wait_until_visible() {
    local expected=$1
    for attempt in 1 2 3 4 5; do
        if home_is_visible "$expected"; then return 0; fi
        sleep 1
    done
    return 1
}

press_home_and_verify() {
    # Leave HOME before pressing the key so an already visible activity cannot pass.
    shell am start -W --user "$user" -a android.settings.SETTINGS >/dev/null || return 1
    if home_is_visible "$1"; then return 1; fi
    shell input keyevent KEYCODE_HOME
    wait_until_visible "$1"
}

shell am start -W --user "$user" -a android.intent.action.MAIN -c android.intent.category.LEANBACK_LAUNCHER -n "$target"
if ! wait_until_visible "$target"; then
    echo 'NO CANDIDATE: preview did not reach foreground'
    exit 0
fi

record=${RUNNER_TEMP:?}/original-home
printf '%s\n' "$stock" > "$record"
restore() {
    local saved
    saved=$(cat "$record")
    shell cmd package set-home-activity --user "$user" "$saved" &&
        [[ "$(resolved)" == "$saved" ]] && press_home_and_verify "$saved" && stock_enabled
}
trap 'restore || echo "ERROR: stock HOME restoration failed" >&2' EXIT
if ! shell cmd package set-home-activity --user "$user" "$target"; then
    result='NO CANDIDATE: Android rejected the HOME command'
else
    selected=$(resolved)
    echo "HOME resolver after selection: $selected"
    visible=false
    if press_home_and_verify "$target"; then visible=true; fi
    echo "HOME key opens H1R0: $visible"
    if [[ "$selected" != "$target" || "$visible" != true ]] || ! stock_enabled; then
        result='NO CANDIDATE: stock HOME kept precedence'
    else
        result='PASS CANDIDATE: HOME switched and stock remained enabled'
    fi
fi
restore
trap - EXIT
echo "$result"
echo 'PASS PROBE ROLLBACK: stock HOME resolves, opens and remains enabled'
