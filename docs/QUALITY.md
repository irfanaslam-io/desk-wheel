# Quality register and scorecard

For contributors. What was found in the audit of version 0.4.0, how each defect was shown to be fixed, and what is still open. Update it with each fix.

Last updated: 28 December 2026, on macOS (Apple silicon), then by the GitHub build of commit 359d775 on Linux, macOS, Windows x64 and Windows ARM64. All of it passed. Windows has not been tried by hand.

**How it was checked**

- **Test:** a core test in `tests/Wheel.Core.Tests` fails without the fix. Those marked * were run against the old code and failed there.
- **Self-test:** checked by `DeskWheel --self-test`.
- **Run:** tried once by hand or with a throwaway script; no lasting test.
- **Read:** fixed from reading the code; it builds and the other tests pass, but the failure itself wasn't reproduced.

## Fixed

| # | Severity | Defect | Checked by |
|---|---|---|---|
| 1 | High (data loss) | Settings that were damaged, or locked by another program, were replaced with defaults | Self-test |
| 2 | High (data loss) | Settings, history and clipboard files could be cut short if the computer stopped while saving | Self-test (settings), Read (others) |
| 3 | High | Compress couldn't be reached while dragging a picture | Run |
| 4 | High | With the Hijri calendar, dates in names and files were wrong | Test |
| 5 | High | One failure nobody expected in a batch lost the results of the other files | Read |
| 6 | High | An error in background work (statistics, update check) could close the app | Read |
| 7 | High | A ZIP of a folder containing a link to itself failed | Test* |
| 8 | Medium | On a Mac, archives with a colon in a name couldn't be extracted. Drive letters and ".." are still refused | Test* |
| 9 | Medium (security) | PDFium was downloaded as "latest" with no checksum, and shipped in releases. It is now one fixed version, checked by SHA-256 | Run (five platforms; a wrong checksum is refused) |
| 10 | Medium (privacy) | Markdown and JSON reading pages, with the whole text of the file, stayed in the temporary folder. They are now deleted after a week | Self-test |
| 11 | Medium | One bad archive stopped the rest of the batch | Test* |
| 12 | Medium | A damaged archive could be reported as a wrong password | Test* |
| 13 | Medium | A failed or cancelled ZIP left a partial file; a failed extraction from the archive window left its temporary folder | Test* (ZIP), Read (window) |
| 14 | Medium | Watched folders: a disk that was unplugged was never watched again; a burst of files could be missed | Run (folder that appears later), Read (burst) |
| 15 | Medium | Watched folders skipped "photo (1).jpg", the usual name of a second download | Test |
| 16 | Medium | A rename that changed only upper and lower case couldn't be undone | Test* |
| 17 | Medium | CSV → JSON lost columns with the same name or no name | Test* |
| 18 | Medium | CSV Join removed empty lines inside quoted cells | Test* |
| 19 | Medium | Images → PDF put photo 10 before photo 2 | Self-test |
| 20 | Medium | One damaged line stopped all waiting statistics from being sent | Test* |
| 21 | Medium | On Windows, a drag that failed with a system error could close the app | Read |
| 22 | Low | A JSON file containing the viewer's own placeholder text gave a broken page | Test |
| 23 | Low | The log grew without limit (now 1 MB, plus one old file) | Read |
| 24 | Low | "Free for individuals and small businesses" was cut off in Settings | Run (picture of the window) |

## Open

| Severity | Issue | Suggested next step |
|---|---|---|
| High | On Windows, dragging, shortcuts and the windows themselves haven't been tried by hand | Work through the Windows checklist in [BUILDING.md](BUILDING.md) |
| Medium | LibreOffice, or any other helper program, that hangs is waited for without limit | Add a way to cancel a job, then a generous time limit |
| Medium | GitHub Actions are pinned by version tag, not by commit. The v4 ones also target Node.js 20, which GitHub has deprecated | Move to current versions, pinned by commit |
| Medium | No check for free disk space before unpacking a very large archive | Compare the listed size with the free space |
| Low | CSV files that aren't UTF-8 (older Excel exports) show wrong letters | Detect the Windows code page |
| Low | A dangling link makes ZIP fail; empty folders are left out of ZIPs | Skip the link and say so; add folder entries |
| Low | An empty file in a watched folder is checked forever | Give up after some minutes |
| Low | The statistics key is inside the app, so others could send false statistics | A limit of the service used; a relay server would solve it |
| Decision | Avalonia 12 is available (11.3 is used) | A major upgrade: decide separately. No known vulnerable packages today |

## Scorecard

A judgement from the evidence above, not a measurement. 5 = checked automatically, nothing important open.

| Area | Score | Why |
|---|---|---|
| Correct results | 4 / 5 | 149 core tests pass; the self-test runs the real engines |
| Protection of files and settings | 4 / 5 | Never overwrites; settings are saved in one step. History and clipboard saving has no failure test |
| Security and privacy | 4 / 5 | Signed updates, checked downloads, safe unpacking, offline pages. GitHub Actions aren't pinned |
| Recovery from failures | 3 / 5 | Batches continue, but a helper program that hangs can't be stopped |
| Automated tests of windows | 2 / 5 | Core and engines are covered; windows, dragging and shortcuts are tried by hand |
| Windows | 3 / 5 | Both installers install and pass the self-test; the core tests pass on x64 (not run on ARM64). Nothing tried by hand |
| Speed | Not scored | Not measured in this round |

## Running the checks

The core tests can run in slices side by side: `dotnet run --project tests/Wheel.Core.Tests -- 1/4`, then `2/4` and so on. Without a slice, everything runs.

Self-test on a development copy: "ffmpeg is shipped" and "ffmpeg runs" fail until ffmpeg has been built into `engines/`.
