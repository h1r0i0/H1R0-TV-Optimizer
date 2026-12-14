#!/usr/bin/env bash
set -euo pipefail

sdk=${ANDROID_HOME:?Android SDK is required}
build_tools="$sdk/build-tools/36.0.0"
image="system-images;${H1R0_TV_IMAGE:-android-36;android-tv;x86_64}"
name='h1r0-tv'
serial='emulator-5554'
tools="$sdk/cmdline-tools/latest/bin"
export ANDROID_AVD_HOME="$HOME/.android/avd"
mkdir -p "$ANDROID_AVD_HOME"

"$tools/sdkmanager" --licenses < <(yes) > /dev/null
"$tools/sdkmanager" --install emulator platform-tools platforms\;android-36 build-tools\;36.0.0 "$image"
"$tools/avdmanager" create avd --force --name "$name" --package "$image" --device tv_1080p <<< no
df -h "$ANDROID_AVD_HOME"
if [ "$(df --output=avail -k "$ANDROID_AVD_HOME" | tail -1)" -lt 8388608 ]; then
    echo 'At least 8 GiB is required for the Android TV data partition.' >&2
    exit 1
fi

adb="$sdk/platform-tools/adb"
"$adb" start-server
log=${RUNNER_TEMP:-/tmp}/h1r0-android-tv.log
"$sdk/emulator/emulator" -avd "$name" -port 5554 -no-window -gpu swiftshader_indirect \
    -no-snapshot -noaudio -no-boot-anim -no-metrics > "$log" 2>&1 &
emulator_pid=$!

cleanup() {
    local status=$?
    if [ "$status" -ne 0 ]; then tail -100 "$log" >&2; fi
    if kill -0 "$emulator_pid" 2>/dev/null; then
        timeout 10 "$adb" -s "$serial" emu kill >/dev/null 2>&1 || kill "$emulator_pid" 2>/dev/null || true
    fi
}
trap cleanup EXIT

