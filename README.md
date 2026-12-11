# PC Cleaner (free)

Is drive C full and your laptop slow? PC Cleaner shows **what is using the space**, cleans the safe things with
**one click**, and lets you **look inside every item** before anything is removed.

## How to use (simple way)
1. Double-click **`PC Cleaner.exe`** (nothing to install).
2. Pick a drive and press **Scan** (read-only, about 1 minute).
3. On the **Home** tab you see three cards:
   - **SAFE TO CLEAN** (green): press **Clean these now**. A list opens, untick anything you want to keep, confirm.
   - **CHECK FIRST** (yellow): big apps and data folders. Press **Show me the list** and decide one by one.
   - **YOUR FILES AND WINDOWS** (blue): never deleted here. Press **Show biggest files** to see what is large.
4. After cleaning, the drive is scanned again so you see the new free space.

## The other tabs
- **Choose what to clean**: every item with tick boxes. Click an item to see the files inside it.
  *Practice mode* is ON here by default, so the first run only shows what *would* be deleted.
- **Biggest files**: the 300 largest files on the drive (view only, double-click to find one in Explorer).
- **Explore drive**: all folders of the drive, biggest first (view only).
- **Activity log**: every folder that is deleted, live, with sizes. A log file is also saved in `logs\`.

## The 3 groups
| Group | What | Example |
|---|---|---|
| SAFE (green) | Caches that rebuild themselves | Chrome / Edge / Brave / Firefox cache, npm, pip, uv, Temp, shader cache, thumbnails, Discord / Slack / Teams cache, Recycle Bin, old setup files |
| REVIEW (yellow) | Big apps not changed for 60+ days, big data folders | old apps, AI model caches, leftovers of uninstalled apps |
| KEEP (blue) | Your files and Windows, info only | Documents, Photos, Videos, your own folders, browser profile, hiberfil.sys |

Browser cleaning removes **only the cache**. Passwords, history, bookmarks and logins stay.

## Safety rules
- Never touches `C:\Windows`, `Program Files`, `ProgramData`, Documents, Desktop, Pictures, Videos, Music, OneDrive,
  `.ssh`, or anything outside your user folder.
- A normal folder directly in your user folder (for example `C:\Users\you\projects`) is treated as **your own** and is
  never offered for deletion.
- Nothing is deleted before you press a Clean button and confirm.
- Apps are removed only with **their own uninstaller**.
- Files in use are skipped, and folders of running programs are locked.
- Links/junctions are never followed. Cloud-only (OneDrive) files are never deleted.
- Nothing is sent to the internet.

Note: deleted files do **not** go to the Recycle Bin.

## For developers
- Source: `src\Core.cs` (scan, safety, delete) and `src\MainForm.cs` (window).
- Build: run `build.bat`. It uses the C# compiler that is already part of Windows (.NET Framework 4.8).
- Self-test (read-only scan + practice run, saves screenshots): `"PC Cleaner.exe" --selftest <folder>`.
- Command-line version: `PC-Cleaner.bat` / `PC-Cleaner.ps1` (`-ScanOnly`, `-DryRun`). It scans the Windows drive only
  and does not have the browser-cache and biggest-files features of the exe.
