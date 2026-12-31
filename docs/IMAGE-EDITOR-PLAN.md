# Image editor enhancement review

Reviewed 30 December 2026 against `EditorWindow`, `EditorRenderer`, `Editing/EditorModel`, `SnipWindow` and the user guide. The feature groups below have now been implemented on `feature/image-editor`; the priority column preserves the original delivery grouping. The pixel eraser provides reversible alpha-mask strokes in the object stack, rather than a separate Photoshop-style mask-import workspace. Native OS acceptance and optional background-removal/hardware-pressure checks remain required before release.

## Baseline before this enhancement

The full editor exposes Arrow, Box, Highlight, Text, numbered Steps, Blur/pixelation, Redact and Crop. It has five color swatches, undo/redo, six Beautify backgrounds, clipboard copying and saving a fresh edited copy. Its text input is single-line even though the renderer can draw multiple lines. It fits the image into the window rather than offering explicit zoom and pan controls.

The screenshot annotation toolbar already exposes Pencil, Line, Circle and adjustable line thickness, with black and white among its seven colors. `EditorRenderer` already draws pen paths, lines and ellipses. `Annotation` already stores stroke size and freehand points. These capabilities can be brought into the full editor without introducing another drawing engine.

The screenshot toolbar's Move tool moves the capture selection; it is not an existing annotation-object selection system. Selecting and transforming individual marks would be new work.

## Implemented controls and features

| Area | Addition | Priority |
| --- | --- | --- |
| Drawing | Pencil/freehand pen with a smooth live stroke | First release |
| Drawing | Straight line and ellipse/circle tools | First release |
| Drawing | Numeric thickness and slider, in image pixels | First release |
| Drawing | Custom color picker with HEX/RGB, black, white and recent colors | First release |
| Drawing | Stroke opacity and independent shape fill/outline controls | First release |
| Drawing | Shift-constrained horizontal/vertical/45° lines, squares and circles | First release |
| Selection | Click a mark to select it, with visible handles | First release |
| Selection | Move, resize, duplicate and delete a mark; edit its color and thickness | First release |
| Selection | Reopen text for editing instead of redrawing it | First release |
| Navigation | Fit, 100%, zoom in/out and a numeric zoom control | First release |
| Navigation | Zoom around the pointer and hold Space to pan | First release |
| Text | Multiline input, font size, regular/bold, alignment and a readable background | First release |
| Safety | Clear Save / Discard / Cancel choices when closing with unsaved work | First release |
| Image | Width/height resizing, percentages and aspect lock inside the editor | Next release |
| Image | Rotate 90°, flip horizontal/vertical and straighten with an angle slider | Next release |
| Crop | Resize handles, outside-area dimming, rule-of-thirds guide and numeric dimensions | Next release |
| Crop | Free, original, 1:1, 4:3, 3:2, 16:9 and custom ratio presets | Next release |
| Color | Brightness, contrast, saturation, exposure and temperature | Next release |
| Color | Grayscale and reset/before-and-after controls | Next release |
| Privacy | Pixelation strength and a distinct soft-blur tool; keep solid Redact separate | Next release |
| Beautify | Explicit background selector instead of cycling through styles | Next release |
| Beautify | Padding, corner radius, shadow, solid/gradient color and output aspect ratio | Next release |
| Export | PNG/JPEG/WebP selector, quality control and transparency handling | Next release |
| Export | Output dimensions, estimated file size and preview before saving | Next release |
| Composition | Paste/drop another image onto the canvas as a movable overlay | Later |
| Composition | Object list, bring forward/send backward, lock and hide | Later |
| Composition | Multiple selection, alignment, distribution and grouping | Later |
| Callouts | Speech bubbles, arrowhead styles, dashed lines and numbered-step styling | Later |
| Workflow | Save/reopen an editable project with its annotations and settings | Later |
| Workflow | Autosave recovery for editable projects | Later |
| Workflow | Remember last-used tool settings and save reusable presets | Later |
| Workflow | Apply a resize, watermark or Beautify preset to multiple images | Later |
| Existing tools | Expose Remove Background and watermark through the editor | Later |
| Precision | Local image color eyedropper, rulers, snapping and pixel grid at high zoom | Later |
| Advanced drawing | Pressure-sensitive brush, image-pixel eraser and mask-based editing | Separate scope |

