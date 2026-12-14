#!/usr/bin/env bash
set -euo pipefail

work=${RUNNER_TEMP:?}/lineage-tv
mkdir -p "$work"
iso=lineage-21.0-20260331-UNOFFICIAL-x86_64_tv-signed.iso
mirror=https://downloads.sourceforge.net/project/lineageos-tv-x86/lineage-21.0/x86_64_tv
cd "$work"
download() {
    curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' \
        --retry 2 --connect-timeout 15 --max-time 420 --output "$1" "$mirror/$1"
}
download "$iso.sha256sum"
hash=$(awk 'NR == 1 {print $1}' "$iso.sha256sum")
[[ "$hash" =~ ^[0-9a-fA-F]{64}$ ]]
download "$iso"
printf '%s  %s\n' "$hash" "$iso" | sha256sum --check --strict
sudo apt-get update -qq
sudo apt-get install -y --no-install-recommends qemu-system-x86 ovmf socat
sudo chmod g+rw /dev/kvm
sudo qemu-system-x86_64 -machine q35,accel=kvm -cpu host -smp 2 -m 4096 \
    -bios /usr/share/OVMF/OVMF_CODE_4M.fd -cdrom "$iso" -boot d -display none -vga std \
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
sleep 85
monitor "screendump $work/boot.ppm"
sudo chown "$(id -u):$(id -g)" "$work/"*.ppm
tail -30 serial.log || true

adb="${ANDROID_HOME:?}/platform-tools/adb"
serial=127.0.0.1:15555
timeout 8 "$adb" connect "$serial" || true
if [[ "$(timeout 10 "$adb" -s "$serial" shell id -u 2>/dev/null | tr -d '\r' || true)" != 2000 ]]; then
    echo 'LineageOS TV did not expose an authorized non-root ADB transport. Inspect the VM screenshots.' >&2
    exit 1
fi
echo 'VM exposes authorized ADB; check the image and run the stock-HOME probe.'
"$adb" -s "$serial" shell getprop ro.build.fingerprint
