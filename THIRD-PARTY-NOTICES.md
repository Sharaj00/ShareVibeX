# Third-party notices

ShareVibeX's application code is GPL-3.0-or-later. Third-party components retain their original licenses.

The portable application uses Avalonia 12.1.4 including Avalonia.Controls.ColorPicker (MIT), MicroCom.Runtime (MIT), SkiaSharp with native Skia (MIT and upstream notices), HarfBuzzSharp with native HarfBuzz (MIT and upstream notices), ANGLE native libraries (BSD-style and bundled upstream notices), and .NET 10 (MIT and upstream notices). Some platform assemblies from Avalonia.Desktop are shared across targets; the packaged Windows app uses the Windows backend. Tmds.DBus.Protocol (MIT) is a transitive desktop dependency.

Exact transitive versions are pinned in `src/ShareVibeX.App/packages.lock.json`. Full available license/notice files, package metadata, and upstream license texts are included in `third-party-licenses`. The .NET runtime's own LICENSE/ThirdPartyNotices files are included in the self-contained output as supplied by Microsoft.

Local OCR uses [RapidOcrNet 4.2.0](https://github.com/BobLd/RapidOcrNet) (Apache-2.0), a .NET port of RapidAI RapidOCR with attribution to RapidOCR, PdfPig and PContour. It adds Microsoft.ML.OnnxRuntime 1.29.0 (MIT and bundled third-party notices), Clipper2 2.0.0 (Boost Software License 1.0), and SkiaSharp native dependencies (MIT and upstream notices). The application selects PP-OCRv6 small explicitly; the library's bundled PP-OCRv5 models are excluded from build assets.

OCR Install downloads the PaddleOCR PP-OCRv6 small detector, PP-OCRv5 orientation classifier and the selected recognizer/dictionary (Apache-2.0) from the [RapidAI model collection, v3.10.0](https://www.modelscope.cn/models/RapidAI/RapidOCR/files?Revision=v3.10.0). Russian selects `cyrillic_PP-OCRv5_rec_mobile.onnx` with `ppocrv5_cyrillic_dict.txt`; the other listed languages share PP-OCRv6 small recognition. SHA-256 checks pin all downloaded artifacts. Sources and hashes are recorded in `src/ShareVibeX.App/Ocr/OcrService.cs`; [RapidOCR model license attribution](https://rapidai.github.io/RapidOCRDocs/main/en/model_licenses/). These models are downloaded on request and are not bundled with the app.

The Linux AppImage adds Avalonia.Wayland 12.1.4 and NWayland 0.11.0 (MIT). Managed Linux dependencies are pinned in `src/ShareVibeX.App/packages.linux.lock.json`. The official AppImage type-2 runtime (MIT) includes statically linked dependencies. [AppImage runtime source and build recipes](https://github.com/AppImage/type2-runtime/tree/fedfad5)

The Linux package bundles ICU 78.3, the BtbN FFmpeg GPL build at commit `8dca1586f4`, and GStreamer, GLib, PipeWire and PulseAudio client libraries from the Ubuntu 22.04 build environment. The package includes the upstream ICU and FFmpeg licenses and records the Ubuntu binary and source package names and versions under `third-party-licenses/linux-native`. [ICU release](https://github.com/unicode-org/icu/releases/tag/release-78.3) · [FFmpeg build and sources](https://github.com/BtbN/FFmpeg-Builds/releases/tag/autobuild-2026-10-31-12-59) · [Ubuntu source packages](https://launchpad.net/ubuntu/jammy/+sources)

Windows audio recording uses NAudio.Wasapi 2.3.0 and NAudio.Core 2.3.0 (MIT, Mark Heath). Package metadata and the upstream license from package repository commit c89fee940ee6f8d7374d18714a6b85d8b7a18ab0 are included in third-party-licenses/NAudio-2.3.0.

The WGC build foundation adds Windows SDK .NET targeting package 10.0.19041.57 and its Microsoft.Windows.SDK.NET / WinRT.Runtime projections (Microsoft Windows SDK package terms; the linked SDK license and package metadata are included in third-party-licenses/Microsoft.Windows.SDK.NET.Ref-10.0.19041.57). The targeting pack is a build dependency; required managed runtime projections are copied into self-contained output. Windows system graphics DLLs are supplied by Windows, not redistributed with this app.

Direct3D bindings use Vortice.Direct3D11, Vortice.DXGI and Vortice.DirectX 3.8.3 (MIT), Vortice.Mathematics 2.1.0 (MIT), and their pinned SharpGen.Runtime / SharpGen.Runtime.COM 2.4.2-beta dependencies (MIT). Exact package metadata, attribution and upstream license texts from each package's repository commit are included under third-party-licenses. These bindings do not themselves enable WGC capture before the native implementation is integrated.

Development-only xUnit and Microsoft.NET.Test.Sdk dependencies are not shipped in the portable app. Tests use real Windows capture and clipboard only in the opt-in Windows smoke harness.

Reference projects, not bundled application dependencies at this stage:

- ShareX: https://github.com/ShareX/ShareX — GPL-3.0; no source copied in stage 1.
- FFmpeg: https://ffmpeg.org/ — Windows uses an external FFmpeg. The license of a separately selected executable depends on its build.

## Camera icon

Solar Camera Broken by 480 Design, supplied as an SVG Repo asset. ShareVibeX converts the artwork to ICO and recolors the tray variants. The artwork is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See the [Solar collection and attribution](https://icon-sets.iconify.design/solar/).
