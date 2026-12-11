# PC Cleaner (free)

Is drive C full and your laptop slow? PC Cleaner shows **what is using the space**, lets you **look inside every item**,
and cleans **only what you tick and confirm**.

## How to use
1. Double-click **`PC Cleaner.exe`** (nothing to install).
2. Pick a drive and press **Scan** (read-only, about 1 minute).
3. **Clean up** tab: click any item to see the files inside it. Tick what you want to clean.
4. Press **Clean selected...**. *Practice mode* is ON by default, so the first run only shows what *would* be deleted.
   Untick it to clean for real. The confirm window asks once more.
5. **Activity log** tab: every folder that is deleted, live, with sizes. A log file is also saved in `logs\`.
6. **Explore drive** tab: all folders of the drive, biggest first (view only).

## The 3 groups
| Group | What | Example |
|---|---|---|
| SAFE (green) | Caches that rebuild themselves | npm, pip, uv, Temp, shader cache, Recycle Bin, old setup files |
| REVIEW (yellow) | Big apps not changed for 60+ days, big data folders | old apps, AI model caches, leftovers of uninstalled apps |
| KEEP (blue) | Your files and Windows, info only | Documents, Photos, Videos, browser profile, hiberfil.sys |

## Safety rules
- Never touches `C:\Windows`, `Program Files`, `ProgramData`, Documents, Desktop, Pictures, Videos, Music, OneDrive,
  `.ssh`, or anything outside your user folder.
- Nothing is deleted before you tick it, untick Practice mode, and confirm.
- Apps are removed only with **their own uninstaller**.
- Files in use are skipped, and folders of running programs are locked.
- Links/junctions are never followed. Cloud-only (OneDrive) files are never deleted.
- Nothing is sent to the internet.

Note: deleted files do **not** go to the Recycle Bin.

## For developers
- Source: `src\Core.cs` (scan, safety, delete) and `src\MainForm.cs` (window).
- Build: run `build.bat`. It uses the C# compiler that is already part of Windows (.NET Framework 4.8).
- Command-line version: `PC-Cleaner.bat` / `PC-Cleaner.ps1` (`-ScanOnly`, `-DryRun`).
