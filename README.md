# PC Cleaner (free)

Is drive C full and your laptop slow? PC Cleaner shows **what is using the space**, cleans the safe things with
**one click**, and lets you **look inside every item** before anything is removed.

## How to use (simple way)
1. Double-click **`PC Cleaner.exe`** (nothing to install).
2. Pick a drive and press **Scan** (read-only, about 1 minute).
3. The **Home** page tells you in one line what you can free, and shows three cards:
   - **Safe to clean** (green): press **Clean ... now**. A list opens, untick anything you want to keep, confirm.
   - **Check first** (yellow): big apps and data folders. Press **Review the list** and decide one by one.
   - **Your files and Windows** (blue): never deleted here. Press **See biggest files** to see what is large.
4. After cleaning, Home shows how much was freed and the drive is scanned again.

There is always only **one** coloured button on the screen: the next step.

## The other pages (menu on the left)
- **Choose what to clean**: every item with tick boxes. Click an item to see the files inside it.
  *Practice mode* is ON here by default, so the first run only shows what *would* be deleted.
- **Biggest files**: the 300 largest files on the drive (view only, double-click to find one in Explorer).
- **Duplicate files**: finds files that are on the drive more than once (exactly the same content). Press
  **Find duplicates**, tick the copies you do not need (or **Tick all but the newest**) and press **Move to Recycle Bin**.
  One copy always stays, and you can restore the moved files from the Recycle Bin.
- **Explore drive**: all folders of the drive, biggest first, plus a **picture of the folder**: every box is a folder
  or file, a bigger box uses more space. Click a folder box to go into it (view only).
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

Note: cleaned caches do **not** go to the Recycle Bin. Duplicate copies **do** go to the Recycle Bin.

### Duplicate files - extra rules
- Only your own folders are searched. Windows, Program Files, ProgramData, AppData, OneDrive, tool folders
  (names starting with a dot) and program parts (`node_modules`, `site-packages`, `venv` ...) are skipped.
- Files count as duplicates only when the **whole content** is equal (same size, then same first 64 KB, then SHA-256
  of the whole file). Two names of one file (hard links) count as one file.
- The last copy can never be ticked. Right before a copy is moved, it is checked again: it must be unchanged and
  another unchanged copy must still exist. Otherwise it is left alone.

## For developers
- Source: `src\Core.cs` (scan, safety, delete) and `src\MainForm.cs` (window).
- Look and feel lives in one place: the `Ui` class in `MainForm.cs`. The theme follows rustyfiles (Windows 11 Fluent):
  window colour `F3F3F3`, one rounded content card, capsule menu items and drive picker, 8 / 6 px corners, 30 px list
  rows, flat column heads, the Windows accent colour. Custom controls: `Btn`, `Card`, `UsageBar`, `NavItem`, `Pill`,
  `FlatList`, `Treemap`. Rules: one primary button per screen state, colour never without a text label.
- Light or dark follows Windows. Start with `--light` or `--dark` to force one. The dark theme is new: a list with
  tick boxes still shows light scroll bars there.
- Build: run `build.bat`. It uses the C# compiler that is already part of Windows (.NET Framework 4.8).
- Self-test (read-only scan + practice run + read-only duplicate search, saves screenshots): `"PC Cleaner.exe" --selftest <folder>`.
- Command-line version: `PC-Cleaner.bat` / `PC-Cleaner.ps1` (`-ScanOnly`, `-DryRun`). It scans the Windows drive only
  and does not have the browser-cache, biggest-files, duplicate-files and folder-picture features of the exe.

## Credits
The left menu, the folder picture (squarified treemap) and the duplicate finder follow ideas from the open-source file
manager [rustyfiles](https://github.com/gelenmedya/rustyfiles) (MIT licence). The code here is written new in C#.
