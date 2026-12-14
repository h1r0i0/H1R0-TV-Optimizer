#!/usr/bin/env bash
set -euo pipefail

repo=$(pwd)
work=${RUNNER_TEMP:?}/lineage-tv
mkdir -p "$work"
iso=lineage-21.0-20260331-UNOFFICIAL-x86_64_tv-signed.iso
mirror=https://downloads.sourceforge.net/project/lineageos-tv-x86/lineage-21.0/x86_64_tv
graphics=${H1R0_VM_GRAPHICS:-std}
[[ "$graphics" == std || "$graphics" == virtio ]]
cd "$work"
download() {
    curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' \
        --retry 2 --connect-timeout 15 --max-time 420 --output "$1" "$mirror/$1"
}
download "$iso.sha256sum"
hash=$(awk 'NR == 1 {print $1}' "$iso.sha256sum")
[[ "$hash" == 29c44bb7bb0cb6531a11e3778377c985c4c96b881b2666fba3901e4c21d67bc2 ]]
download "$iso"
printf '%s  %s\n' "$hash" "$iso" | sha256sum --check --strict
sudo apt-get update -qq
sudo apt-get install -y --no-install-recommends qemu-system-x86 ovmf socat tesseract-ocr tesseract-ocr-eng
firmware=$(find /usr/share/OVMF -maxdepth 1 -name OVMF_CODE_4M.fd -print -quit)
if [[ ! -r "$firmware" ]]; then
    ls -l /usr/share/OVMF >&2
    exit 1
fi
cp /usr/share/OVMF/OVMF_VARS_4M.fd "$work/vars.fd"
sudo qemu-system-x86_64 -machine q35,accel=kvm -cpu host -smp 2 -m 4096 \
    -drive "if=pflash,format=raw,unit=0,readonly=on,file=$firmware" \
    -drive "if=pflash,format=raw,unit=1,file=$work/vars.fd" \
    -cdrom "$iso" -boot d -display none -vga "$graphics" \
    -device qemu-xhci -device usb-kbd \
    -nic user,restrict=on,model=e1000,hostfwd=tcp:127.0.0.1:15555-:5555 \
    -monitor "unix:$work/monitor,server=on,wait=off" -serial "file:$work/serial.log" &
vm=$!
trap 'sudo kill "$vm" 2>/dev/null || true' EXIT

monitor() { printf '%s\n' "$1" | sudo socat -t 2 - "UNIX-CONNECT:$work/monitor" >/dev/null; }
for attempt in {1..15}; do
    [[ -S monitor ]] && break
    sleep 1
done
[[ -S monitor ]]
sleep 12
monitor "screendump $work/menu.ppm"
screen_text() {
    local screenshot=$1
    sudo chown "$(id -u):$(id -g)" "$screenshot"
    printf '\nGuest screen (%s):\n' "$screenshot"
    tesseract "$screenshot" stdout --psm 11 2>/dev/null || true
}
screen_text menu.ppm
if tesseract menu.ppm stdout --psm 11 2>/dev/null | grep -Eq '^Try .*21\.0'; then
    monitor 'sendkey home'
    monitor 'sendkey ret'
fi
sleep 80
monitor "screendump $work/boot.ppm"
screen_text boot.ppm
sleep 70
monitor "screendump $work/ready.ppm"
screen_text ready.ppm
if tesseract ready.ppm stdout --psm 11 2>/dev/null | grep -qi 'Searching for accessories'; then
    # Keyboard shortcuts documented for the first boot of this distribution.
    monitor 'sendkey f10'
    sleep 4
    monitor "screendump $work/after-back.ppm"
    screen_text after-back.ppm
    if tesseract after-back.ppm stdout --psm 11 2>/dev/null | grep -qi 'Searching for accessories'; then
        monitor 'sendkey meta_l-f11'
        sleep 4
        monitor "screendump $work/after-f11.ppm"
        screen_text after-f11.ppm
    fi
fi
for step in {1..8}; do
    page="setup-$step.ppm"
    monitor "screendump $work/$page"
    screen_text "$page"
    page_text=$(tesseract "$page" stdout --psm 11 2>/dev/null || true)
    if grep -Eq '^LineageOS features$' <<< "$page_text"; then
        # Move off the optional usage-data control before confirming the next step.
        monitor 'sendkey right'
        monitor 'sendkey ret'
        sleep 4
    elif grep -Eq 'Welcome to LineageOS|^Language$|Select your language|Date & time|^Start$' <<< "$page_text"; then
        monitor 'sendkey ret'
        sleep 4
    else
        break
    fi
done
monitor 'sendkey meta_l-i'
sleep 4
monitor "screendump $work/settings.ppm"
screen_text settings.ppm
tail -30 serial.log || true

adb="${ANDROID_HOME:?}/platform-tools/adb"
serial=127.0.0.1:15555
timeout 8 "$adb" connect "$serial" || true
if [[ "$(timeout 10 "$adb" -s "$serial" shell id -u 2>/dev/null | tr -d '\r' || true)" != 2000 ]]; then
    echo 'LineageOS TV did not expose an authorized non-root ADB transport. See the guest screen text above.' >&2
    exit 1
fi
"$adb" -s "$serial" shell pm list features | grep 'feature:android.software.leanback'
for property in ro.product.manufacturer ro.product.model ro.build.fingerprint ro.boot.hardware.revision; do
    printf 'H1R0 fixture %s=' "$property"
    "$adb" -s "$serial" shell getprop "$property"
done
sdk="$ANDROID_HOME/cmdline-tools/latest/bin/sdkmanager"
"$sdk" --licenses < <(yes) >/dev/null
"$sdk" --install 'platforms;android-36' 'build-tools;36.0.0'
cd "$repo"
export H1R0_LAUNCHER_KEY_PASSWORD="$(tr -d '-' < /proc/sys/kernel/random/uuid)"
pwsh -NoProfile -File scripts/Build-Launcher.ps1 -Output "$work/H1R0-Launcher.apk" -Keystore "$work/launcher.keystore"
unset H1R0_LAUNCHER_KEY_PASSWORD
H1R0_LINEAGE_PROBE=1 bash scripts/Probe-AndroidTvHome.sh "$adb" "$serial" "$work/H1R0-Launcher.apk"
