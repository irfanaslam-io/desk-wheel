# Expanded image editor — validation

Date: 31 December 2026. Branch: `feature/image-editor`.

The implementation is available for review. It has not been deployed or published as a release.

## Implemented

- Pencil, pressure-aware soft brush, line, arrow, filled/outlined box and ellipse, highlighter, multiline text, numbered markers, callouts, pixelation, soft blur, solid redaction, object erasing, pixel-alpha erasing and an eyedropper.
- Color palette, recent colors, HEX/RGB controls, stroke size, opacity, shape fills, dashes, arrowheads, text styling and context-sensitive properties. Eraser strokes are reversible alpha masks in the object stack; this is not a separate mask-import workspace.
- Object selection, marquee and multiple selection, move/resize handles, duplicate/delete, grouping, alignment/distribution, stacking order, visibility and locking. Duplicate groups get independent identities; moving several objects to the front/back preserves their order.
- Pointer-centered zoom, Fit/100%, numeric zoom, panning, snapping, rulers and a high-zoom grid. The image canvas retains left-to-right coordinates when the controls use Arabic/Urdu layout.
- Crop handles/guides/dimming, ratio presets/custom ratios and numeric crop; image resizing, rotation/straightening, flipping and color adjustments; before/after comparison.
- Configurable Beautify backgrounds, padding, corners, shadows and aspect ratios.
- Image overlays from files/drop/clipboard, editable watermarks and integration with the existing optional offline background-removal service.
- PNG/JPEG/WebP export with size/quality/preview/encoded size, flattened clipboard copy and Save/Discard/Cancel handling. New image exports use exclusive file creation and clean up failed writes; the source image is untouched.
- Self-contained `.dwedit` projects, local recovery autosaves, remembered tool settings, `.dwpreset` compositions and batch preset application. Projects contain their original image and embedded overlays; flattened exports are the appropriate sharing format for redacted pictures.

## Automated evidence

| Check | Result | Scope |
| --- | --- | --- |
| Release solution build | Passed, zero warnings/errors | App, core and both test projects |
| Core suite | All 149 passed | Existing conversion, archive, PDF, language, file safety and geometry regressions |
| Editor suite | All 124 passed | Real Skia pixel rendering, transformations, export codecs, source preservation, project/preset/recovery behavior and offscreen Avalonia interaction |
| Playwright MCP | All 26 passed | Production-generated Markdown/JSON viewers, including keyboard actions, Arabic search, copy, mobile layouts and dark mode; zero browser console errors |
| Generated image checks | Six passed | Four explicit resize expectations, original preservation and invalid image failure |
| CI definition | Validated | The new editor suite is included in the existing `core-tests` job |

Local final builds/tests used .NET SDK 10.0.405 and .NET 10. A scoped SDK installation is under `.cache/dotnet`; the repository's `global.json` is unchanged. Earlier development checks on .NET 11 are superseded by this .NET 10 pass.

The editor suite sends actual Avalonia input through its headless platform. It verifies freehand gestures and undo, object selection/move/resize, pressure-dependent stroke pixels, crop gestures, multiline text, Shift constraints, clipboard integration with a fake platform, grouping/order, pointer release on cancellation, copy/export dimensions, recovery, stale async save isolation, retention of newer edits after saving a snapshot, malformed preset validation, unsaved-work and export-cancel dialogs, narrow layouts, and Arabic controls without mirroring the image. This is not a physical OS input test.

A single offscreen 3840 × 2160 color-adjustment render took approximately 20–30 ms on this machine. That measurement does not certify native interaction latency or every image size.

Logs and visually reviewed screenshots are in `.cache/validation/image-editor-2026-12-30/` (ignored by Git).

## Native checks still pending

The attempt to access the local preview through desktop automation returned **“Computer Use permissions are not granted.”** No native UI pass is claimed. Before publishing, complete:

- Physical Mac and Windows drawing, tablet pressure, dragging image overlays, clipboard integration, save/open file pickers, project recovery and native Save/Discard/Cancel flows.
- Mixed display scaling and keyboard behavior, including Shift drawing constraints with the optional global wheel gesture enabled.
- Optional background-removal helpers/models on supported systems. The development preview does not install those optional helpers.
- Installer/update and packaged-app checks from `BUILDING.md`, including a successful Mac package build. Prior hosted Mac jobs failed before allocation; that runner-capacity issue is not solved by the editor change.

## Run and review

```sh
dotnet build Wheel.sln -c Release
dotnet run --project tests/Wheel.Core.Tests -c Release
dotnet run --project tests/Wheel.Editor.Tests -c Release
dotnet run --project tests/Wheel.Editor.Tests -c Release -- --preview
```

If using the scoped SDK, replace `dotnet` with `.cache/dotnet/dotnet`. An interactive, self-contained Mac preview is also built at `.cache/editor-preview/Desk Wheel Editor Preview.app`. It uses a generated sample image and the production editor; it is a development preview, not a release installer.
