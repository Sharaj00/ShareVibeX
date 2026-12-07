# Changelog

## 0.18.2 — 2026-12-07

- Freeze the desktop before screenshot region selection and add optional direct shortcuts for screenshot, video and OCR.
- Keep movable Windows video recording running when live frame acquisition falls behind its schedule. Fill gaps in constant-frame-rate output.
- Add optional recording startup retries under Capture / Media. Show the terminal recording error and diagnostic log in a separate window.

- Add supported-language dropdowns to the OCR toolbar and settings. Route Russian to the official PP-OCRv5 Cyrillic recognizer and dictionary; install and test the model files required by the selected language.

- Add OCR as a third capture mode, with Copy and Enter/Ctrl+C copying recognized text from the selected region.
- Add an OCR settings tab with portable model installation, integrity checks, a real recognition readiness test, confidence, line breaks and orientation controls. Recognition uses RapidOcrNet locally with PP-OCRv6 small and an additional Cyrillic recognizer for Russian.

- Encode structured recordings and re-encoded exports at a constant configured frame rate. Repeat frames when the capture input falls behind.
- Mark the transparent Windows selection overlay as a tool window so Chromium web content can stay visible during live region selection.
- Log recording failures, unexpected stops, and unhandled exceptions automatically. Keep verbose capture tracing opt-in.
- Write diagnostic.log beside the Windows launcher. Enable detailed logging in General and view it in the Logs tab.
- Retain the experimental x86-64 Linux AppImage build in the source tree. Release binaries target Windows x64.
- Bundle ICU, GStreamer capture plugins, FFmpeg, and PulseAudio client tools in the Linux AppImage.

## 0.18.1 — 2026-11-06

- Use fixed capture for regions that leave at most two pixels of movement on either axis.
- Write terminal recording errors to the diagnostic log.
- Limit the portable ZIP to the launcher, runtime libraries, and license files. Provide sources as a separate release asset.

## 0.18.0 — 2026-11-05

- Add live region movement for structured WGC recording on one SDR monitor. Keep the encoder and audio streams open during a move.

- Show the region move grip from video setup through recording and finalization.
- Place application libraries in libs and save settings.json beside the launcher. Read legacy settings from data when the root file is absent.

- Combine image and video settings in the Capture / Media tab.
- Use a consistent row height throughout General.

- Adopt the supplied 0.17.5 settings as the fresh-install and reset defaults.
- Fit General in two columns and compact the Capture pages. Keep page scrolling in History.

- Prepare FFmpeg during the countdown, show the remaining seconds on the recording control, and allow a per-recording wheel override. Set the default in Capture / Media.
- Use tooltips in Selection and Overlays. Explain Auto for Preset and Tune and group audio devices under Devices.
- Choose the frame color from a palette and sample screenshot colors with an eyedropper.

- Center the mode picker and video setup using their arranged size.
- Use a narrower fixed-size settings window with rounded corners.
- Add live capture outline preview and thickness settings.

- Show the current Windows administrator status in General, with guidance for capturing elevated applications.
- Center capture toolbars beneath the selected region where space permits.
- Describe Preset and Tune based on the selected encoder.

- Apply settings automatically and preserve changes across tabs and when closing the settings window.
- Adjust recording FPS with the mouse wheel and toggle cursor visibility before recording starts.
- Prioritize the capture hotkey on the UI thread and log requests diverted or rejected before selection starts.
- Show the region selector without initial activation when the foreground window covers a monitor.
- Copy the foreground monitor directly when Windows reports exclusive Direct3D fullscreen, avoiding the focus change and display-mode reset caused by an interactive overlay.
- Log receipt of the Windows global shortcut when diagnostics are enabled.
- Keep the current and immediately previous portable builds. Preserve portable data and tools separately before pruning older builds.

## 0.17.1 — 2026-11-05

- First public portable Windows x64 release.
- Added top-level settings tabs, an interactive shortcut field, and expandable notification settings.
- Included the English README and the Wayland-first Linux port plan.