# Only retry read-only startup probes. A failed mutation/test must stay failed.
probe() {
    local output
    for attempt in 1 2 3; do
        if output=$(timeout 15 "$adb" -s "$serial" shell "$@"); then
            printf '%s\n' "$output"
            return 0
        fi
        sleep 2
    done
    return 1
}
deadline=$((SECONDS + 420))
while (( SECONDS < deadline )); do
    if ! kill -0 "$emulator_pid" 2>/dev/null; then
        echo 'Android TV Emulator exited during startup.' >&2
        exit 1
    fi
    boot=$(timeout 8 "$adb" -s "$serial" shell getprop sys.boot_completed 2>/dev/null || true)
    if [[ "${boot//
            fixture=$(mktemp -d)
            export H1R0_LAUNCHER_KEY_PASSWORD="$(tr -d '-' < /proc/sys/kernel/random/uuid)"
            pwsh -NoProfile -File scripts/Build-Launcher.ps1 -Output "$fixture/H1R0-Launcher.apk" -Keystore "$fixture/launcher.keystore"
            unset H1R0_LAUNCHER_KEY_PASSWORD
            # Keep the disposable test TV awake while inspecting actual D-pad focus.
            "$adb" -s "$serial" shell svc power stayon true
            "$adb" -s "$serial" shell input keyevent KEYCODE_WAKEUP
            if [[ "${H1R0_HOME_PROBE:-0}" == 1 ]]; then
                bash scripts/Probe-AndroidTvHome.sh "$adb" "$serial" "$fixture/H1R0-Launcher.apk"
                exit 0
            fi
            "$build_tools/aapt2" link -I "$sdk/platforms/android-36/android.jar" \
                --manifest tests/Tests/AndroidFixture.xml -o "$fixture/unsigned.apk"
            keytool -genkeypair -keystore "$fixture/test.keystore" -storepass changeit -keypass changeit \
                -alias fixture -keyalg RSA -keysize 2048 -validity 1 -dname 'CN=H1R0 test fixture'
            "$build_tools/apksigner" sign --ks "$fixture/test.keystore" --ks-pass pass:changeit \
                --out "$fixture/fixture.apk" "$fixture/unsigned.apk"
            "$adb" -s "$serial" install "$fixture/fixture.apk"
            if ! dotnet run --project tests/Tests -c Release -p:RestoreLockedMode=true -p:H1R0HomeLab=true -- --android-tv "$adb" "$serial" "$fixture/H1R0-Launcher.apk"; then
                "$adb" -s "$serial" shell dumpsys activity activities >&2 || true
                "$adb" -s "$serial" shell dumpsys window windows >&2 || true
                "$adb" -s "$serial" logcat -d -t 200 AndroidRuntime:E ActivityTaskManager:I '*:S' >&2 || true
                "$adb" -s "$serial" shell cat /data/local/tmp/h1r0-launcher-test.xml >&2 || true
                "$adb" -s "$serial" shell cmd package query-activities --user 0 -a android.intent.action.MAIN -c android.intent.category.HOME >&2 || true
                "$adb" -s "$serial" shell dumpsys role >&2 || true
                timeout 20 "$adb" -s "$serial" shell dumpsys package com.google.android.tvlauncher >&2 || true
                timeout 20 "$adb" -s "$serial" shell dumpsys package --all-components org.h1r0.tv.fixture >&2 || true
                exit 1
            fi
            exit 0
        fi
    fi
    sleep 3
done
echo 'Android TV Emulator did not become ready in 7 minutes.' >&2
exit 1
\r'/}" == 1 ]]; then
        user_state=$(probe am get-started-user-state 0 || true)
        features=$(probe pm list features || true)
        if [[ "${user_state//
            fixture=$(mktemp -d)
            export H1R0_LAUNCHER_KEY_PASSWORD="$(tr -d '-' < /proc/sys/kernel/random/uuid)"
            pwsh -NoProfile -File scripts/Build-Launcher.ps1 -Output "$fixture/H1R0-Launcher.apk" -Keystore "$fixture/launcher.keystore"
            unset H1R0_LAUNCHER_KEY_PASSWORD
            # Keep the disposable test TV awake while inspecting actual D-pad focus.
            "$adb" -s "$serial" shell svc power stayon true
            "$adb" -s "$serial" shell input keyevent KEYCODE_WAKEUP
            if [[ "${H1R0_HOME_PROBE:-0}" == 1 ]]; then
                bash scripts/Probe-AndroidTvHome.sh "$adb" "$serial" "$fixture/H1R0-Launcher.apk"
                exit 0
            fi
            "$build_tools/aapt2" link -I "$sdk/platforms/android-36/android.jar" \
                --manifest tests/Tests/AndroidFixture.xml -o "$fixture/unsigned.apk"
            keytool -genkeypair -keystore "$fixture/test.keystore" -storepass changeit -keypass changeit \
                -alias fixture -keyalg RSA -keysize 2048 -validity 1 -dname 'CN=H1R0 test fixture'
            "$build_tools/apksigner" sign --ks "$fixture/test.keystore" --ks-pass pass:changeit \
                --out "$fixture/fixture.apk" "$fixture/unsigned.apk"
            "$adb" -s "$serial" install "$fixture/fixture.apk"
            if ! dotnet run --project tests/Tests -c Release -p:RestoreLockedMode=true -p:H1R0HomeLab=true -- --android-tv "$adb" "$serial" "$fixture/H1R0-Launcher.apk"; then
                "$adb" -s "$serial" shell dumpsys activity activities >&2 || true
                "$adb" -s "$serial" shell dumpsys window windows >&2 || true
                "$adb" -s "$serial" logcat -d -t 200 AndroidRuntime:E ActivityTaskManager:I '*:S' >&2 || true
                "$adb" -s "$serial" shell cat /data/local/tmp/h1r0-launcher-test.xml >&2 || true
                "$adb" -s "$serial" shell cmd package query-activities --user 0 -a android.intent.action.MAIN -c android.intent.category.HOME >&2 || true
                "$adb" -s "$serial" shell dumpsys role >&2 || true
                "$adb" -s "$serial" shell dumpsys package --all-components org.h1r0.tv.fixture >&2 || true
                exit 1
            fi
            exit 0
        fi
    fi
    sleep 3
done
echo 'Android TV Emulator did not become ready in 5 minutes.' >&2
exit 1
\r'/}" == RUNNING_UNLOCKED && "$features" == *'feature:android.software.leanback'* ]]; then
            manufacturer=$(probe getprop ro.product.manufacturer || true)
            model=$(probe getprop ro.product.model || true)
            fingerprint=$(probe getprop ro.build.fingerprint || true)
            if [[ -z "$manufacturer" || -z "$model" || -z "$fingerprint" ]]; then
                echo 'Startup identity incomplete; retrying read-only probes.' >&2
                sleep 3
                continue
            fi
            printf 'H1R0 fixture manufacturer=%s\nmodel=%s\nfingerprint=%s\n' "$manufacturer" "$model" "$fingerprint"
            revision=$(probe getprop ro.boot.hardware.revision || true)
            printf 'H1R0 fixture hardware revision=%s\n' "$revision"
            # A TV integration test must not use the generic portrait AVD hardware.
            probe wm size
            probe wm density
            fixture=$(mktemp -d)
            export H1R0_LAUNCHER_KEY_PASSWORD="$(tr -d '-' < /proc/sys/kernel/random/uuid)"
            pwsh -NoProfile -File scripts/Build-Launcher.ps1 -Output "$fixture/H1R0-Launcher.apk" -Keystore "$fixture/launcher.keystore"
            unset H1R0_LAUNCHER_KEY_PASSWORD
            # Keep the disposable test TV awake while inspecting actual D-pad focus.
            "$adb" -s "$serial" shell svc power stayon true
            "$adb" -s "$serial" shell input keyevent KEYCODE_WAKEUP
            if [[ "${H1R0_HOME_PROBE:-0}" == 1 ]]; then
                bash scripts/Probe-AndroidTvHome.sh "$adb" "$serial" "$fixture/H1R0-Launcher.apk"
                exit 0
            fi
            "$build_tools/aapt2" link -I "$sdk/platforms/android-36/android.jar" \
                --manifest tests/Tests/AndroidFixture.xml -o "$fixture/unsigned.apk"
            keytool -genkeypair -keystore "$fixture/test.keystore" -storepass changeit -keypass changeit \
                -alias fixture -keyalg RSA -keysize 2048 -validity 1 -dname 'CN=H1R0 test fixture'
            "$build_tools/apksigner" sign --ks "$fixture/test.keystore" --ks-pass pass:changeit \
                --out "$fixture/fixture.apk" "$fixture/unsigned.apk"
            "$adb" -s "$serial" install "$fixture/fixture.apk"
            if ! dotnet run --project tests/Tests -c Release -p:RestoreLockedMode=true -p:H1R0HomeLab=true -- --android-tv "$adb" "$serial" "$fixture/H1R0-Launcher.apk"; then
                "$adb" -s "$serial" shell dumpsys activity activities >&2 || true
                "$adb" -s "$serial" shell dumpsys window windows >&2 || true
                "$adb" -s "$serial" logcat -d -t 200 AndroidRuntime:E ActivityTaskManager:I '*:S' >&2 || true
                "$adb" -s "$serial" shell cat /data/local/tmp/h1r0-launcher-test.xml >&2 || true
                "$adb" -s "$serial" shell cmd package query-activities --user 0 -a android.intent.action.MAIN -c android.intent.category.HOME >&2 || true
                "$adb" -s "$serial" shell dumpsys role >&2 || true
                "$adb" -s "$serial" shell dumpsys package --all-components org.h1r0.tv.fixture >&2 || true
                exit 1
            fi
            exit 0
        fi
    fi
    sleep 3
done
echo 'Android TV Emulator did not become ready in 5 minutes.' >&2
exit 1
