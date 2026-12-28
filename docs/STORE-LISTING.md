# Microsoft Store submission

Everything to paste into Partner Center for **Desk Wheel** (Store ID `9PF534B6ZW4Z`). Images are in
[docs/store](store). The packages are the `DeskWheel-win-x64-store` and `DeskWheel-win-arm64-store` downloads of a
green build (each holds one `.msix`).

## 1. Pricing and availability

| Field | Answer |
| --- | --- |
| Markets | All markets (the default) |
| Visibility | Public audience · *Make this product available and discoverable in the Store* |
| Pricing | **Free** · Free trial: No free trial |
| Release | *As soon as possible* (or *Manually* if you want to press Publish yourself) |

## 2. Properties

| Field | Answer |
| --- | --- |
| Category | **Productivity** (other good fit: Utilities & tools) |
| Privacy policy URL | `https://irfanaslam.io/desk-wheel/privacy` |
| Website | `https://irfanaslam.io` |
| Support contact info | `hello@irfanaslam.io` |
| Game settings / Display mode | Not a game: leave empty |
| Product declarations | Leave the defaults. Do **not** tick "depends on non-Microsoft drivers or NT services". |
| System requirements | Minimum hardware: leave empty (anything that runs Windows 10 1809 or later) |

## 3. Age ratings (IARC questionnaire)

Category: **All other app types** (not a game, not social, not a browser). Answer **No** to every content question:
violence, fear, sexuality, gambling, language, drugs/alcohol/tobacco, crude humour. Then:

| Question | Answer |
| --- | --- |
| Do users interact or exchange content with other users? | No |
| Does it share the user's current physical location with others? | No |
| Can users make digital purchases? | No |
| Unrestricted internet access (a browser or search engine)? | No |
| Does it collect personal information? | No. Only optional, anonymous usage counts after the user agrees; no names, files or content |

Expected rating: **3+ / Everyone**.

## 4. Packages

Upload both files (drag them onto the page):

- `DeskWheel-0.2.0-win-x64.msix`
- `DeskWheel-0.2.0-win-arm64.msix`

Device families: tick **Windows 10/11 Desktop** only. Leave *Let Microsoft decide whether to make this app
available to future device families* ticked.

## 5. Store listing: English (United States)

### Description

```
Desk Wheel puts the file tools you use every day one drag away. Drop a file on the orange button at the edge of your screen, a wheel of choices opens around it, and you let go on the one you want: JPG, PDF, MP4, Compress, Merge… The result is saved next to the original, which is never changed.

It also opens your files: pictures in a viewer, videos and music in a player, PDFs in a PDF viewer, and ZIP, RAR and 7z archives in an archive window. Make it your default app for them, or right-click a file > Open with > Desk Wheel.

Click the button instead for screenshots you can mark up on the spot, text copied from anything on the screen, a colour picker, screen recording and your clipboard history.

Everything runs on your computer. No uploads, no account, no ads, no limits.

WHAT IT DOES
• Images: PNG, JPG, WebP, AVIF, ICO, TIFF, GIF and BMP; compress, resize, rotate, remove photo location data, make app icon sets, combine pictures into a PDF.
• Video and audio: MP4, WebM, MKV, MOV, GIF, MP3, M4A, WAV, FLAC, OGG and Opus; trim, join, change speed, rotate, 720p and 1080p, compress, mute, thumbnail sheets, add or burn in subtitles.
• Remove the background from pictures: the subject on a transparent PNG, offline on your PC (its model, the free IS-Net, is an optional download, fetched only the first time you use it and say yes).
• Media player for every format, with subtitles, speed, equalizer, A-B repeat and playlists (its engine, VLC by VideoLAN, is an optional download, fetched only when you first play something and say yes).
• PDF: pages to images or text, merge, split, rotate, page numbers, compress, watermark, add or remove a password, and make scanned PDFs searchable (English and Arabic).
• Archives like WinRAR: browse RAR, 7z, ZIP, ISO and TAR files, extract all or just what you pick, drag files out, and make password-protected ZIPs.
• PDF viewer with thumbnails, zoom, find and print.
• Disk space: see what's taking up space in a list and ring chart, then open, ZIP or move things to the Recycle Bin.
• Word, Excel and PowerPoint to PDF, using Microsoft Office or the free LibreOffice if you have one.
• Screenshots: area, window or full screen, with pen, arrows, boxes, highlights, text, numbered steps, blur and redact, right where you captured.
• Copy text from anything on screen (OCR), scrolling screenshots, a pixel ruler, read QR codes, pick colours, record part of the screen as MP4 or GIF.
• Clipboard history with search and pins.
• Picture viewer: Next and Back through a whole folder, zoom and full screen.
• Readers for Markdown and JSON files, plus JSON format, minify and convert to CSV.
• ZIP and TAR.GZ, subtitles (SRT and VTT), bulk rename with undo, and watched folders that convert new files automatically.

PRIVATE BY DESIGN
Your files, screenshots and clipboard never leave your computer. Desk Wheel asks once whether it may send anonymous usage counts (which tools are used, never file names or content), and you can change your answer any time in Settings.

FREE
Free for personal use, students, charities, schools, government and small businesses (fewer than 100 people and under US$1 million revenue a year). Larger companies: hello@irfanaslam.io.

Powered by irfanaslam.io · Support: hello@irfanaslam.io
```