An annotation eraser can initially delete whole marks. A true pixel eraser changes the underlying image and needs a different editing model; these should not be presented as the same tool. Likewise, a list of annotation objects is useful before building a full image-layer and mask system.

## Suggested interface

- Top bar: file name, undo/redo, before/after, Copy, Export and Done.
- Left toolbar: Select, Pencil, Line, Arrow, Box, Ellipse, Highlight, Text, Steps, Blur, Redact and Crop.
- Right properties panel: controls for the selected tool or object. Pen shows color/size/opacity; Text shows font/size/alignment/background; Crop shows ratio/dimensions; Beautify shows background/padding/corners/shadow.
- Bottom status bar: image/output dimensions, zoom, Fit, 100% and saved state.
- Image actions: a compact Resize / Rotate / Adjust / Beautify group, rather than adding every setting to the drawing toolbar.
- Small windows: collapsible properties panel and accessible toolbar overflow. Every icon needs a tooltip and accessible name; controls must support keyboard focus and the app's Arabic/Urdu layouts.

Keep the existing Crop `C` shortcut in the full editor; use `O` for Ellipse to avoid that conflict. Use Pencil `P`, Line `L` and Select `V`. Space can pan within the editor while retaining its separate wheel-cycling meaning on the file wheel. Shortcut changes shared with the screenshot toolbar should be decided and documented together.

## Implementation considerations

1. Reuse `EditTool.Pen`, `Line`, `Ellipse`, `Annotation.Freehand` and `Annotation.Size`. Capture a pen stroke's pointer samples and show a live preview; commit the whole stroke as one undo step on release.
2. Introduce annotation selection/hit testing and immutable updates to an existing annotation. Add stable identifiers and explicit style fields where necessary. Current `EditState.With` only appends marks; selection is not just another toolbar button.
3. Keep color, fill, opacity, width and text style on each annotation so later tool changes do not alter existing marks. Preserve sensible defaults for existing states and screenshots.
4. Separate viewport zoom/pan from image coordinates. Test pointer mapping at different display scales, after crop and with Beautify padding. View zoom must never change export dimensions.
5. Add image transforms/adjustments to undoable edit state and apply them consistently to previews, selections and exports. Prefer shared rendering logic over invoking a converter that silently flattens the edit history.
6. Keep original images untouched. Display how transparent pixels will be handled before exporting JPEG. Flatten redaction into exported pixels and never include recoverable source content in a supposedly redacted image export.
7. Avoid full-image rendering on every pointer sample. Use a lightweight preview while drawing or dragging, then render a committed state; check memory use with large images and long strokes.
8. Share tool descriptions, shortcuts and style controls with the screenshot annotation UI where practical so the two editors remain consistent.

## Delivery order

1. **Drawing and editing foundation:** expose the existing drawing tools, add style controls, selection/editing, zoom/pan, multiline text and proper unsaved-change handling. Keep this milestone focused on making annotations easy to create and correct.
2. **Image finishing:** add transforms, crop presets, adjustments, configurable Beautify and export options.
3. **Reusable compositions:** add pasted-image overlays, object ordering/grouping, editable projects and presets. Decide advanced brushes/masks separately after these workflows work reliably.

## Acceptance and testing

For the first milestone, open an ordinary image, draw with every tool, select and change a mark, move/resize it, duplicate/delete it, undo/redo, zoom/pan, add and re-edit multiline Arabic/English text, save/copy, and verify exported pixels and original-file preservation. Test close/save/discard behavior and toolbar overflow on small windows.

Rendering tests should verify pen endpoints and smoothing, stroke widths, transparent fills, crop boundaries, object hit testing, text shaping and export dimensions. Interaction tests must cover pointer capture, release outside the canvas, keyboard modifiers, mixed display scaling and large-image responsiveness.

Run the real native flows on Windows and macOS before publishing. Playwright remains required for browser-based viewers, but it cannot certify the native Avalonia editor. Record unavailable checks as pending in accordance with `AGENTS.md`.
