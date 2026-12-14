#!/usr/bin/env bash
set -euo pipefail

sdk=${ANDROID_HOME:?Android SDK is required}
fixture=$(mktemp -d)
export XDG_RUNTIME_DIR="$fixture/runtime"
export WAYLAND_DISPLAY=wayland-h1r0
install -d -m 700 "$XDG_RUNTIME_DIR"

if ! modinfo binder_linux >/dev/null 2>&1; then
    # The Jammy runner can omit optional modules for its running Azure kernel.
    sudo apt-get update -qq
    sudo apt-get install -y --no-install-recommends "linux-modules-extra-$(uname -r)"
fi
sudo modprobe binder_linux devices=binder,hwbinder,vndbinder
curl --fail --silent --show-error --proto '=https' https://repo.waydro.id/waydroid.gpg -o "$fixture/waydroid.gpg"
sudo install -m 0644 "$fixture/waydroid.gpg" /usr/share/keyrings/waydroid.gpg
echo 'deb [signed-by=/usr/share/keyrings/waydroid.gpg] https://repo.waydro.id/ jammy main' |
    sudo tee /etc/apt/sources.list.d/waydroid.list >/dev/null
sudo apt-get update -qq
sudo apt-get install -y --no-install-recommends waydroid weston
sudo waydroid init -f -c https://waydroid-atv.github.io/ota/a16-tv/system \
    -v https://waydroid-atv.github.io/ota/a16-tv/vendor -r lineage -s VANILLA
sudo systemctl start waydroid-container
weston --backend=headless-backend.so --socket="$WAYLAND_DISPLAY" --idle-time=0 > "$fixture/weston.log" 2>&1 &
weston_pid=$!

cleanup() {
    local status=$?
    if [ "$status" -ne 0 ]; then
        tail -50 "$fixture/weston.log" >&2
        tail -50 "$fixture/session.log" >&2 || true
        sudo journalctl -u waydroid-container -n 40 --no-pager >&2 || true
        sudo find /var/lib/waydroid/lxc -name '*.log' -type f -exec tail -60 {} + >&2 || true
        sudo journalctl -k -n 50 --no-pager >&2 || true
    fi
    sudo systemctl stop waydroid-container || true
    kill "$weston_pid" 2>/dev/null || true
}
trap cleanup EXIT
for attempt in {1..15}; do
    [[ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ]] && break
    sleep 1
done
[[ -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ]]
dbus-run-session -- waydroid session start > "$fixture/session.log" 2>&1 &

adb="$sdk/platform-tools/adb"
deadline=$((SECONDS + 180))
serial=""
while (( SECONDS < deadline )); do
    ip=$(waydroid status | awk -F ': *' '/IP address:/ {print $2; exit}')
    if [[ "$ip" =~ ^192\.168\.240\.[0-9]+$ ]]; then
        serial="$ip:5555"
        timeout 5 "$adb" connect "$serial" || true
        boot=$(timeout 8 "$adb" -s "$serial" shell getprop sys.boot_completed 2>/dev/null || true)
        if [[ "${boot//$'\r'/}" == 1 ]]; then break; fi
    fi
    sleep 5
done
if [[ -z "$serial" ]] || [[ "$(timeout 10 "$adb" -s "$serial" shell id -u | tr -d '\r')" != 2000 ]]; then
    echo 'Waydroid did not expose an authorized, non-root ADB shell' >&2
    exit 1
fi
"$adb" -s "$serial" shell pm list features | grep 'feature:android.software.leanback'
for property in ro.product.manufacturer ro.product.model ro.build.fingerprint ro.boot.hardware.revision; do
    printf 'H1R0 fixture %s=' "$property"
    "$adb" -s "$serial" shell getprop "$property"
done
"$sdk/cmdline-tools/latest/bin/sdkmanager" --licenses < <(yes) >/dev/null
"$sdk/cmdline-tools/latest/bin/sdkmanager" --install 'platforms;android-36' 'build-tools;36.0.0'
export H1R0_LAUNCHER_KEY_PASSWORD="$(tr -d '-' < /proc/sys/kernel/random/uuid)"
pwsh -NoProfile -File scripts/Build-Launcher.ps1 -Output "$fixture/H1R0-Launcher.apk" -Keystore "$fixture/launcher.keystore"
unset H1R0_LAUNCHER_KEY_PASSWORD
H1R0_WAYDROID_PROBE=1 bash scripts/Probe-AndroidTvHome.sh "$adb" "$serial" "$fixture/H1R0-Launcher.apk"