### What's new in this version

```
Version 0.5.0
• Use Desk Wheel in English, Arabic or Urdu: Settings > General > Language.
• Compress is on the wheel while you drag a picture.
• Dates are correct on computers that use the Hijri calendar.
• Settings are kept if the file is damaged or in use.
• Fixes for ZIP files, watched folders, CSV files and page order in Images to PDF.
```

### Product features (one per box)

```
Drop a file on the wheel and pick a format: images, video, audio, PDF and Office files
Results are saved next to the original, which is never changed
Screenshots of an area, a window or the full screen, marked up right where you captured
Arrows, boxes, text, numbered steps, highlight, blur and redact
Copy text from anything on the screen (OCR)
Clipboard history with search and pins
Opens pictures, videos, music, PDFs and archives; set it as your default app
Picture viewer with Next and Back through a folder
PDF viewer with thumbnails, find and print
PDF tools: merge, split, rotate, page numbers, compress and passwords
Make scanned PDFs searchable (English and Arabic)
Remove picture backgrounds offline
Media player for every format (optional engine download)
Trim, join and speed up videos and songs
Open RAR, 7z and ISO; make password-protected ZIPs
Disk space: find what's filling your drive and clean it up
Word, Excel and PowerPoint to PDF
Screen recording, GIFs, scrolling screenshots, ruler, colour picker and QR codes
Readable views for Markdown and JSON files
Works offline: nothing is uploaded, no account needed
Light and dark themes that follow Windows
Free for individuals and small businesses
```

### Screenshots (in this order, with these captions)

| File | Caption |
| --- | --- |
| `1-convert-wheel.png` | Drop a file on the wheel and pick a format |
| `2-screenshot-markup.png` | Mark up screenshots right where you captured them |
| `3-screenshot-wheel.png` | Screenshots, text from the screen, colours and recording |
| `4-picture-viewer.png` | Step through a folder of pictures with Next and Back |
| `5-json-viewer.png` | Read and search JSON files |
| `6-markdown-reader.png` | Read Markdown files as a clean page |

### Store logos

| Slot | File |
| --- | --- |
| 1:1 app tile icon (300 × 300) | `logo-300.png` |
| 1:1 box art (1080 × 1080) | `boxart-1080.png` |
| 9:16 poster art (720 × 1080) | `poster-720x1080.png` |

### Short description

```
Drop a file on the wheel and pick what you want: convert images, video, audio, PDFs and Office files, take and mark up screenshots, copy text from the screen and more. Offline, private and free.
```

### Search terms (7)

```
file converter
image converter
pdf tools
screenshot tool
video converter
clipboard manager
ocr
```

### Other fields

| Field | Answer |
| --- | --- |
| Copyright and trademark info | `© 2026 Muhammad Irfan Aslam (irfanaslam.io)` |
| Developed by | `Muhammad Irfan Aslam (irfanaslam.io)` |
| Additional license terms | See below |
| Additional system requirements | Minimum: `Windows 10 version 1809 or later (x64 or Arm)` · `About 300 MB of disk space` · `Microsoft Office or LibreOffice for Word, Excel and PowerPoint conversions (optional)` |

