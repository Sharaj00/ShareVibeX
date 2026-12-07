#!/bin/sh
set -eu

payload=$1
licenses=$2
native="$payload/native"
multiarch=$(cc -print-multiarch)
system_lib="/usr/lib/$multiarch"
plugins=$(pkg-config --variable=pluginsdir gstreamer-1.0)
scanner=$(dpkg-query -L libgstreamer1.0-0 | sed -n '/\/gst-plugin-scanner$/p')
mkdir -p "$native/lib" "$native/gstreamer" "$native/pipewire" "$native/pipewire-config" \
    "$native/spa/support" "$native/spa/audioconvert" "$licenses"
inputs=$(mktemp)
trap 'rm -f -- "$inputs" "$inputs.paths" "$inputs.elf"' EXIT

copy() {
    install -m "$1" "$2" "$3"
    printf '%s\n' "$2" >> "$inputs"
}

for plugin in coreelements app videoconvert pipewire ximagesrc; do
    file="$plugins/libgst$plugin.so"
    if [ "$plugin" = videoconvert ] && [ ! -f "$file" ]; then file="$plugins/libgstvideoconvertscale.so"; fi
    copy 644 "$file" "$native/gstreamer/"
done
copy 755 "$scanner" "$native/bin/"
copy 755 "$(command -v pactl)" "$native/bin/"
copy 755 "$(command -v pacat)" "$native/bin/"

config=/usr/share/pipewire/client.conf
copy 644 "$config" "$native/pipewire-config/"
modules=$(sed -n 's/^[[:space:]]*{ name = \(libpipewire-module-[a-z-]*\).*/\1/p' "$config")
test -n "$modules"
for module in $modules; do
    copy 644 "$system_lib/pipewire-0.3/$module.so" "$native/pipewire/"
done
copy 644 "$system_lib/spa-0.2/support/libspa-support.so" "$native/spa/support/"
copy 644 "$system_lib/spa-0.2/audioconvert/libspa-audioconvert.so" "$native/spa/audioconvert/"

cp "$inputs" "$inputs.paths"
find "$native" -type f \( -name '*.so*' -o -path "$native/bin/*" \) -print > "$inputs.elf"
while IFS= read -r file; do
    linked=$(ldd "$file")
    if printf '%s\n' "$linked" | grep -q 'not found'; then printf '%s\n' "$linked" >&2; exit 1; fi
    printf '%s\n' "$linked" | awk '$2 == "=>" && $3 ~ /^\// { print $1, $3 }'
done < "$inputs.elf" > "$inputs"
sort -u "$inputs" > "$inputs.elf"
while read -r library path; do
    case "$library" in
        libc.so.*|libm.so.*|libmvec.so.*|libdl.so.*|libpthread.so.*|librt.so.*|libresolv.so.*|libutil.so.*|libanl.so.*|libgcc_s.so.*|ld-linux*) continue ;;
    esac
    install -m 644 "$path" "$native/lib/$library"
    printf '%s\n' "$path" >> "$inputs.paths"
done < "$inputs.elf"

sort -u "$inputs.paths" | while IFS= read -r path; do
    resolved=$(readlink -f "$path")
    # Jammy package metadata may use /lib for paths visible through the /usr/lib symlink.
    dpkg-query -S "$path" "$resolved" "${resolved#/usr}" 2>/dev/null || true
done | sed -n 's/: .*//p' | sort -u | while IFS= read -r package; do
    name=${package%%:*}
    copyright="/usr/share/doc/$name/copyright"
    if [ -f "$copyright" ]; then install -m 644 "$copyright" "$licenses/$name.copyright"; fi
    dpkg-query -W -f='${binary:Package}\t${Version}\t${source:Package}\n' "$package"
done > "$licenses/packages.tsv"
