# ShareVibeX

ShareVibeX is a portable screen capture and recording tool for Windows 11. It was built in C# and Avalonia with AI-assisted development.

[Download the Windows x64 release](https://github.com/Sharaj00/ShareVibeX/releases/latest)

## What it does

- **Capture shortcuts.** The general shortcut opens live region selection. Screenshot mode freezes the full desktop before region selection. Optional shortcuts open screenshot, video or OCR region selection directly. Only the general capture shortcut is assigned by default; configure or clear the others from General > Hotkeys. Recording and OCR start after confirmation. Enter or Ctrl+C in general selection copies a fresh screenshot directly.
- **In-place screenshot editing.** Draw, annotate with text and arrows, and outline, fill, or blur shapes. Save as PNG, JPEG, or WebP.
- **Screen text OCR.** Select a region with the general capture shortcut, choose OCR, select the recognition language in its dropdown, then press Copy, Enter or Ctrl+C. Choose the default language and install its models under Settings → OCR; Test verifies actual recognition. Russian uses PP-OCRv5 Cyrillic recognition with the PP-OCRv6 small detector. Other listed languages share the multilingual PP-OCRv6 small recognizer. Confidence, line breaks and orientation are configurable. Recognition runs locally using RapidOcrNet. Translation is deferred.
- **Region recording.** Record with system audio, microphone, both, or neither. Configure FFmpeg encoders, containers, quality, frame rate, and scaling. Animated export supports GIF, WebP, and APNG.
- **In-place video preview.** Pause, seek, step through frames, and keep or remove an A–B range. Copy the edited file to the clipboard or save it to a folder.
- **Portable preferences.** A tray menu, English and Russian interfaces, Windows system and AMOLED themes, configurable capture outlines, and optional capture history.

Windows Graphics Capture and GDI are available for screenshots and structured recordings. Eligible single-monitor GDI and SDR WGC recordings can follow a movable region without restarting the encoder. In true exclusive fullscreen, the capture shortcut copies the monitor image directly.

## Getting started on Windows

1. Extract the entire ZIP into a writable folder and run `ShareVibeX.App.exe`. The app opens in the system tray.
2. Press **PrintScreen** or choose **Capture region** from the tray menu. To change the shortcut, click the current combination in **Settings → General**.
3. To record video, use a compatible FFmpeg build. **Settings → Capture → Media** shows the detected executable. Click the path to select a different one and use **Test** to inspect its capabilities.

Screenshots require no FFmpeg. The portable Windows build includes the .NET runtime. FFmpeg is discovered separately and is not bundled. The [FFmpeg download page](https://ffmpeg.org/download.html) lists available builds.

Settings live in `settings.json` next to the executable. Older `data/settings.json` profiles are read if the new file is absent. Keep the `libs` directory beside the executable. The default output folder is `Screenshots` in your Windows Pictures folder. General settings control monthly subfolders and whether Copy and Save add results to History.

OCR Install requires internet access and writes verified model files under `ocr/ppocrv6-small` beside the launcher. Choose Russian in Settings → OCR and press Install to add its recognizer and dictionary; existing multilingual files are preserved. Keep this folder when moving the portable app. You can choose another model folder; relative paths use the launcher folder. Test checks the four files required by the selected language and recognizes generated sample text, including Cyrillic for Russian, without reading the screen or changing the clipboard. The toolbar language applies to the current capture; the settings language is the default for new captures. OCR Copy captures a fresh region and leaves the clipboard unchanged on recognition failure or an empty result; it does not add an image to History.

## Build from source

Use PowerShell 7 and the .NET SDK pinned in [global.json](global.json).

```powershell
./scripts/build.ps1
./scripts/publish.ps1
```

The build runs the automated tests. Publishing creates the portable Windows x64 ZIP under `dist`. See the [Windows verification checklist](docs/testing/WGC-video-manual.md). The [0.5.1 recording notes](docs/recording-settings.md) are historical.

## Linux

The Linux adaptation plan has been canceled. Notes on the existing experimental AppImage are retained in [LINUX.md](LINUX.md).

## License

ShareVibeX is distributed under the [GNU General Public License v3.0](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.md) for dependency and artwork attribution.