Additional license terms:

```
Free for personal use, students, charities, schools, government and small businesses (fewer than 100 people and under US$1 million revenue a year), under your choice of the PolyForm Small Business License 1.0.0 or the PolyForm Noncommercial License 1.0.0. Larger companies need a commercial licence: hello@irfanaslam.io. Full terms: https://github.com/irfanaslam-io/desk-wheel/blob/main/LICENSE.md
```

## 6. Submission options

### Restricted capabilities: why `runFullTrust`

```
Desk Wheel is a desktop utility (Win32, .NET) packaged as MSIX. It needs runFullTrust to work as a regular desktop app: it reads the files the user drags onto it or selects in File Explorer and writes the converted copies next to them; runs its bundled converter (FFmpeg, LGPL) as a child process for video and audio; captures the screen when the user takes a screenshot; shows its button and tray icon; and keeps a local clipboard history that the user can turn off. It does not install drivers or services and does not change system settings.
```

### Notes for certification

```
Desk Wheel is a tray utility with no main window. After launch, an orange round button appears at the right edge of the screen and an orange ring icon in the system tray (notification area).

How to test:
1. First launch: a small window asks whether to send anonymous usage counts. Either answer works.
2. Drag an image (for example a .jpg) from File Explorer onto the orange button. A wheel opens around it; release on "PNG". A card in the corner confirms, and the PNG is saved next to the original.
3. Click the orange button: the Screenshot wheel opens. Click "Area", drag over part of the screen, then press Enter. The picture is saved to Pictures\Desk Wheel Screenshots and copied to the clipboard.
4. Right-click a picture in File Explorer > Open with > Desk Wheel: the picture viewer opens; the Left and Right arrow keys move through the folder. The same works for a PDF (PDF viewer), a .zip (archive window) and a video (player). The package declares file type associations (windows.fileTypeAssociation) for pictures, videos, music, PDF, archives, Markdown and JSON; Desk Wheel never makes itself the default: its "Open files with Desk Wheel" window (also in Settings > General) only opens Windows Settings > Default apps for the user to choose.
5. Right-click the tray icon for Settings, History and Quit.

6. Optional add-on download (Store Policy 10.1.5): drag a video (for example an .mp4) onto the orange button and choose "Play" (the first segment), or choose "Player..." in the tray menu. The first time, a window explains that the player needs its engine and asks; only after "Download and play" is clicked does Desk Wheel download it. The engine is LibVLC 3.0.24 by VideoLAN (LGPL), only libraries, no executables or installers, from this product's own GitHub releases page (github.com/irfanaslam-io/desk-wheel, release "packs-media-player-3.0.24-1"). Each file's size and SHA-256 are built into the app, and anything that doesn't match is deleted unused. It is stored in the app's local data folder and can be removed in Settings > Updates > Optional downloads. Everything else works without it ("Open in the system player" is offered instead).

7. Optional add-on download (Store Policy 10.1.5): drag a picture (for example a .jpg photo of a person or product) onto the orange button, click the centre of the wheel until it says "Tools", and choose "Remove BG" (or open the picture and press B). The first time, a window explains that this needs the background remover and asks; only after "Download" is clicked does Desk Wheel download it: one data file, the IS-Net image segmentation model (Apache-2.0, ONNX format, 91 MB), no code, executables or installers, from this product's own GitHub releases page (release "packs-background-remover-2"). Its size and SHA-256 are built into the app, and anything that doesn't match is deleted unused. The model runs inside Desk Wheel with ONNX Runtime, which is part of the package. The result, "name (no background).png", is saved beside the picture. It can be removed in Settings > Updates > Optional downloads.

No account, sign-in or internet connection is needed (except for the optional downloads above). The Store version does not update itself; updates come from the Store. Word, Excel and PowerPoint to PDF needs Microsoft Office or LibreOffice installed; without either, those choices are not shown.
```

## Later submissions

1. Raise `<Version>` in `src/Wheel.App/Wheel.App.csproj` and publish a GitHub release (see [RELEASING.md](RELEASING.md)).
2. In Partner Center, open Desk Wheel and **Start update**. Only *Packages* (the new `.msix` files) and the
   listing's *What's new in this version* need changing.
