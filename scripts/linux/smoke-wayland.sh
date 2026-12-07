#!/bin/sh
set -eu
image=$(readlink -f -- "${1:?Pass the x86-64 AppImage}")
test "$(id -u)" != 0 || { echo 'Run the headless Sway smoke test as a regular user.' >&2; exit 1; }
if [ -z "${SHAREVIBEX_WAYLAND_FIXTURE:-}" ]; then
    work=$(mktemp -d)
    cleanup_fixture() {
        if mountpoint -q "$work/runtime/doc"; then fusermount3 -uz "$work/runtime/doc"; fi
        rm -rf -- "$work"
    }
    trap cleanup_fixture EXIT
    env -u XDG_RUNTIME_DIR SHAREVIBEX_WAYLAND_FIXTURE="$work" dbus-run-session -- sh "$0" "$image"
    exit
fi
work=$SHAREVIBEX_WAYLAND_FIXTURE
export XDG_RUNTIME_DIR="$work/runtime"
export HOME="$work/home" XDG_CONFIG_HOME="$work/config" TMPDIR="$work/tmp" SHAREVIBEX_HOME="$work/profile"
export XDG_SESSION_TYPE=wayland XDG_CURRENT_DESKTOP=sway WLR_BACKENDS=headless WLR_LIBINPUT_NO_DEVICES=1 WLR_RENDERER=pixman LIBGL_ALWAYS_SOFTWARE=1
unset DISPLAY WAYLAND_DISPLAY WAYLAND_SOCKET
pids=
cleanup() {
    result=$?
    for pid in $pids; do kill "$pid" 2>/dev/null || true; done
    for pid in $pids; do wait "$pid" 2>/dev/null || true; done
    if [ "$result" != 0 ]; then
        for log in "$work"/*.log "$SHAREVIBEX_HOME"/data/diagnostic.log; do
            if [ -f "$log" ]; then tail -20 "$log"; fi
        done
    fi
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
mkdir -p "$HOME" "$TMPDIR" "$XDG_CONFIG_HOME/xdg-desktop-portal" "$XDG_CONFIG_HOME/xdg-desktop-portal-wlr"
install -d -m 700 "$XDG_RUNTIME_DIR"
printf 'xwayland disable\noutput HEADLESS-1 mode 1024x768\n' > "$work/sway.conf"
printf '[preferred]\ndefault=wlr\n' > "$XDG_CONFIG_HOME/xdg-desktop-portal/sway-portals.conf"
printf '[screencast]\nchooser_type=none\n' > "$XDG_CONFIG_HOME/xdg-desktop-portal-wlr/config"
sway -c "$work/sway.conf" > "$work/sway.log" 2>&1 & pids="$! $pids"
for attempt in $(seq 1 50); do
    WAYLAND_DISPLAY=$(find "$XDG_RUNTIME_DIR" -type s -name 'wayland-*' -printf '%f\n' | head -n 1)
    SWAYSOCK=$(find "$XDG_RUNTIME_DIR" -type s -name 'sway-ipc.*' | head -n 1)
    if [ -n "$WAYLAND_DISPLAY" ] && [ -n "$SWAYSOCK" ]; then break; fi
    sleep .1
done
test -n "$WAYLAND_DISPLAY" && test -n "$SWAYSOCK"
export WAYLAND_DISPLAY SWAYSOCK
dbus-update-activation-environment HOME XDG_CONFIG_HOME XDG_RUNTIME_DIR XDG_CURRENT_DESKTOP XDG_SESSION_TYPE WAYLAND_DISPLAY
pipewire > "$work/pipewire.log" 2>&1 & pids="$! $pids"
wireplumber > "$work/wireplumber.log" 2>&1 & pids="$! $pids"
"$image" --appimage-extract-and-run --diagnostics > "$work/app.log" 2>&1 &
app=$!
pids="$app $pids"

wait_title() {
    for attempt in $(seq 1 120); do
        if swaymsg -t get_tree | grep -q "$1"; then return; fi
        sleep .25
    done
    return 1
}
wait_title '"name": "ShareVibeX"'
swaymsg -t get_tree | grep -q '"app_id": "sharevibex"'
# Give the client time to bind the virtual keyboard each time wtype creates it.
wtype -s 600 -M ctrl -k r -m ctrl -s 600
wait_title 'Select a region'
swaymsg '[title=".*Select a region.*"] focus' >/dev/null
wtype -s 600 -M ctrl -k a -m ctrl -s 600
wtype -s 600 -k Return -s 600
for attempt in 1 2 3 4 5 6 7 8 9 10; do
    if timeout 2 wl-paste --type image/png > "$work/capture.png" 2>/dev/null; then break; fi
    sleep .3
done
dimensions=$(ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 "$work/capture.png")
test "$dimensions" = 1024,768
wait_title '"name": "ShareVibeX"'
swaymsg '[title="^ShareVibeX$"] kill' >/dev/null
timeout 8 tail --pid="$app" -f /dev/null
wait "$app"
echo "Wayland AppImage: native launcher, ScreenCast/PipeWire, copied PNG $dimensions, exited."
