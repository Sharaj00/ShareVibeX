#!/bin/sh
set -eu
root=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)
cd "$root"

test "$(uname -m)" = x86_64 || { echo 'The AppImage build requires x86-64 Linux.' >&2; exit 1; }
for command in dotnet cc pkg-config mksquashfs desktop-file-validate sha256sum readelf dpkg-query ldd; do
    command -v "$command" >/dev/null || { echo "Build tool missing: $command" >&2; exit 1; }
done

version=$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' src/ShareVibeX.App/ShareVibeX.App.csproj | tr -d '\r')
test -n "$version"
output_dir=${1:-"$root/dist"}
mkdir -p -- "$output_dir"
output_dir=$(CDPATH= cd -- "$output_dir" && pwd)
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
trap 'exit 1' HUP INT TERM
appdir="$work/AppDir"
payload="$appdir/usr/lib/sharevibex"
licenses="$appdir/third-party-licenses"
mkdir -p "$payload/tools" "$payload/native/bin" "$licenses" "$appdir/usr/bin"

pinned_asset() {
    asset=$1
    url=$2
    hash=$3
    if [ -z "$asset" ]; then
        asset="$work/${url##*/}"
        curl -fsSL --retry 2 "$url" -o "$asset"
    fi
    printf '%s  %s\n' "$hash" "$asset" | sha256sum -c - >&2
    printf '%s\n' "$asset"
}
runtime=$(pinned_asset "${APPIMAGE_RUNTIME:-}" \
    https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64 \
    617aa77314d57c8b8e4fae9c3f0b35af7b30d5529cb69e98f64f92510ed98a46)
icu_version=78.3
icu=$(pinned_asset "${ICU_ARCHIVE:-}" \
    "https://github.com/unicode-org/icu/releases/download/release-$icu_version/icu4c-$icu_version-Ubuntu22.04-x64.tgz" \
    9c8abe58a20cf82ea22341d8125272094f7fca2414173cbc2d8742feb84566a2)
ffmpeg_name=ffmpeg-n8.1.3-27-g8dca1586f4-linux64-gpl-8.1
ffmpeg=$(pinned_asset "${FFMPEG_ARCHIVE:-}" \
    "https://github.com/BtbN/FFmpeg-Builds/releases/download/autobuild-2026-10-31-12-59/$ffmpeg_name.tar.xz" \
    41e9c565594c390622cf968d82fa4135d9e9a11d06c1515644288cbc844e3380)

export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish src/ShareVibeX.App -c Release -r linux-x64 --self-contained --nologo \
    -p:ShareVibeXLinux=true -p:AppLocalIcuVersion="$icu_version" -p:RestoreLockedMode=true -p:DebugType=None -o "$payload"
cc -std=gnu11 -O2 -Wall -Wextra -Werror scripts/linux/capture.c -o "$payload/native/bin/sharevibex-capture" \
    $(pkg-config --cflags --libs gio-unix-2.0 gstreamer-app-1.0 gstreamer-video-1.0)
tar -xzf "$icu" -C "$work" "icu/usr/local/lib/libicudata.so.$icu_version" \
    "icu/usr/local/lib/libicuuc.so.$icu_version" "icu/usr/local/lib/libicui18n.so.$icu_version" \
    "icu/usr/local/share/icu/$icu_version/LICENSE"
install -m 644 "$work/icu/usr/local/lib/"*.so."$icu_version" "$payload/"
for library in icudata icuuc icui18n; do
    ln -s "lib$library.so.$icu_version" "$payload/lib$library.so.${icu_version%%.*}"
done
install -D -m 644 "$work/icu/usr/local/share/icu/$icu_version/LICENSE" "$licenses/ICU-$icu_version/LICENSE"
tar -xJf "$ffmpeg" -C "$work" "$ffmpeg_name/bin/ffmpeg" "$ffmpeg_name/LICENSE.txt"
install -m 755 "$work/$ffmpeg_name/bin/ffmpeg" "$payload/native/bin/"
install -D -m 644 "$work/$ffmpeg_name/LICENSE.txt" "$licenses/FFmpeg-$ffmpeg_name/LICENSE.txt"
sh scripts/linux/bundle-native.sh "$payload" "$licenses/linux-native"

install -m 755 scripts/linux/native-tool "$payload/tools/"
for tool in ffmpeg pactl pacat; do ln -s native-tool "$payload/tools/$tool"; done
ln -s tools/native-tool "$payload/sharevibex-capture"
"$payload/tools/ffmpeg" -hide_banner -devices | grep -q 'pulse'

# Keep bundled native tools and libraries within the AppImage's libc baseline.
glibc=$({ readelf --version-info "$payload/"libicu*.so."$icu_version"
    find "$payload/native" -type f \( -name '*.so*' -o -path '*/bin/*' \) -exec readelf --version-info {} +; } |
    sed -n 's/.*Name: GLIBC_\([0-9.]*\).*/\1/p' | sort -V | tail -n 1)
test "$(printf '%s\n' "$glibc" 2.34 | sort -V | tail -n 1)" = 2.34 ||
    { echo "Bundled libraries need glibc $glibc. Use the documented build baseline." >&2; exit 1; }

install -m 755 scripts/linux/AppRun "$appdir/AppRun"
ln -s ../../AppRun "$appdir/usr/bin/ShareVibeX"
install -m 644 scripts/linux/sharevibex.desktop "$appdir/sharevibex.desktop"
desktop-file-validate "$appdir/sharevibex.desktop"
install -m 644 src/ShareVibeX.App/Assets/camera.svg "$appdir/sharevibex.svg"
ln -s sharevibex.svg "$appdir/.DirIcon"
cp LICENSE LINUX.md THIRD-PARTY-NOTICES.md "$appdir/"
cp -R third-party-licenses/. "$licenses/"
rm -f "$payload"/*.pdb

epoch=${SOURCE_DATE_EPOCH:-0}
mksquashfs "$appdir" "$work/payload.squashfs" -noappend -all-root -all-time "$epoch" -mkfs-time "$epoch" \
    -comp zstd -Xcompression-level 12 -no-progress -processors 2
name="ShareVibeX-$version-linux-x86_64.AppImage"
temporary=$(mktemp "$output_dir/.ShareVibeX-AppImage.XXXXXX")
trap 'rm -f -- "$temporary"; rm -rf -- "$work"' EXIT
cat "$runtime" "$work/payload.squashfs" > "$temporary"
chmod 755 "$temporary"
"$temporary" --appimage-version
mv -f -- "$temporary" "$output_dir/$name"
(cd "$output_dir" && sha256sum "$name" > "$name.sha256")
printf '%s\n' "$output_dir/$name"
