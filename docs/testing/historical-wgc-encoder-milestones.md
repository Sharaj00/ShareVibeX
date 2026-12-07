## Historical WGC and encoder milestones

- User confirms WGC screenshots work in0.12.1; this does not establish all HDR/mixed-DPI acceptance cases. Video WGC batch1 queries -h filter=gfxcapture only when listed, preserves GDI if optional help fails, and checks actual hmonitor/crop/cursor/fps/output/resize options plus hwdownload/format. No native capture/device execution. Video source remains gdigrab until later integration.
- Video WGC probe batch internal suite:485 passed (126 Core/359 App), zero build warnings/errors. Published portable release remains0.12.1; no runtime video WGC source is connected yet.

- Video WGC source batch: WgcVideoSource builds validated lavfi graphs from physical regions/HMONITOR numeric handles (no FFmpeg index assumption). Single monitor uses relative edge crops; multiple/partial monitor regions use BGRA hwdownload, RGB overlays on a fixed black canvas, then fps. Existing output scale/audio maps stay in FfmpegCommandBuilder. Windows resolver checks selected SDR monitors and rechecks topology. Not runtime-wired; published release still0.12.1.
- Video source batch internal suite:493 passed (131 Core/362 App), Release build zero warnings/errors; read-only review no findings. Native video graph and A/V timing are not verified.





- Encoder profile batch: RecordingOptions.EncoderProfiles optionally stores rate control/quality/bitrate/preset/tune/additional arguments per VideoEncoder. SwitchEncoder clones the map and captures outgoing current values; unseen codecs use default encoding values, shared audio/scale/container untouched. UI Apply restores every control under syncing guard. Active top-level options remain authoritative for legacy JSON and are captured on next switch. Validate checks inactive profiles without recursion into their map.
- Encoder profiles verification:513 tests passed (135 Core/378 App), Release build zero warnings/errors; docs/testing/encoder-profiles.md. No native encoding check.

- Encoder expansion batch: append-only enum IDs add HevcQsv/HevcAmf, Libvpx/LibvpxVp9, Libsvtav1/LibaomAv1, Libxvid. Shared AddEncoding covers capture, segment assembly and export. VPx/AOM use cpu-used, SVT numeric preset, Xvid q:v; no x264 preset/tune leakage. Quality ranges vary (VPx/AV1 0..63, Xvid1..31); Apply sets numeric bounds before restoring profile values. VP8 requires Matroska; inactive profiles validate encoding fields independently of current container. Actual encoder presence is checked by existing preflight; private option help/hardware execution remains future verification. Public archive still0.12.3.




- Encoder enum-help batch: private AVOption blocks are separated by typed option rows; named/numeric constants are validated only within their owning option. Alias numeric values also obey declared numeric ranges. String options with no enumerated help remain checked by existing static presets/tunes; symbolic ranges still not parsed.532 tests passed (154 Core/378 App), Release zero warnings/errors; no real FFmpeg/devices. Published0.12.3 unchanged.



- SVX-025 native cause confirmed by user: selected FFmpeg reports libsvtav1 unrecognized (absent encoder), not a header parser failure. Structured preflight now checks listed encoder first, before private help/source/audio/process; Test FFmpeg skips nonexistent help and displays missing capability. Choose available libaom or external FFmpeg with SVT; never silently substitute/install.
- Missing-encoder diagnostic verification:548 tests passed (166 Core/382 App), zero build warnings/errors. TestResults/svt-missing-encoder-build.log. Public portable remains0.13.1; FFmpeg installation unchanged.
