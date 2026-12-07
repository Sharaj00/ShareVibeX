#!/bin/sh
set -eu
image=$(readlink -f -- "${1:?Pass the x86-64 AppImage}")
if [ "${SHAREVIBEX_XVFB:-}" != 1 ]; then
    exec xvfb-run -a -s '-screen 0 1024x768x24' env SHAREVIBEX_XVFB=1 dbus-run-session -- sh "$0" "$image"
fi

work=$(mktemp -d)
profile="$work/Профиль ShareVibeX"
app=
cleanup() {
    result=$?
    if [ -n "$app" ]; then kill "$app" 2>/dev/null || true; wait "$app" 2>/dev/null || true; fi
    cat "$work/app.log"
    if [ "$result" != 0 ]; then
        if [ -f "$profile/data/diagnostic.log" ]; then cat "$profile/data/diagnostic.log"; fi
        find "$profile" -name manifest.json -exec cat {} \;
    fi
    rm -rf -- "$work"
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
unset WAYLAND_DISPLAY WAYLAND_SOCKET
export XDG_SESSION_TYPE=x11 SHAREVIBEX_HOME="$profile"
export XDG_RUNTIME_DIR="$work/runtime"
export TMPDIR="$work/tmp"
export PULSE_SERVER="unix:$work/no-pulse"
install -d -m 700 "$XDG_RUNTIME_DIR"
install -d -m 700 "$TMPDIR"
mkdir -p "$SHAREVIBEX_HOME"
printf '%s\n' '{"SchemaVersion":2,"Recording":{"AudioSource":"Microphone","FrameRate":15,"Preset":"ultrafast"}}' > "$SHAREVIBEX_HOME/settings.json"

mkdir "$work/path"
for utility in dirname mkdir readlink; do ln -s "$(command -v "$utility")" "$work/path/$utility"; done
PATH="$work/path" "$image" --appimage-extract-and-run --diagnostics >"$work/app.log" 2>&1 &
app=$!
window() { timeout 20 xdotool search --sync --onlyvisible --name "$1" | head -n 1; }
launcher=$(window '^ShareVibeX$')
test -n "$launcher"
xdotool windowfocus "$launcher" key ctrl+r
editor=$(window 'Select a region')
test -n "$editor"
xdotool windowfocus "$editor" key ctrl+a Return
for attempt in 1 2 3 4 5; do
    if timeout 3 xclip -selection clipboard -t image/png -o >"$work/capture.png" 2>/dev/null; then break; fi
    sleep 1
done
dimensions=$(ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0 "$work/capture.png")
test "$dimensions" = 1024,768
xdotool windowfocus "$launcher" key ctrl+r
editor=$(window 'Select a region')
test -n "$editor"
xdotool windowfocus "$editor" key ctrl+a v
sleep 1
xdotool key Return
launcher=$(window '^ShareVibeX$')
test -n "$launcher"
# Pause finalizes the first segment. Wait for it before resuming.
for attempt in 1 2 3 4 5 6 7 8 9 10 11 12; do
    partial=$(find "$SHAREVIBEX_HOME" -name segment-000001.partial.mp4 -size +0c -print -quit)
    if [ -n "$partial" ]; then break; fi
    sleep 1
done
test -n "$partial"
sleep 2
xdotool windowfocus "$launcher" key ctrl+p
for attempt in 1 2 3 4 5 6 7 8 9 10; do
    segment=$(find "$SHAREVIBEX_HOME" -name segment-000001.mp4 -print -quit)
    if [ -n "$segment" ]; then break; fi
    sleep 1
done
test -n "$segment"
sleep 1
xdotool windowfocus "$launcher" key ctrl+p
for attempt in 1 2 3 4 5 6 7 8 9 10; do
    if [ -s "$(dirname "$segment")/segment-000002.partial.mp4" ]; then break; fi
    sleep 1
done
test -s "$(dirname "$segment")/segment-000002.partial.mp4"
sleep 2
xdotool windowfocus "$launcher" key ctrl+r
preview=$(window 'Preview')
test -n "$preview"
recording=$(find "$SHAREVIBEX_HOME" -name capture.mp4 -print -quit)
test -n "$recording"
streams=$(ffprobe -v error -show_entries stream=codec_type,r_frame_rate -of csv=p=0 "$recording")
test "$streams" = video,15/1
test -f "$(dirname "$recording")/segment-000002.mp4"
echo "X11 recording: two silent segments assembled at 15 FPS."

# The preview close prompt focuses Continue Editing. Discard is the preceding button.
xdotool windowfocus "$preview" key Escape
sleep .5
xdotool key shift+Tab Return
sleep .5
xdotool windowfocus "$launcher" key ctrl+q
for attempt in 1 2 3 4 5; do
    if ! kill -0 "$app" 2>/dev/null; then break; fi
    sleep 1
done
if kill -0 "$app" 2>/dev/null; then echo 'AppImage did not exit.' >&2; exit 1; fi
wait "$app"
app=
echo "X11 AppImage: opened, captured $dimensions pixels, copied PNG, exited."
