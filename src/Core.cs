// PC Cleaner - core logic (scan, safety rules, delete). C# 5, .NET Framework 4 (built into Windows).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace PcCleaner
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint Attr;
            public uint CLow, CHigh, ALow, AHigh, WLow, WHigh;
            public uint SizeHigh, SizeLow;
            public uint R0, R1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AltName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileExW(string name, int level, out WIN32_FIND_DATA data, int op, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFileW(IntPtr h, out WIN32_FIND_DATA data);
        [DllImport("kernel32.dll")]
        public static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool DeleteFileW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool RemoveDirectoryW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetFileAttributesW(string p, uint a);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBinW(IntPtr hwnd, string root, uint flags);
        [DllImport("shell32.dll")]
        public static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfoW(string path, uint attr, ref SHFILEINFO info, uint cb, uint flags);
        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr h);

        // --- for the duplicate finder: is this the same file under two names (hard link)?
        [StructLayout(LayoutKind.Sequential)]
        public struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Attr;
            public uint CLow, CHigh, ALow, AHigh, WLow, WHigh;   // three FILETIMEs (kept as uints so nothing gets padded)
            public uint Vol, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

        // --- for the Recycle Bin: the structure is packed differently in 32-bit and 64-bit Windows
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEOPSTRUCT64
        {
            public IntPtr hwnd; public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszProgressTitle;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
        public struct SHFILEOPSTRUCT32
        {
            public IntPtr hwnd; public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        public static extern int SHFileOperation64(ref SHFILEOPSTRUCT64 op);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        public static extern int SHFileOperation32(ref SHFILEOPSTRUCT32 op);

        public static Icon SmallIcon(string name, bool dir)
        {
            SHFILEINFO fi = new SHFILEINFO();
            SHGetFileInfoW(name, dir ? 0x10u : 0x80u, ref fi, (uint)Marshal.SizeOf(fi), 0x100 | 0x1 | 0x10);
            if (fi.hIcon == IntPtr.Zero) return null;
            Icon ic = (Icon)Icon.FromHandle(fi.hIcon).Clone();
            DestroyIcon(fi.hIcon);
            return ic;
        }
    }

    public delegate void EntryCallback(string name, uint attr, long size, DateTime writeTime);

    public class Stats { public long Bytes; public long Files; public DateTime Newest = DateTime.MinValue; }
    public class DelStats { public long Bytes; public long Files; public long Skipped; public List<string> SkippedSamples = new List<string>(); }

    static class Fs
    {
        public const uint DIR = 0x10, REPARSE = 0x400, READONLY = 0x1;
        public const uint CLOUD = 0x00400000 | 0x00040000 | 0x00001000; // OneDrive placeholders etc.
        static readonly IntPtr INVALID = new IntPtr(-1);
        public static volatile string NowDeleting = "";

        // Full path without trailing backslash. Drive root becomes "C:".
        public static string Norm(string p)
        {
            if (string.IsNullOrEmpty(p)) return null;
            if (p.Length == 2 && p[1] == ':') return p.ToUpperInvariant();
            try { return Path.GetFullPath(p).TrimEnd('\\'); } catch { return null; }
        }

        public static string Lp(string norm)
        {
            if (norm.StartsWith(@"\\?\")) return norm;
            if (norm.StartsWith(@"\\")) return @"\\?\UNC\" + norm.Substring(2);
            return @"\\?\" + norm;
        }

        public static string Join(string dir, string name) { return dir + "\\" + name; }

        // Moves one file to the Recycle Bin, so it can be restored. If Windows cannot recycle it (too big for the bin),
        // Windows itself asks before deleting for good. Returns true only when the file is really gone from its place.
        public static bool Recycle(string path)
        {
            const ushort flags = 0x40 | 0x10 | 0x4 | 0x400 | 0x4000;   // allow undo, no confirm, silent, no error box, warn if it would delete for good
            int hr; bool aborted;
            try
            {
                if (IntPtr.Size == 8)
                {
                    Native.SHFILEOPSTRUCT64 op = new Native.SHFILEOPSTRUCT64();
                    op.wFunc = 3; op.pFrom = path + "\0\0"; op.fFlags = flags;
                    hr = Native.SHFileOperation64(ref op); aborted = op.fAnyOperationsAborted;
                }
                else
                {
                    Native.SHFILEOPSTRUCT32 op = new Native.SHFILEOPSTRUCT32();
                    op.wFunc = 3; op.pFrom = path + "\0\0"; op.fFlags = flags;
                    hr = Native.SHFileOperation32(ref op); aborted = op.fAnyOperationsAborted;
                }
            }
            catch { return false; }
            return hr == 0 && !aborted && !File.Exists(path);
        }

        public static bool List(string dir, EntryCallback cb)
        {
            Native.WIN32_FIND_DATA d;
            IntPtr h = Native.FindFirstFileExW(Lp(dir) + "\\*", 1, out d, 0, IntPtr.Zero, 2);
            if (h == INVALID) return false;
            try
            {
                do
                {
                    if (d.Name == "." || d.Name == "..") continue;
                    long size = ((long)d.SizeHigh << 32) | d.SizeLow;
                    long ft = ((long)d.WHigh << 32) | d.WLow;
                    DateTime wt;
                    try { wt = DateTime.FromFileTime(ft); } catch { wt = DateTime.MinValue; }
                    cb(d.Name, d.Attr, size, wt);
                } while (Native.FindNextFileW(h, out d));
            }
            finally { Native.FindClose(h); }
            return true;
        }

        public static Stats Measure(string path) { return Measure(path, DateTime.MaxValue); }

        // Size of files older than 'olderThan' (DateTime.MaxValue = all files).
        public static Stats Measure(string path, DateTime olderThan)
        {
            Stats s = new Stats();
            string n = Norm(path);
            if (n != null) MeasureRec(n, s, 0, olderThan);
            return s;
        }

        static void MeasureRec(string dir, Stats s, int depth, DateTime olderThan)
        {
            if (depth > 200) return;
            List<string> subs = new List<string>();
            List(dir, delegate(string name, uint a, long size, DateTime wt)
            {
                if ((a & REPARSE) != 0) return;
                if ((a & DIR) != 0) { subs.Add(Join(dir, name)); return; }
                if ((a & CLOUD) != 0 || wt >= olderThan) return;
                s.Bytes += size; s.Files++;
                if (wt > s.Newest) s.Newest = wt;
            });
            foreach (string sub in subs) MeasureRec(sub, s, depth + 1, olderThan);
        }

        class FileEntry { public string Name; public uint Attr; public long Size; public DateTime Write; }

        // Deletes files inside dir that are older than 'olderThan'. Links and cloud files are never touched.
        // Returns true when dir is empty afterwards (caller may remove it).
        public static bool DeleteRec(string dir, DateTime olderThan, DelStats s, int depth)
        {
            if (depth > 200) return false;
            List<string> subs = new List<string>();
            List<FileEntry> files = new List<FileEntry>();
            bool keep = false;
            bool ok = List(dir, delegate(string name, uint a, long size, DateTime wt)
            {
                if ((a & REPARSE) != 0) { keep = true; return; }
                if ((a & DIR) != 0) { subs.Add(Join(dir, name)); return; }
                if ((a & CLOUD) != 0) { keep = true; return; }
                FileEntry f = new FileEntry(); f.Name = name; f.Attr = a; f.Size = size; f.Write = wt;
                files.Add(f);
            });
            if (!ok) return false;
            foreach (string sub in subs)
            {
                if (DeleteRec(sub, olderThan, s, depth + 1)) { if (!Native.RemoveDirectoryW(Lp(sub))) keep = true; }
                else keep = true;
            }
            foreach (FileEntry f in files)
            {
                if (f.Write >= olderThan) { keep = true; continue; }
                string p = Join(dir, f.Name);
                NowDeleting = p;
                if (!DeleteOneFile(p, f.Attr)) { s.Skipped++; keep = true; if (s.SkippedSamples.Count < 20) s.SkippedSamples.Add(p); }
                else { s.Bytes += f.Size; s.Files++; }
            }
            return !keep;
        }

        public static bool DeleteOneFile(string p, uint attr)
        {
            if ((attr & READONLY) != 0) Native.SetFileAttributesW(Lp(p), 0x80);
            return Native.DeleteFileW(Lp(p));
        }
    }

    // ------------------------------------------------------------------ drive tree
    public class DirNode
    {
        public string Name, Path;
        public DirNode Parent;
        public List<DirNode> Children = new List<DirNode>();
        public long Size, Files, OwnSize, OwnFiles;
        public DateTime Newest = DateTime.MinValue;
        public bool Denied;
    }

    public class BigFile { public string Path; public long Size; public DateTime Write; }

    public class DriveTree
    {
        public DirNode Root;
        public Dictionary<string, DirNode> Index = new Dictionary<string, DirNode>(StringComparer.OrdinalIgnoreCase);
        public volatile string Current = "";
        public long FilesSeen;
        public volatile bool Cancel;

        // The biggest files seen during the scan (kept to a few hundred).
        public List<BigFile> Big = new List<BigFile>();
        // Every file of 1 MB and more (the duplicate finder compares these).
        public List<BigFile> Sized = new List<BigFile>();
        long bigMin = 20L * 1024 * 1024;

        void AddBig(string path, long size, DateTime wt)
        {
            if (size < 1024 * 1024) return;
            BigFile b = new BigFile(); b.Path = path; b.Size = size; b.Write = wt;
            Sized.Add(b);
            if (size < bigMin) return;
            Big.Add(b);
            if (Big.Count >= 600)
            {
                Big.Sort(delegate(BigFile x, BigFile y) { return y.Size.CompareTo(x.Size); });
                Big.RemoveRange(300, Big.Count - 300);
                bigMin = Big[Big.Count - 1].Size;
            }
        }

        public void Build(string drive) { Root = Scan(drive, null, 0); }

        DirNode Scan(string dir, DirNode parent, int depth)
        {
            DirNode n = new DirNode();
            n.Path = dir; n.Parent = parent;
            n.Name = parent == null ? dir + "\\" : System.IO.Path.GetFileName(dir);
            Index[dir] = n;
            Current = dir;
            if (Cancel || depth > 200) return n;
            List<string> subs = new List<string>();
            bool ok = Fs.List(dir, delegate(string name, uint a, long size, DateTime wt)
            {
                if ((a & Fs.REPARSE) != 0) return;
                if ((a & Fs.DIR) != 0) { subs.Add(Fs.Join(dir, name)); return; }
                if ((a & Fs.CLOUD) != 0) return;
                n.OwnSize += size; n.OwnFiles++;
                if (wt > n.Newest) n.Newest = wt;
                AddBig(Fs.Join(dir, name), size, wt);
            });
            if (!ok) n.Denied = true;
            Interlocked.Add(ref FilesSeen, n.OwnFiles);
            n.Size = n.OwnSize; n.Files = n.OwnFiles;
            foreach (string s in subs)
            {
                DirNode c = Scan(s, n, depth + 1);
                n.Children.Add(c);
                n.Size += c.Size; n.Files += c.Files;
                if (c.Newest > n.Newest) n.Newest = c.Newest;
            }
            return n;
        }

        public DirNode Find(string path)
        {
            string k = Fs.Norm(path);
            DirNode n;
            if (k != null && Index.TryGetValue(k, out n)) return n;
            return null;
        }

        public Stats StatsOf(string path)
        {
            DirNode n = Find(path);
            if (n == null) return Fs.Measure(path);
            Stats s = new Stats(); s.Bytes = n.Size; s.Files = n.Files; s.Newest = n.Newest;
            return s;
        }
    }

    // ------------------------------------------------------------------ safety
    static class Safety
    {
        public static string SysDrive, Home, Local, Roaming, Downloads, AppDir, WinDir;
        public static List<string> Blocked = new List<string>();
        public static List<string> NeverRoots = new List<string>();
        public static List<string> DupExcluded = new List<string>();
        static readonly string[] CodeDirs = { "\\node_modules\\", "\\site-packages\\", "\\__pycache__\\", "\\venv\\", "\\vendor\\", "\\steamapps\\" };

        // Where the duplicate finder may look: only the user's own files. Never Windows, programs, app data, OneDrive or tool folders.
        public static bool InDupScope(string p)
        {
            if (string.IsNullOrEmpty(p) || Home == null) return false;
            if (p.IndexOf("\\$Recycle.Bin\\", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (p.IndexOf("\\System Volume Information\\", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            foreach (string b in DupExcluded) if (Under(p, b)) return false;
            // parts of programs and code projects: two equal files there are both needed
            int dot = p.IndexOf("\\.", StringComparison.Ordinal);   // a folder whose name starts with a dot (.git, .venv, .cache ...)
            if (dot >= 0 && dot < p.LastIndexOf('\\')) return false;
            foreach (string seg in CodeDirs) if (p.IndexOf(seg, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (OnDrive(p, SysDrive))
            {
                if (!Under(p, Home) || p.Length <= Home.Length + 1) return false;
                if (p[Home.Length + 1] == '.') return false;   // tool folders such as .nuget, .cache, .vscode
            }
            return true;
        }
        public static List<KeyValuePair<string, string>> UserFolders = new List<KeyValuePair<string, string>>();
        static List<string> running = new List<string>();

        public static void Init(string appDir)
        {
            SysDrive = Fs.Norm(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:");
            Home = Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            Local = Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            Roaming = Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            WinDir = Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            AppDir = Fs.Norm(appDir);
            Downloads = null;
            try
            {
                IntPtr p;
                if (Native.SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0)
                {
                    Downloads = Fs.Norm(Marshal.PtrToStringUni(p));
                    Marshal.FreeCoTaskMem(p);
                }
            }
            catch { }
            if (Downloads == null) Downloads = Fs.Join(Home, "Downloads");

            UserFolders.Clear();
            UserFolders.Add(new KeyValuePair<string, string>("Documents", Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))));
            UserFolders.Add(new KeyValuePair<string, string>("Desktop", Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory))));
            UserFolders.Add(new KeyValuePair<string, string>("Pictures", Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures))));
            UserFolders.Add(new KeyValuePair<string, string>("Videos", Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos))));
            UserFolders.Add(new KeyValuePair<string, string>("Music", Fs.Norm(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic))));
            UserFolders.Add(new KeyValuePair<string, string>("Downloads", Downloads));

            Blocked.Clear();
            string[] b = {
                WinDir,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetEnvironmentVariable("OneDrive"),
                Environment.GetEnvironmentVariable("OneDriveConsumer"),
                Environment.GetEnvironmentVariable("OneDriveCommercial"),
                Fs.Join(Home, ".ssh"), Fs.Join(Home, ".gnupg"), AppDir
            };
            foreach (string x in b) { string n = Fs.Norm(x); if (n != null && n.Length > 3) Blocked.Add(n); }
            foreach (KeyValuePair<string, string> kv in UserFolders) if (kv.Value != null) Blocked.Add(kv.Value);

            DupExcluded.Clear();
            string[] de = {
                WinDir,
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetEnvironmentVariable("OneDrive"),
                Environment.GetEnvironmentVariable("OneDriveConsumer"),
                Environment.GetEnvironmentVariable("OneDriveCommercial"),
                Fs.Join(Home, ".ssh"), Fs.Join(Home, ".gnupg"), Fs.Join(Home, "AppData"), AppDir
            };
            foreach (string x in de) { string n = Fs.Norm(x); if (n != null && n.Length > 3) DupExcluded.Add(n); }

            NeverRoots.Clear();
            string[] r = { SysDrive, Home, Local, Roaming, Fs.Join(Local, "Programs"), Fs.Join(Home, ".cache"),
                           Fs.Join(Home, "AppData"), Fs.Join(Local, "Temp") };
            foreach (string x in r) { string n = Fs.Norm(x); if (n != null) NeverRoots.Add(n); }
        }

        public static bool Under(string p, string parent)
        {
            if (p == null || parent == null) return false;
            return p.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
                   p.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static bool OnDrive(string p, string drive)
        {
            return p != null && p.StartsWith(drive, StringComparison.OrdinalIgnoreCase);
        }

        // The ONE rule every delete goes through.
        public static bool SafeToDelete(string path, bool allowRoot)
        {
            string full = Fs.Norm(path);
            if (full == null) return false;
            if (!Under(full, Home) || full.Equals(Home, StringComparison.OrdinalIgnoreCase)) return false;
            foreach (string b in Blocked) if (Under(full, b)) return false;
            if (!allowRoot) foreach (string n in NeverRoots) if (full.Equals(n, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public static void RefreshRunning()
        {
            List<string> list = new List<string>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    IntPtr h = Native.OpenProcess(0x1000, false, p.Id);
                    if (h == IntPtr.Zero) continue;
                    StringBuilder sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (Native.QueryFullProcessImageNameW(h, 0, sb, ref size)) list.Add(sb.ToString());
                    Native.CloseHandle(h);
                }
                catch { }
            }
            lock (running) { running = list; }
        }

        public static bool InUse(string folder)
        {
            string f = Fs.Norm(folder);
            lock (running) { foreach (string p in running) if (Under(p, f)) return true; }
            return false;
        }
    }

    // ------------------------------------------------------------------ items
    public enum Group { Safe, Review, Keep }
    public enum Kind { Cache, RecycleBin, Files, Uninstall, Folder, Info }

    public class AppInfo
    {
        public string Name, Publisher, Location, UninstallString, KeyName;
        public long Estimated;
        public DateTime Installed = DateTime.MinValue;
        public RegistryHive Hive;
        public RegistryView View;
        public const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        public bool StillInstalled()
        {
            try
            {
                using (RegistryKey bk = RegistryKey.OpenBaseKey(Hive, View))
                using (RegistryKey k = bk.OpenSubKey(UninstallKey + "\\" + KeyName))
                    return k != null;
            }
            catch { return true; }
        }
    }

    public class CleanItem
    {
        public Group Group;
        public Kind Kind;
        public string Name, Note;
        public List<string> Paths = new List<string>();
        public List<string> Files = new List<string>();
        public long Bytes;
        public DateTime Last = DateTime.MinValue;
        public bool Selectable;
        public int OlderDays;
        public AppInfo App;

        public string PathText { get { return Paths.Count == 0 ? "" : string.Join(";  ", Paths.ToArray()); } }

        public string WhatHappens
        {
            get
            {
                switch (Kind)
                {
                    case Kind.Cache: return OlderDays > 0
                        ? "Delete files inside that are older than " + OlderDays + " day(s). Files in use are skipped."
                        : "Delete the files inside. Files in use are skipped.";
                    case Kind.RecycleBin: return "Empty the Recycle Bin of this drive.";
                    case Kind.Files: return "Delete these " + Files.Count + " setup files.";
                    case Kind.Uninstall: return "Open the app's own uninstaller (you confirm there too).";
                    case Kind.Folder: return "Delete this folder and everything in it.";
                }
                return "";
            }
        }
    }

    static class Apps
    {
        const string SkipNames = "Redistributable|Runtime|Driver|Update for|Hotfix|SDK|Bootstrapper|WebView2|Microsoft Edge|PC Health|Windows Subsystem|Microsoft OneDrive";

        static string Str(RegistryKey k, string name) { object o = k.GetValue(name); return o == null ? null : o.ToString(); }

        public static List<AppInfo> Read()
        {
            List<AppInfo> list = new List<AppInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            RegistryHive[] hives = { RegistryHive.LocalMachine, RegistryHive.LocalMachine, RegistryHive.CurrentUser };
            RegistryView[] views = { RegistryView.Registry64, RegistryView.Registry32, RegistryView.Registry64 };
            string[] badRoots = {
                Safety.WinDir, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Safety.SysDrive, Safety.Home,
                Safety.Local, Safety.Roaming, Fs.Join(Safety.Local, "Programs"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) };
            for (int i = 0; i < hives.Length; i++)
            {
                try
                {
                    using (RegistryKey bk = RegistryKey.OpenBaseKey(hives[i], views[i]))
                    using (RegistryKey k = bk.OpenSubKey(AppInfo.UninstallKey))
                    {
                        if (k == null) continue;
                        foreach (string sub in k.GetSubKeyNames())
                        {
                            using (RegistryKey s = k.OpenSubKey(sub))
                            {
                                if (s == null) continue;
                                string name = Str(s, "DisplayName"), us = Str(s, "UninstallString");
                                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(us)) continue;
                                if (Str(s, "SystemComponent") == "1" || Str(s, "ParentKeyName") != null) continue;
                                string rt = Str(s, "ReleaseType");
                                if (rt != null && Regex.IsMatch(rt, "Update|Hotfix")) continue;
                                if (Regex.IsMatch(name, SkipNames, RegexOptions.IgnoreCase)) continue;

                                string loc = null;
                                string il = Str(s, "InstallLocation");
                                if (!string.IsNullOrEmpty(il)) loc = Fs.Norm(il.Trim().Trim('"'));
                                if ((loc == null || !Directory.Exists(loc)) && Str(s, "DisplayIcon") != null)
                                {
                                    string icon = Str(s, "DisplayIcon").Split(',')[0].Trim().Trim('"');
                                    if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                                    {
                                        try { loc = Fs.Norm(Path.GetDirectoryName(icon)); } catch { loc = null; }
                                    }
                                }
                                if (loc != null)
                                {
                                    bool bad = !Directory.Exists(loc) || Safety.Under(loc, Safety.WinDir);
                                    foreach (string b in badRoots) if (b != null && loc.Equals(Fs.Norm(b), StringComparison.OrdinalIgnoreCase)) bad = true;
                                    if (bad) loc = null;
                                }
                                if (!seen.Add(name + "|" + loc)) continue;

                                AppInfo a = new AppInfo();
                                a.Name = name; a.Publisher = Str(s, "Publisher"); a.Location = loc; a.UninstallString = us;
                                a.KeyName = sub; a.Hive = hives[i]; a.View = views[i];
                                long est; if (long.TryParse(Str(s, "EstimatedSize"), out est)) a.Estimated = est * 1024;
                                DateTime d;
                                if (DateTime.TryParseExact(Str(s, "InstallDate") ?? "", "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out d)) a.Installed = d;
                                list.Add(a);
                            }
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        public static void StartUninstaller(string us)
        {
            ProcessStartInfo psi;
            Match g = Regex.Match(us, @"\{[0-9A-Fa-f\-]{36}\}");
            if (us.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0 && g.Success)
                psi = new ProcessStartInfo("msiexec.exe", "/x " + g.Value);
            else
            {
                string t = us.Trim(), exe = null, args = "";
                if (t.StartsWith("\""))
                {
                    int q = t.IndexOf('"', 1);
                    if (q > 1) { exe = t.Substring(1, q - 1); args = t.Substring(q + 1).Trim(); }
                }
                else
                {
                    int e = t.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                    if (e > 0) { exe = t.Substring(0, e + 4); args = t.Substring(e + 4).Trim(); }
                }
                if (exe == null) { exe = "cmd.exe"; args = "/c \"" + t + "\""; }
                psi = new ProcessStartInfo(exe, args);
            }
            psi.UseShellExecute = true; // lets Windows ask for admin (UAC) when the uninstaller needs it
            Process p = Process.Start(psi);
            if (p != null) p.WaitForExit();
        }
    }

    static class Scanner
    {
        static readonly string[] SkipFolderNames = {
            "Temp", "Packages", "Microsoft", "Programs", "npm-cache", "pip", "uv", "Yarn", "NuGet", "CrashDumps",
            "D3DSCache", "NVIDIA", "AMD", "Google", "Mozilla", "BraveSoftware", "Opera Software", "Comms",
            "ConnectedDevicesPlatform", "VirtualStore", "Publishers", "Code", "AppData", ".cache", ".ssh", ".gnupg",
            "Contacts", "Favorites", "Links", "Saved Games", "Searches", "3D Objects", "IntelGraphicsProfiles" };

        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "huggingface", "AI models (Whisper etc.) - apps download them again, but they are big and slow to get" },
            { "torch", "AI models (PyTorch) - downloaded again when needed" },
            { "ms-playwright", "Browsers used by Playwright - get them back with: npx playwright install" },
            { "pnpm", "pnpm package store - downloaded again when needed" },
            { "Docker", "Docker data (images, containers) - check before deleting" } };

        public static int UnusedDays = 60;
        public static long MinApp = 500L * 1024 * 1024;
        public static long MinFolder = 1024L * 1024 * 1024;

        public static List<CleanItem> Scan(string drive, DriveTree tree)
        {
            List<CleanItem> items = new List<CleanItem>();
            bool profileHere = Safety.OnDrive(Safety.Home, drive);
            bool sysHere = Safety.OnDrive(Safety.SysDrive, drive);
            List<string> safePaths = new List<string>();
            string L = Safety.Local, R = Safety.Roaming, H = Safety.Home;

            // ---------- SAFE
            if (profileHere)
            {
                AddCache(items, tree, safePaths, "Windows Temp files (yours, older than 1 day)", 1, L + @"\Temp");
                AddCache(items, tree, safePaths, "npm cache (Node.js)", 0, L + @"\npm-cache");
                AddCache(items, tree, safePaths, "pip cache (Python)", 0, L + @"\pip\cache");
                AddCache(items, tree, safePaths, "uv cache (Python)", 0, L + @"\uv\cache");
                AddCache(items, tree, safePaths, "Yarn cache", 0, L + @"\Yarn\Cache");
                AddCache(items, tree, safePaths, "NuGet download cache", 0, L + @"\NuGet\v3-cache", L + @"\NuGet\Cache");
                AddCache(items, tree, safePaths, "Gradle cache (Android / Java)", 0, H + @"\.gradle\caches");
                AddCache(items, tree, safePaths, "VS Code cache", 0, R + @"\Code\Cache", R + @"\Code\CachedData", R + @"\Code\CachedExtensionVSIXs", R + @"\Code\Code Cache");
                AddCache(items, tree, safePaths, "Graphics shader cache", 0, L + @"\D3DSCache", L + @"\NVIDIA\DXCache", L + @"\NVIDIA\GLCache", L + @"\AMD\DxCache", L + @"\AMD\GLCache");
                AddCache(items, tree, safePaths, "Crash dumps", 0, L + @"\CrashDumps");
                AddCache(items, tree, safePaths, "Windows error reports (yours)", 0, L + @"\Microsoft\Windows\WER\ReportArchive", L + @"\Microsoft\Windows\WER\ReportQueue");
                AddCacheN(items, tree, safePaths, "Windows picture preview cache (thumbnails)", "Windows makes the previews again", 0, L + @"\Microsoft\Windows\Explorer");
                AddCacheN(items, tree, safePaths, "Old internet cache (Windows)", "Temporary internet files", 0, L + @"\Microsoft\Windows\INetCache");
                const string bnote = "Only the cache. Passwords, history and bookmarks stay. Close the browser first";
                AddCacheN(items, tree, safePaths, "Chrome cache", bnote, 0, BrowserCaches(L + @"\Google\Chrome\User Data"));
                AddCacheN(items, tree, safePaths, "Edge cache", bnote, 0, BrowserCaches(L + @"\Microsoft\Edge\User Data"));
                AddCacheN(items, tree, safePaths, "Brave cache", bnote, 0, BrowserCaches(L + @"\BraveSoftware\Brave-Browser\User Data"));
                AddCacheN(items, tree, safePaths, "Firefox cache", bnote, 0, FirefoxCaches(L + @"\Mozilla\Firefox\Profiles"));
                AddCacheN(items, tree, safePaths, "Chat app caches (Discord, Slack, Teams)", "Only the cache. Chats and logins stay. Close the app first", 0,
                    R + @"\discord\Cache", R + @"\discord\Code Cache", R + @"\discord\GPUCache",
                    R + @"\Slack\Cache", R + @"\Slack\Code Cache", R + @"\Slack\GPUCache",
                    R + @"\Microsoft\Teams\Cache", R + @"\Microsoft\Teams\Code Cache", R + @"\Microsoft\Teams\GPUCache");
            }

            try
            {
                string sid = WindowsIdentity.GetCurrent().User.Value;
                string rb = drive + @"\$Recycle.Bin\" + sid;
                if (Directory.Exists(rb))
                {
                    Stats st = tree.StatsOf(rb);
                    if (st.Bytes >= 1024 * 1024)
                    {
                        CleanItem it = NewItem(Group.Safe, Kind.RecycleBin, "Recycle Bin (" + drive + ")", "Files you already deleted", true);
                        it.Paths.Add(rb); it.Bytes = st.Bytes; it.Last = st.Newest;
                        items.Add(it);
                    }
                }
            }
            catch { }

            if (Safety.OnDrive(Safety.Downloads, drive) && Directory.Exists(Safety.Downloads))
            {
                DateTime cut = DateTime.Now.AddDays(-30);
                CleanItem it = NewItem(Group.Safe, Kind.Files, "", "Can be downloaded again from the website", true);
                string[] exts = { ".exe", ".msi", ".msix", ".appx", ".msixbundle" };
                try
                {
                    foreach (FileInfo f in new DirectoryInfo(Safety.Downloads).GetFiles())
                    {
                        if (exts.Contains(f.Extension.ToLowerInvariant()) && f.LastWriteTime < cut)
                        {
                            it.Files.Add(f.FullName); it.Bytes += f.Length;
                            if (f.LastWriteTime > it.Last) it.Last = f.LastWriteTime;
                        }
                    }
                }
                catch { }
                if (it.Files.Count > 0 && it.Bytes >= 1024 * 1024)
                {
                    it.Name = "Old setup files in Downloads (" + it.Files.Count + " files, 30+ days old)";
                    it.Paths.Add(Safety.Downloads);
                    items.Add(it);
                }
            }

            // ---------- REVIEW: apps
            List<AppInfo> apps = Apps.Read();
            Dictionary<string, CleanItem> byLoc = new Dictionary<string, CleanItem>(StringComparer.OrdinalIgnoreCase);
            foreach (AppInfo a in apps.OrderBy(x => x.Name))
            {
                if (a.Location != null && !Safety.OnDrive(a.Location, drive)) continue;
                if (a.Location == null && !sysHere) continue;
                CleanItem prev;
                if (a.Location != null && byLoc.TryGetValue(a.Location, out prev)) { prev.Name += " + " + a.Name; continue; }
                long bytes = a.Estimated;
                DateTime last = a.Installed;
                if (a.Location != null)
                {
                    Stats st = tree.StatsOf(a.Location);
                    if (st.Bytes > 0) bytes = st.Bytes;
                    if (st.Newest > last) last = st.Newest;
                }
                if (bytes < MinApp) continue;
                string note; bool sel = true;
                if (a.Location != null && Safety.InUse(a.Location)) { note = "RUNNING now - close it first"; sel = false; }
                else if (last != DateTime.MinValue && last < DateTime.Now.AddDays(-UnusedDays)) note = "Not changed for " + UnusedDays + "+ days - maybe not needed";
                else note = "Changed recently - probably in use";
                CleanItem it = NewItem(Group.Review, Kind.Uninstall, "App: " + a.Name, note, sel);
                it.Paths.Add(a.Location ?? "(install folder unknown)");
                it.Bytes = bytes; it.Last = last; it.App = a;
                items.Add(it);
                if (a.Location != null) byLoc[a.Location] = it;
            }

            // ---------- REVIEW: big data folders
            if (profileHere)
            {
                HashSet<string> appLocs = new HashSet<string>(apps.Where(x => x.Location != null).Select(x => x.Location), StringComparer.OrdinalIgnoreCase);
                List<string> cands = new List<string>();
                string[] bases = { L, R, Fs.Join(L, "Programs"), Fs.Join(H, ".cache"), H };
                foreach (string bse in bases)
                {
                    if (bse == null || !Directory.Exists(bse)) continue;
                    Fs.List(bse, delegate(string name, uint a, long size, DateTime wt)
                    {
                        if ((a & Fs.DIR) == 0 || (a & Fs.REPARSE) != 0) return;
                        if (SkipFolderNames.Contains(name, StringComparer.OrdinalIgnoreCase) || name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase)) return;
                        string fp = Fs.Join(bse, name);
                        if (appLocs.Contains(fp)) return;
                        foreach (string s in safePaths) if (Safety.Under(s, fp)) return;
                        if (!Safety.SafeToDelete(fp, false)) return;
                        cands.Add(fp);
                    });
                }
                foreach (string fp in cands)
                {
                    Stats st = tree.StatsOf(fp);
                    if (st.Bytes < MinFolder) continue;
                    string leaf = Path.GetFileName(fp);
                    string word = Regex.Split(leaf.TrimStart('.'), @"[\s\-_\.]+").FirstOrDefault(w => w.Length >= 3);
                    AppInfo owner = word == null ? null : apps.FirstOrDefault(x => ((x.Name ?? "") + " " + (x.Publisher ?? "")).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
                    string note; bool sel = true; string known;
                    bool isKnown = Known.TryGetValue(leaf, out known);
                    bool inHomeRoot = string.Equals(Path.GetDirectoryName(fp), H, StringComparison.OrdinalIgnoreCase);
                    if (inHomeRoot && !leaf.StartsWith(".") && !isKnown)
                    {
                        // A normal folder directly in the user folder is most likely the user's own work. Never offer it for deletion.
                        CleanItem own = NewItem(Group.Keep, Kind.Info, "Folder: " + leaf, "Looks like your own folder - never deleted here. Open it in Explorer to check", false);
                        own.Paths.Add(fp); own.Bytes = st.Bytes; own.Last = st.Newest;
                        items.Add(own);
                        continue;
                    }
                    if (Safety.InUse(fp)) { note = "IN USE by a running program - close it first"; sel = false; }
                    else if (isKnown) note = known;
                    else if (owner != null) note = "Data of installed app '" + owner.Name + "' - deleting resets it";
                    else if (inHomeRoot) note = "Data of a tool or program - look inside before deleting";
                    else note = "No installed app with this name found - may be left over. Look inside before deleting";
                    CleanItem it = NewItem(Group.Review, Kind.Folder, "Folder: " + leaf, note, sel);
                    it.Paths.Add(fp); it.Bytes = st.Bytes; it.Last = st.Newest;
                    items.Add(it);
                }
            }

            // ---------- KEEP (info only)
            foreach (KeyValuePair<string, string> kv in Safety.UserFolders)
            {
                if (kv.Value == null || !Safety.OnDrive(kv.Value, drive) || !Directory.Exists(kv.Value)) continue;
                Stats st = tree.StatsOf(kv.Value);
                CleanItem it = NewItem(Group.Keep, Kind.Info, "Your " + kv.Key, "Your own files - move big photos/videos to another drive yourself", false);
                it.Paths.Add(kv.Value); it.Bytes = st.Bytes; it.Last = st.Newest;
                items.Add(it);
            }
            if (profileHere)
            {
                string[,] br = {
                    { "Chrome profile", L + @"\Google\Chrome\User Data", "Clear cache inside Chrome: Ctrl+Shift+Delete > Cached images and files" },
                    { "Edge profile", L + @"\Microsoft\Edge\User Data", "Clear cache inside Edge: Ctrl+Shift+Delete > Cached images and files" },
                    { "Firefox profile", L + @"\Mozilla\Firefox\Profiles", "Clear cache inside Firefox: Ctrl+Shift+Delete > Cache" } };
                for (int i = 0; i < br.GetLength(0); i++)
                {
                    if (!Directory.Exists(br[i, 1])) continue;
                    Stats st = tree.StatsOf(br[i, 1]);
                    if (st.Bytes < 100L * 1024 * 1024) continue;
                    CleanItem it = NewItem(Group.Keep, Kind.Info, br[i, 0], br[i, 2], false);
                    it.Paths.Add(Fs.Norm(br[i, 1])); it.Bytes = st.Bytes; it.Last = st.Newest;
                    items.Add(it);
                }
            }
            if (sysHere)
            {
                Fs.List(drive, delegate(string name, uint a, long size, DateTime wt)
                {
                    if ((a & Fs.DIR) != 0) return;
                    string tip = null;
                    if (name.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase)) tip = "Hibernate file. Never use Hibernate? Admin command: powercfg /h off";
                    if (name.Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase)) tip = "Windows memory file - leave it";
                    if (tip == null) return;
                    CleanItem it = NewItem(Group.Keep, Kind.Info, "System file: " + name, tip, false);
                    it.Paths.Add(Fs.Join(drive, name)); it.Bytes = size;
                    items.Add(it);
                });
                if (Safety.WinDir != null)
                {
                    Stats st = tree.StatsOf(Safety.WinDir);
                    CleanItem it = NewItem(Group.Keep, Kind.Info, "Windows system folder", "Windows itself - never touched. Use Settings > Storage > Temporary files", false);
                    it.Paths.Add(Safety.WinDir); it.Bytes = st.Bytes; it.Last = st.Newest;
                    items.Add(it);
                }
            }
            else if (tree.Root != null)
            {
                foreach (DirNode c in tree.Root.Children.OrderByDescending(x => x.Size).Take(8))
                {
                    if (c.Size < 100L * 1024 * 1024 || c.Name.StartsWith("$")) continue;
                    CleanItem it = NewItem(Group.Keep, Kind.Info, "Folder: " + c.Name, "Your files on this drive - see the Explore tab", false);
                    it.Paths.Add(c.Path); it.Bytes = c.Size; it.Last = c.Newest;
                    items.Add(it);
                }
            }

            List<CleanItem> ordered = new List<CleanItem>();
            ordered.AddRange(items.Where(x => x.Group == Group.Safe).OrderByDescending(x => x.Bytes));
            ordered.AddRange(items.Where(x => x.Group == Group.Review).OrderByDescending(x => x.Bytes));
            ordered.AddRange(items.Where(x => x.Group == Group.Keep).OrderByDescending(x => x.Bytes));
            return ordered;
        }

        static CleanItem NewItem(Group g, Kind k, string name, string note, bool sel)
        {
            CleanItem it = new CleanItem();
            it.Group = g; it.Kind = k; it.Name = name; it.Note = note; it.Selectable = sel;
            return it;
        }

        // Cache folders of every profile of a Chromium browser (Chrome, Edge, Brave).
        static string[] BrowserCaches(string userData)
        {
            List<string> l = new List<string>();
            try
            {
                if (!Directory.Exists(userData)) return l.ToArray();
                foreach (string prof in Directory.GetDirectories(userData))
                {
                    string leaf = Path.GetFileName(prof);
                    if (leaf != "Default" && !leaf.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) continue;
                    l.Add(prof + @"\Cache"); l.Add(prof + @"\Code Cache"); l.Add(prof + @"\GPUCache");
                }
            }
            catch { }
            return l.ToArray();
        }

        static string[] FirefoxCaches(string profiles)
        {
            List<string> l = new List<string>();
            try
            {
                if (!Directory.Exists(profiles)) return l.ToArray();
                foreach (string prof in Directory.GetDirectories(profiles)) l.Add(prof + @"\cache2");
            }
            catch { }
            return l.ToArray();
        }

        static void AddCache(List<CleanItem> items, DriveTree tree, List<string> safePaths, string name, int olderDays, params string[] paths)
        {
            AddCacheN(items, tree, safePaths, name, "Rebuilds itself when needed", olderDays, paths);
        }

        static void AddCacheN(List<CleanItem> items, DriveTree tree, List<string> safePaths, string name, string note, int olderDays, params string[] paths)
        {
            CleanItem it = NewItem(Group.Safe, Kind.Cache, name, note, true);
            it.OlderDays = olderDays;
            foreach (string p in paths)
            {
                string n = Fs.Norm(p);
                if (n == null || !Directory.Exists(n)) continue;
                safePaths.Add(n);
                if (!Safety.SafeToDelete(n, true)) continue;
                Stats st = tree.StatsOf(n);
                it.Bytes += st.Bytes;
                if (st.Newest > it.Last) it.Last = st.Newest;
                it.Paths.Add(n);
            }
            if (it.Paths.Count > 0 && it.Bytes >= 1024 * 1024) items.Add(it);
        }
    }

    // ------------------------------------------------------------------ helpers
    // ------------------------------------------------------------------ duplicate files
    public class DupFile { public string Path; public long Size; public DateTime Write; public DupGroup Group; }

    public class DupGroup
    {
        public long Size;
        public List<DupFile> Files = new List<DupFile>();   // newest first
        public long Wasted { get { return Size * Math.Max(0, Files.Count - 1); } }
    }

    // Finds files with the same content, cheapest step first, each step only on what the one before left:
    //   1. the same size (already known from the scan, no disk access)
    //   2. the same first 64 KB (one short read each); two names of one file (hard links) count as one file
    //   3. the same whole content
    // A file that cannot be read, or that changed since the scan, is skipped and counted. It only reads.
    public class DupSearch
    {
        public volatile bool Cancel;
        public volatile string Phase = "";
        public long Done, Total, Skipped;
        public List<DupGroup> Groups = new List<DupGroup>();
        const int Head = 64 * 1024;

        public void Run(List<BigFile> all, long minBytes)
        {
            Phase = "Comparing file sizes";
            Dictionary<long, List<BigFile>> bySize = new Dictionary<long, List<BigFile>>();
            foreach (BigFile f in all)
            {
                if (Cancel) return;
                if (f.Size < minBytes || !Safety.InDupScope(f.Path)) continue;
                List<BigFile> l;
                if (!bySize.TryGetValue(f.Size, out l)) { l = new List<BigFile>(); bySize[f.Size] = l; }
                l.Add(f);
            }
            List<List<BigFile>> step1 = bySize.Values.Where(x => x.Count > 1).ToList();

            Phase = "Reading the start of each file";
            Total = step1.Sum(x => (long)x.Count); Done = 0;
            List<List<BigFile>> step2 = new List<List<BigFile>>();
            foreach (List<BigFile> g in step1)
            {
                Dictionary<string, List<BigFile>> byHead = new Dictionary<string, List<BigFile>>();
                HashSet<string> ids = new HashSet<string>();
                foreach (BigFile f in g)
                {
                    if (Cancel) return;
                    Interlocked.Increment(ref Done);
                    string id;
                    string h = Hash(f, Head, out id);
                    if (h == null) { Interlocked.Increment(ref Skipped); continue; }
                    if (id != null && !ids.Add(id)) continue;   // another name of a file we already have
                    List<BigFile> l;
                    if (!byHead.TryGetValue(h, out l)) { l = new List<BigFile>(); byHead[h] = l; }
                    l.Add(f);
                }
                foreach (List<BigFile> l in byHead.Values) if (l.Count > 1) step2.Add(l);
            }

            Phase = "Comparing whole files";
            Total = step2.Sum(x => (long)x.Count); Done = 0;
            List<DupGroup> res = new List<DupGroup>();
            foreach (List<BigFile> g in step2)
            {
                Dictionary<string, List<BigFile>> byAll = new Dictionary<string, List<BigFile>>();
                foreach (BigFile f in g)
                {
                    if (Cancel) return;
                    Interlocked.Increment(ref Done);
                    string id;
                    string h = f.Size <= Head ? "same" : Hash(f, long.MaxValue, out id);
                    if (h == null) { Interlocked.Increment(ref Skipped); continue; }
                    List<BigFile> l;
                    if (!byAll.TryGetValue(h, out l)) { l = new List<BigFile>(); byAll[h] = l; }
                    l.Add(f);
                }
                foreach (List<BigFile> l in byAll.Values)
                {
                    if (l.Count < 2) continue;
                    DupGroup dg = new DupGroup();
                    dg.Size = l[0].Size;
                    foreach (BigFile f in l.OrderByDescending(x => x.Write))
                    {
                        DupFile d = new DupFile(); d.Path = f.Path; d.Size = f.Size; d.Write = f.Write; d.Group = dg;
                        dg.Files.Add(d);
                    }
                    res.Add(dg);
                }
            }
            if (Cancel) return;
            Groups = res.OrderByDescending(x => x.Wasted).ToList();
            Phase = "";
        }

        // Still the file the scan saw? (same size and time, a real local file)
        public static bool Unchanged(string path, long size, DateTime write)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return false;
                uint a = (uint)fi.Attributes;
                if ((a & (Fs.REPARSE | Fs.CLOUD | Fs.DIR)) != 0) return false;
                return fi.Length == size && fi.LastWriteTime == write;
            }
            catch { return false; }
        }

        string Hash(BigFile f, long limit, out string id)
        {
            id = null;
            try
            {
                if (!Unchanged(f.Path, f.Size, f.Write)) return null;
                using (FileStream fs = new FileStream(f.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
                using (SHA256 sha = new SHA256Cng())
                {
                    Native.BY_HANDLE_FILE_INFORMATION bi;
                    if (Native.GetFileInformationByHandle(fs.SafeFileHandle, out bi) && bi.Links > 1)
                        id = bi.Vol + ":" + bi.IndexHigh + ":" + bi.IndexLow;
                    byte[] buf = new byte[limit <= Head ? Head : 1 << 20];
                    long left = limit;
                    while (left > 0)
                    {
                        if (Cancel) return null;
                        int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                        if (n <= 0) break;
                        sha.TransformBlock(buf, 0, n, null, 0);
                        left -= n;
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    return Convert.ToBase64String(sha.Hash);
                }
            }
            catch { return null; }
        }
    }

    static class Fmt
    {
        public static string Size(long b)
        {
            if (b < 0) return "?";
            double d = b;
            if (d >= 1073741824) return (d / 1073741824).ToString("0.0") + " GB";
            if (d >= 1048576) return (d / 1048576).ToString("0") + " MB";
            if (d >= 1024) return (d / 1024).ToString("0") + " KB";
            return b + " B";
        }

        public static string Age(DateTime t)
        {
            if (t == DateTime.MinValue || t.Year < 1990) return "-";
            int days = (int)(DateTime.Now - t).TotalDays;
            string ago = days <= 0 ? "today" : days == 1 ? "1 day ago" : days + " days ago";
            return t.ToString("yyyy-MM-dd") + "  (" + ago + ")";
        }
    }

    static class Logger
    {
        public static string Dir, LogFile;
        static readonly object lk = new object();
        public static Action<string> Ui;

        public static void Init(string appDir)
        {
            string[] tries = { Path.Combine(appDir, "logs"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCCleaner", "logs") };
            foreach (string t in tries)
            {
                try
                {
                    Directory.CreateDirectory(t);
                    string f = Path.Combine(t, "pc-cleaner-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                    File.AppendAllText(f, "");
                    Dir = t; LogFile = f; return;
                }
                catch { }
            }
        }

        public static void Write(string msg)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg;
            lock (lk)
            {
                try { if (LogFile != null) File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd ") + line + Environment.NewLine, Encoding.UTF8); }
                catch { }
            }
            Action<string> ui = Ui;
            if (ui != null) ui(line);
        }
    }
}
