# Experimental Linux build

The Linux adaptation plan has been canceled. The source retains an experimental x86-64 AppImage build for Wayland and X11. The public 0.18.2 release provides a Windows x64 package.

The experimental launcher opens a visible window for capture and settings. Wayland capture requires a working XDG Desktop Portal ScreenCast backend, a session bus and PipeWire. X11 capture uses the X11 backend. Recording audio requires a PulseAudio-compatible service. Desktop support depends on the compositor and host services.

To reproduce the experimental AppImage, use Ubuntu 22.04 x86-64, the .NET SDK pinned in [global.json](global.json), a C compiler, pkg-config, GIO and GStreamer development packages, squashfs-tools, desktop-file-utils and binutils. Run `sh scripts/publish-linux.sh` from the repository root. The script verifies pinned external assets and writes the AppImage and its SHA-256 file to `dist`.

See the [portability assessment](docs/linux-portability-assessment.md) for historical context and desktop verification scenarios.
