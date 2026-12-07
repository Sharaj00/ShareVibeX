# OCR mode verification

## Implementation

- General region selection offers Screenshot, Video and OCR. OCR Copy, Enter and Ctrl+C acquire a fresh desktop frame with overlays hidden, crop only the selected region and publish plain text. Escape cancels recognition. Empty output and recognition errors keep the selection open and leave the clipboard unchanged. OCR does not create screenshot history entries.
- The OCR toolbar has a supported-language dropdown beside Copy. It applies to the current capture and synchronizes across monitor toolbars. Settings → OCR saves the default language for new captures and has a model folder picker, Install/Test, confidence (0–1), line breaks and upside-down text correction. Settings autosave through the existing portable settings transaction.
- RapidOcrNet 4.2.0 runs on CPU using ONNX Runtime. Models are loaded only for OCR requests. Installation selects the recognizer and dictionary for the requested language: Russian uses PP-OCRv5 Cyrillic; the other listed languages share PP-OCRv6 small multilingual recognition. Both use the PP-OCRv6 small detector and PP-OCRv5 orientation classifier. The supported route list comes from RapidOCR v3.10.0; aliases are deduplicated. All downloads pass SHA-256 checks before existing model files are replaced; temporary files are removed on failure. The model CDN requires a non-empty User-Agent; the client identifies itself as ShareVibeX.
- Install always targets `ocr/ppocrv6-small` under the portable launcher directory and selects that relative path after success. Other model folders can be selected for recognition and testing. Installing Russian preserves existing multilingual files; both sets can coexist (six files total). Install/Test state follows the selected language's four required files. The built-in Test checks their hashes and recognizes generated `Привет мир 123` for Russian or `RapidOCR 123` for other languages without accessing the desktop or clipboard.
- PP-OCRv6 small itself has no Cyrillic recognition and has no English-only language switch. Choosing Russian explicitly routes to the additional Cyrillic recognizer. Existing settings without a Language property retain the original multilingual route. Selecting an uninstalled route gives instructions for installing that language, without silently substituting another model. Translate is deferred.

## Verified on 2026-11-14

- `scripts/build.ps1`: locked restore, Release build with zero warnings/errors; 190 Core and 457 App tests passed (647 total).
- OCR regression coverage: legacy settings/defaults, option persistence and invalid-value protection, line formatting, fresh OCR capture, rejection of image export in OCR mode, button and keyboard copy, retry after empty/failed recognition, settings autosave and install state, installer success and checksum failure without overwriting existing models.
- An isolated probe used the actual application installer, downloaded all four model files, verified their hashes and passed the actual detector/classifier/recognizer readiness test on generated text. Probe data stays under ignored `.tools/ocr-probe`; no production settings were modified.
- Focused diff whitespace check passed with CRLF recognized. Existing unrelated working-tree changes were preserved. No commit or publication was performed.

## Language selection verification — 2026-11-14

- Locked restores passed for the App and Core test project graphs. Release builds of App tests, Core tests and the Windows smoke project completed with zero warnings/errors. The root solution file was already absent in the current working tree, so equivalent checks used the individual project files without restoring the deleted solution.
- 194 Core tests and 471 App tests passed; two additional focused English/Russian layout tests passed after being added. New regressions cover unique/validated language routes, preservation of the legacy multilingual default, model requirements per language, default-language persistence, toolbar-to-recognizer forwarding and Enter handling while choosing a language.
- The real installer downloaded and verified the official Cyrillic recognizer and dictionary. The actual detector/classifier/recognizer pipeline passed `Привет мир 123` and the multilingual `RapidOCR 123` readiness checks. The generated test image is 800 × 160; the previous smaller layout caused the Cyrillic model to split the sample differently and misread a character, producing a false failure. This checks runtime readiness rather than accuracy on arbitrary screen text.
- Real-screen and system-clipboard acceptance after adding language selection remains unverified.

## Manual acceptance remaining

1. In the real portable Windows build, open Settings → OCR, select Russian and press Install. Confirm the existing multilingual files remain, the button changes to Test and Test reports readiness. Switch to the multilingual route and test it too. Move the portable folder and repeat Test using the saved relative model path.
2. On a screen containing supported text, select a region with the general capture shortcut. Choose OCR and verify Copy, Enter and Ctrl+C paste the selected text into another application after the selector closes.
3. Compare line breaks on/off, confidence filtering and upside-down text handling. Check small text, multiline columns and mixed DPI monitors. Confirm that a language selected in settings becomes the default on the next capture, while toolbar changes remain within the current capture. Use the keyboard to select a language without prematurely starting recognition.
4. Verify empty selections, missing/corrupt models, network failure and Escape during recognition. Existing clipboard contents must survive failures. No image should appear in History.
5. No real desktop, system clipboard, Linux OCR runtime or portable relocation acceptance was performed as part of the automated work.
