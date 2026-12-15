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
packages=(emulator platform-tools "$image")
if [[ ${H1R0_CAPABILITY_PROBE:-0} != 1 || ${H1R0_APP_PLATFORM_PROBE:-0} == 1 ]]; then
    packages+=(platforms\;android-36 build-tools\;36.0.0)
fi
"$tools/sdkmanager" --install "${packages[@]}"
"$tools/avdmanager" create avd --force --name "$name" --package "$image" --device tv_1080p <<< no
df -h "$ANDROID_AVD_HOME"
if [ "$(df --output=avail -k "$ANDROID_AVD_HOME" | tail -1)" -lt 8388608 ]; then
    echo 'At least 8 GiB is required for the Android TV data partition.' >&2
    exit 1
fi

adb="$sdk/platform-tools/adb"
"$adb" start-server
log=${RUNNER_TEMP:-/tmp}/h1r0-android-tv.log
emulator="$sdk/emulator/emulator"
emulator_args=(-gpu swiftshader_indirect -no-metrics)
if [[ ${H1R0_CAPABILITY_PROBE:-0} == 1 ]]; then
    image_dir="$sdk/${image//;/\/}"
    if [[ -f "$image_dir/kernel-qemu" &&
        ( "$image" == 'system-images;android-23;android-tv;x86' ||
          ( ! -f "$image_dir/kernel-ranchu" && ! -f "$image_dir/kernel-ranchu-64" ) ) ]]; then
        # Use the image's original Goldfish kernel. The Ranchu variant of API 23
        # did not reach Android's boot-ready state on the current backend.
        tools_root=$(mktemp -d)
        curl --fail --silent --show-error --retry 2 --max-time 180 \
            https://dl.google.com/android/repository/tools_r25.2.5-linux.zip -o "$tools_root/tools.zip"
        echo "577516819c8b5fae680f049d39014ff1ba4af870b687cab10595783e6f22d33e  $tools_root/tools.zip" | sha256sum --check
        unzip -q "$tools_root/tools.zip" -d "$tools_root"
        emulator="$tools_root/tools/emulator"
        # Set the actual virtual panel dimensions as well as the window skin.
        config="$ANDROID_AVD_HOME/$name.avd/config.ini"
        sed -i -E '/^hw\.lcd\.(width|height)\s*=/d' "$config"
        printf '\nhw.lcd.width=720\nhw.lcd.height=480\n' >> "$config"
        emulator_args=(-engine classic -gpu swiftshader -skin 720x480 -kernel "$image_dir/kernel-qemu")
    fi
fi
"$emulator" -avd "$name" -port 5554 -no-window -no-snapshot -noaudio -no-boot-anim \
    "${emulator_args[@]}" > "$log" 2>&1 &
emulator_pid=$!

cleanup() {
    local status=$?
    if [ "$status" -ne 0 ]; then
        if [[ ${H1R0_CAPABILITY_PROBE:-0} == 1 ]]; then
            tail -100 "$log" | sed '/Sending adb public key/d; /qemu\.adb\.pubkey/d' >&2
            timeout 8 "$adb" -s "$serial" get-state >&2 || true
            for property in sys.boot_completed dev.bootcomplete init.svc.bootanim; do
                printf 'H1R0 boot %s=' "$property" >&2
                timeout 8 "$adb" -s "$serial" shell getprop "$property" >&2 || true
            done
            timeout 8 "$adb" -s "$serial" shell pm list features >&2 || true
            for command in 'df -k /data' 'df -P -k /data' 'stat -f -c %a:%S /data'; do
                timeout 10 "$adb" -s "$serial" shell "$command" >&2 || true
            done
        else
            tail -100 "$log" >&2
        fi
    fi
    if kill -0 "$emulator_pid" 2>/dev/null; then
        timeout 10 "$adb" -s "$serial" emu kill >/dev/null 2>&1 || kill "$emulator_pid" 2>/dev/null || true
    fi
}
trap cleanup EXIT

deadline=$((SECONDS + 300))
while (( SECONDS < deadline )); do
    if ! kill -0 "$emulator_pid" 2>/dev/null; then
        echo 'Android TV Emulator exited during startup.' >&2
        exit 1
    fi
    boot=$(timeout 8 "$adb" -s "$serial" shell getprop sys.boot_completed 2>/dev/null || true)
    if [[ "${boot//$'\r'/}" != 1 && ${H1R0_CAPABILITY_PROBE:-0} == 1 &&
        "$image" == 'system-images;android-23;android-tv;x86' ]]; then
        boot=$(timeout 8 "$adb" -s "$serial" shell getprop dev.bootcomplete 2>/dev/null || true)
    fi
    if [[ "${boot//$'\r'/}" == 1 ]]; then
        features=$(timeout 10 "$adb" -s "$serial" shell pm list features 2>/dev/null || true)
        if [[ "$features" == *'feature:android.software.leanback'* ||
              ( ${H1R0_CAPABILITY_PROBE:-0} == 1 && "$features" == *'feature:android.hardware.type.television'* ) ]]; then
            for property in ro.product.manufacturer ro.product.model ro.build.fingerprint ro.boot.hardware.revision; do
                printf 'H1R0 fixture %s=' "$property"
                "$adb" -s "$serial" shell getprop "$property"
            done
            # A TV integration test must not use the generic portrait AVD hardware.
            "$adb" -s "$serial" shell wm size
            "$adb" -s "$serial" shell wm density
            if [[ ${H1R0_APP_PLATFORM_PROBE:-0} == 1 ]]; then
                app_fixture=$(mktemp -d)
                keytool -genkeypair -keystore "$app_fixture/fixture.keystore" -storepass changeit -keypass changeit \
                    -alias fixture -keyalg RSA -keysize 2048 -validity 1 -dname 'CN=H1R0 app test fixture'
                for version in 1 2 3; do
                    fixture_key="$app_fixture/fixture.keystore"
                    if [[ "$version" == 3 ]]; then
                        fixture_key="$app_fixture/conflict.keystore"
                        keytool -genkeypair -keystore "$fixture_key" -storepass changeit -keypass changeit \
                            -alias conflict -keyalg RSA -keysize 2048 -validity 1 -dname 'CN=H1R0 conflict fixture'
                    fi
                    sed "s/versionCode=\"1\"/versionCode=\"$version\"/" tests/Tests/AndroidFixture.xml > "$app_fixture/AndroidManifest.xml"
                    "$build_tools/aapt2" link -I "$sdk/platforms/android-36/android.jar" \
                        --manifest "$app_fixture/AndroidManifest.xml" -o "$app_fixture/unsigned.apk"
                    "$build_tools/apksigner" sign --ks "$fixture_key" --ks-pass pass:changeit \
                        --out "$app_fixture/fixture-$version.apk" "$app_fixture/unsigned.apk"
                done
                cat > "$app_fixture/AndroidManifest.xml" <<'EOF'
<manifest xmlns:android="http://schemas.android.com/apk/res/android"
          package="org.h1r0.tv.fixture" split="ci_feature" android:isFeatureSplit="true" android:versionCode="2">
    <uses-sdk android:minSdkVersion="28" android:targetSdkVersion="36" />
    <application android:hasCode="false" />
</manifest>
EOF
                "$build_tools/aapt2" link -I "$sdk/platforms/android-36/android.jar" \
                    --manifest "$app_fixture/AndroidManifest.xml" -o "$app_fixture/unsigned-split.apk"
                "$build_tools/apksigner" sign --ks "$app_fixture/fixture.keystore" --ks-pass pass:changeit \
                    --out "$app_fixture/feature.apk" "$app_fixture/unsigned-split.apk"
                (cd "$app_fixture" && zip -q update.apks fixture-2.apk feature.apk)
                dotnet run --project tests/Tests -c Release -p:RestoreLockedMode=true -- --android-app-platform \
                    "$adb" "$serial" "$build_tools/aapt2" "$(readlink -f "$(command -v java)")" "$build_tools/lib/apksigner.jar" \
                    "$app_fixture/fixture-1.apk" "$app_fixture/update.apks" "$app_fixture/fixture-3.apk"
                exit 0
            fi
            if [[ ${H1R0_CAPABILITY_PROBE:-0} == 1 ]]; then
                sdk_version="${image#*;android-}"
                dotnet run --project tests/Tests -c Release -p:RestoreLockedMode=true -- --android-capabilities \
                    "$adb" "$serial" "${sdk_version%%;*}"
                exit 0
            fi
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
            if ! dotnet run --project tests/Tests -c Release -p:RestoreLockedMode=true -- --android-tv "$adb" "$serial" "$fixture/H1R0-Launcher.apk"; then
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
