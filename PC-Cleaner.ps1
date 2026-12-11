<#
.SYNOPSIS
  PC Cleaner - safely free up space on drive C (Windows 10/11).

.DESCRIPTION
  1. Scans drive C (read-only) and lists what is taking space, in 3 groups:
       [SAFE]   caches that rebuild themselves (npm, pip, uv, Temp, Recycle Bin ...)
       [REVIEW] big apps you have not used for a long time + big data folders
       [KEEP]   your own files and system - shown for information only, never touched
  2. You pick item numbers, see a preview, and type YES. Nothing is deleted before that.
  3. Files that are in use are skipped. Every action is written to the logs folder.

  Never touched: C:\Windows, Program Files, ProgramData, Documents, Desktop,
  Pictures, Videos, Music, OneDrive, and anything outside your user folder.

.PARAMETER ScanOnly
  Only scan and show the report. No questions, nothing deleted.

.PARAMETER DryRun
  Go through the whole flow (pick items, preview) but delete nothing.

.EXAMPLE
  .\PC-Cleaner.ps1 -ScanOnly
  .\PC-Cleaner.ps1 -DryRun
  .\PC-Cleaner.ps1
#>
[CmdletBinding()]
param(
    [switch]$ScanOnly,
    [switch]$DryRun,
    [int]$UnusedDays = 60,     # app/folder not changed for this many days = "not used"
    [int]$MinAppMB = 500,      # only list apps bigger than this
    [int]$MinFolderMB = 1024   # only list data folders bigger than this
)

$ErrorActionPreference = 'Continue'
Set-StrictMode -Off
$Version = '1.1.0'

# ---------------------------------------------------------------- setup ----
$Root = $PSScriptRoot
if (-not $Root) { $Root = (Get-Location).Path }
$LogDir    = Join-Path $Root 'logs'
$ReportDir = Join-Path $Root 'reports'
New-Item -ItemType Directory -Force -Path $LogDir, $ReportDir | Out-Null
$Stamp   = Get-Date -Format 'yyyyMMdd-HHmmss'
$LogFile = Join-Path $LogDir "pc-cleaner-$Stamp.log"

function Write-Log([string]$Message) {
    $line = '{0}  {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    Add-Content -Path $LogFile -Value $line -Encoding UTF8
}

# Fast folder size + delete engine (C#), handles long paths and skips links.
if (-not ('PcCleaner.Fs' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
namespace PcCleaner {
  public class ScanResult { public long Bytes; public long Files; public DateTime Newest = DateTime.MinValue; public long Errors; }
  public class DeleteResult { public long FreedBytes; public long DeletedFiles; public long SkippedFiles; public List<string> Skipped = new List<string>(); }
  public static class Fs {
    // cloud placeholder files (OneDrive etc.) take no local space - never count or delete them
    const int CloudMask = 0x00400000 | 0x00040000 | 0x00001000;
    static bool longOk = Detect();
    static bool Detect() {
      try { return new DirectoryInfo(@"\\?\" + Path.GetTempPath()).Exists; } catch { return false; }
    }
    public static string Lp(string p) {
      if (!longOk || p.StartsWith(@"\\?\")) return p;
      if (p.StartsWith(@"\\")) return @"\\?\UNC\" + p.Substring(2);
      return @"\\?\" + p;
    }
    public static string Short(string p) {
      if (p.StartsWith(@"\\?\UNC\")) return @"\\" + p.Substring(8);
      if (p.StartsWith(@"\\?\")) return p.Substring(4);
      return p;
    }
    public static ScanResult Measure(string path) {
      ScanResult r = new ScanResult();
      string root = Lp(path);
      if (!Directory.Exists(root)) return r;
      Stack<string> st = new Stack<string>(); st.Push(root);
      while (st.Count > 0) {
        string d = st.Pop();
        FileSystemInfo[] items;
        try { items = new DirectoryInfo(d).GetFileSystemInfos(); } catch { r.Errors++; continue; }
        foreach (FileSystemInfo e in items) {
          try {
            FileAttributes a = e.Attributes;
            if ((a & FileAttributes.ReparsePoint) != 0) continue;
            if ((a & FileAttributes.Directory) != 0) { st.Push(e.FullName); continue; }
            FileInfo f = (FileInfo)e;
            if (((int)a & CloudMask) != 0) continue;
            if (f.LastWriteTime > r.Newest) r.Newest = f.LastWriteTime;
            r.Bytes += f.Length; r.Files++;
          } catch { r.Errors++; }
        }
      }
      return r;
    }
    // Deletes files under path (only files older than olderThan). Links are never followed or deleted.
    public static DeleteResult DeleteTree(string path, bool removeRoot, DateTime olderThan) {
      DeleteResult r = new DeleteResult();
      string root = Lp(path);
      if (!Directory.Exists(root)) return r;
      List<string> dirs = new List<string>();
      Stack<string> st = new Stack<string>(); st.Push(root);
      while (st.Count > 0) {
        string d = st.Pop(); dirs.Add(d);
        FileSystemInfo[] items;
        try { items = new DirectoryInfo(d).GetFileSystemInfos(); } catch { continue; }
        foreach (FileSystemInfo e in items) {
          FileAttributes a;
          try { a = e.Attributes; } catch { continue; }
          if ((a & FileAttributes.ReparsePoint) != 0) continue;
          if ((a & FileAttributes.Directory) != 0) { st.Push(e.FullName); continue; }
          if (((int)a & CloudMask) != 0) continue;
          FileInfo f = (FileInfo)e;
          try {
            if (f.LastWriteTime >= olderThan) continue;
            long len = f.Length;
            if ((a & FileAttributes.ReadOnly) != 0) f.Attributes = FileAttributes.Normal;
            f.Delete();
            r.FreedBytes += len; r.DeletedFiles++;
          } catch {
            r.SkippedFiles++;
            if (r.Skipped.Count < 10) r.Skipped.Add(Short(f.FullName));
          }
        }
      }
      for (int i = dirs.Count - 1; i >= 0; i--) {
        if (i == 0 && !removeRoot) continue;
        try { Directory.Delete(dirs[i], false); } catch { }
      }
      return r;
    }
    public static long DeleteFile(string path) {
      FileInfo f = new FileInfo(Lp(path));
      if (!f.Exists) return 0;
      long len = f.Length;
      if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes = FileAttributes.Normal;
      f.Delete();
      return len;
    }
  }
}
'@
}

# ------------------------------------------------------------- helpers ----
function Format-Size([double]$Bytes) {
    if ($Bytes -ge 1GB) { return '{0:N1} GB' -f ($Bytes / 1GB) }
    if ($Bytes -ge 1MB) { return '{0:N0} MB' -f ($Bytes / 1MB) }
    if ($Bytes -ge 1KB) { return '{0:N0} KB' -f ($Bytes / 1KB) }
    return '{0:N0} B' -f $Bytes
}

function Format-Age($Date) {
    if (-not $Date -or $Date -eq [datetime]::MinValue) { return 'unknown' }
    $days = [int]((Get-Date) - $Date).TotalDays
    return '{0} ({1}d ago)' -f $Date.ToString('yyyy-MM-dd'), $days
}

function Get-FullPath([string]$Path) {
    if (-not $Path) { return $null }
    try { return [IO.Path]::GetFullPath($Path).TrimEnd('\') } catch { return $null }
}

function Test-Under([string]$Path, [string]$Parent) {
    if (-not $Path -or -not $Parent) { return $false }
    return ($Path -ieq $Parent) -or $Path.StartsWith($Parent + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Get-FreeBytes { return (Get-PSDrive -Name $env:SystemDrive.TrimEnd(':')).Free }

$SysDrive    = $env:SystemDrive                      # usually C:
$UserHome    = Get-FullPath $env:USERPROFILE
$LocalApp    = Get-FullPath $env:LOCALAPPDATA
$RoamingApp  = Get-FullPath $env:APPDATA

$shellFolders = Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders' -ErrorAction SilentlyContinue
$Downloads = $null
if ($shellFolders) { $Downloads = $shellFolders.'{374DE290-123F-4565-9164-39C4925E467B}' }
if ($Downloads) { $Downloads = Get-FullPath ([Environment]::ExpandEnvironmentVariables($Downloads)) }
if (-not $Downloads) { $Downloads = Join-Path $UserHome 'Downloads' }

$UserFolders = [ordered]@{
    'Documents' = [Environment]::GetFolderPath('MyDocuments')
    'Desktop'   = [Environment]::GetFolderPath('Desktop')
    'Pictures'  = [Environment]::GetFolderPath('MyPictures')
    'Videos'    = [Environment]::GetFolderPath('MyVideos')
    'Music'     = [Environment]::GetFolderPath('MyMusic')
    'Downloads' = $Downloads
}

# Never delete anything inside these.
$Blocked = @(
    $env:windir, $env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:ProgramW6432, $env:ProgramData,
    $env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial,
    (Join-Path $UserHome '.ssh'), (Join-Path $UserHome '.gnupg'), $Root
) + @($UserFolders.Values) | Where-Object { $_ } | ForEach-Object { Get-FullPath $_ } | Where-Object { $_ }

# Never delete these folders themselves (their content may be listed separately).
$NeverRoots = @("$SysDrive", $UserHome, $LocalApp, $RoamingApp, (Join-Path $LocalApp 'Programs'),
    (Join-Path $UserHome '.cache'), (Join-Path $UserHome 'AppData'), (Join-Path $LocalApp 'Temp')) |
    ForEach-Object { Get-FullPath $_ }

function Test-SafeToDelete([string]$Path, [switch]$AllowRoot) {
    $full = Get-FullPath $Path
    if (-not $full) { return $false }
    if (-not (Test-Under $full $UserHome) -or $full -ieq $UserHome) { return $false }
    foreach ($b in $Blocked) { if (Test-Under $full $b) { return $false } }
    if (-not $AllowRoot) { foreach ($n in $NeverRoots) { if ($full -ieq $n) { return $false } } }
    return $true
}

# Paths of programs running right now (to mark folders "in use").
$RunningPaths = @(Get-Process -ErrorAction SilentlyContinue | ForEach-Object { try { $_.Path } catch { } } |
    Where-Object { $_ } | Sort-Object -Unique)
function Test-InUse([string]$Folder) {
    foreach ($p in $RunningPaths) { if (Test-Under $p $Folder) { return $true } }
    return $false
}

$Items = New-Object System.Collections.Generic.List[object]
function Add-Item($Group, $Kind, $Name, $Path, $Bytes, $LastChanged, $Note, $Selectable, $Extra) {
    $Items.Add([pscustomobject]@{
        Id = 0; Group = $Group; Kind = $Kind; Name = $Name; Path = $Path; Bytes = [long]$Bytes
        LastChanged = $LastChanged; Note = $Note; Selectable = [bool]$Selectable; Extra = $Extra
    })
}

# ------------------------------------------------------------------ scan ----
Clear-Host
Write-Host ''
Write-Host "  PC CLEANER v$Version  -  free up space on drive $SysDrive safely" -ForegroundColor Cyan
Write-Host '  Scanning (read-only, nothing is deleted)... this can take a few minutes.' -ForegroundColor Gray
Write-Host ''

$FreeBefore = Get-FreeBytes
$drive = Get-PSDrive -Name $SysDrive.TrimEnd(':')
$TotalBytes = $drive.Used + $drive.Free
Write-Log "PC Cleaner $Version start. Mode: $(if ($ScanOnly) {'ScanOnly'} elseif ($DryRun) {'DryRun'} else {'Normal'}). Free: $(Format-Size $FreeBefore) of $(Format-Size $TotalBytes)"

# --- [SAFE] caches -----------------------------------------------------------
$SafeCaches = @(
    @{ Name = 'Windows Temp files (yours, older than 1 day)'; Paths = @($env:TEMP); OlderDays = 1 }
    @{ Name = 'npm cache (Node.js)';          Paths = @("$LocalApp\npm-cache") }
    @{ Name = 'pip cache (Python)';           Paths = @("$LocalApp\pip\cache") }
    @{ Name = 'uv cache (Python)';            Paths = @("$LocalApp\uv\cache") }
    @{ Name = 'Yarn cache';                   Paths = @("$LocalApp\Yarn\Cache") }
    @{ Name = 'NuGet download cache';         Paths = @("$LocalApp\NuGet\v3-cache", "$LocalApp\NuGet\Cache") }
    @{ Name = 'Gradle cache (Android/Java)';  Paths = @("$UserHome\.gradle\caches") }
    @{ Name = 'VS Code cache';                Paths = @("$RoamingApp\Code\Cache", "$RoamingApp\Code\CachedData", "$RoamingApp\Code\CachedExtensionVSIXs", "$RoamingApp\Code\Code Cache") }
    @{ Name = 'Graphics shader cache';        Paths = @("$LocalApp\D3DSCache", "$LocalApp\NVIDIA\DXCache", "$LocalApp\NVIDIA\GLCache", "$LocalApp\AMD\DxCache", "$LocalApp\AMD\GLCache") }
    @{ Name = 'Crash dumps';                  Paths = @("$LocalApp\CrashDumps") }
    @{ Name = 'Windows error reports (yours)'; Paths = @("$LocalApp\Microsoft\Windows\WER\ReportArchive", "$LocalApp\Microsoft\Windows\WER\ReportQueue") }
)
$SafePaths = @()
$i = 0
foreach ($c in $SafeCaches) {
    $i++
    Write-Progress -Activity 'Scanning caches' -Status $c.Name -PercentComplete ($i * 100 / $SafeCaches.Count)
    $bytes = 0; $newest = [datetime]::MinValue; $found = @()
    foreach ($p in $c.Paths) {
        $fp = Get-FullPath $p
        if (-not $fp -or -not (Test-Path -LiteralPath $fp)) { continue }
        $SafePaths += $fp
        if (-not (Test-SafeToDelete $fp -AllowRoot)) { continue }
        $r = [PcCleaner.Fs]::Measure($fp)
        $bytes += $r.Bytes; $found += $fp
        if ($r.Newest -gt $newest) { $newest = $r.Newest }
    }
    if ($found.Count -gt 0 -and $bytes -ge 1MB) {
        $older = 0; if ($c.OlderDays) { $older = $c.OlderDays }
        Add-Item 'SAFE' 'Cache' $c.Name ($found -join '; ') $bytes $newest 'Rebuilds itself when needed' $true @{ Paths = $found; OlderDays = $older }
    }
}

# Recycle Bin (current user, drive C)
try {
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $rb = Join-Path ($SysDrive + '\$Recycle.Bin') $sid
    $r = [PcCleaner.Fs]::Measure($rb)
    if ($r.Bytes -ge 1MB) { Add-Item 'SAFE' 'RecycleBin' 'Recycle Bin' $rb $r.Bytes $r.Newest 'Files you already deleted' $true $null }
} catch { }

# Old installers in Downloads (only if Downloads is on drive C)
if ((Test-Path -LiteralPath $Downloads) -and (Test-Under $Downloads $SysDrive)) {
    $cut = (Get-Date).AddDays(-30)
    $setup = @(Get-ChildItem -LiteralPath $Downloads -File -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Extension -in '.exe', '.msi', '.msix', '.appx', '.msixbundle' -and $_.LastWriteTime -lt $cut })
    if ($setup.Count -gt 0) {
        $sum = ($setup | Measure-Object Length -Sum).Sum
        $newest = ($setup | Sort-Object LastWriteTime -Descending | Select-Object -First 1).LastWriteTime
        if ($sum -ge 1MB) {
            Add-Item 'SAFE' 'Files' "Old setup files in Downloads ($($setup.Count) files, 30+ days old)" $Downloads $sum $newest 'Can be downloaded again from the website' $true @{ Files = @($setup | ForEach-Object { $_.FullName }) }
        }
    }
}

# --- [REVIEW] installed apps -------------------------------------------------
Write-Progress -Activity 'Scanning installed apps' -Status 'Reading the Windows app list' -PercentComplete 0
$SkipNames = 'Redistributable|Runtime|Driver|Update for|Hotfix|SDK|Bootstrapper|WebView2|Microsoft Edge|PC Health|Windows Subsystem|Microsoft OneDrive'
$Apps = New-Object System.Collections.Generic.List[object]
$regRoots = @(
    @{ Path = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall';             Scope = 'All users' },
    @{ Path = 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'; Scope = 'All users' },
    @{ Path = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall';             Scope = 'This user' }
)
foreach ($rr in $regRoots) {
    foreach ($k in @(Get-ChildItem -Path $rr.Path -ErrorAction SilentlyContinue)) {
        $p = Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue
        if (-not $p -or -not $p.DisplayName -or -not $p.UninstallString) { continue }
        if ($p.SystemComponent -eq 1 -or $p.ParentKeyName -or $p.ReleaseType -match 'Update|Hotfix') { continue }
        if ($p.DisplayName -match $SkipNames) { continue }
        $loc = $null
        if ($p.InstallLocation) { $loc = Get-FullPath ($p.InstallLocation.Trim().Trim('"')) }
        if ((-not $loc -or -not (Test-Path -LiteralPath $loc)) -and $p.DisplayIcon) {
            $icon = ($p.DisplayIcon -split ',')[0].Trim().Trim('"')
            if ($icon -match '\.exe$') { $loc = Get-FullPath (Split-Path $icon -Parent) }
        }
        # never measure a whole root like Program Files or C:\Windows
        if ($loc) {
            $bad = $false
            foreach ($b in @($env:windir, $env:ProgramFiles, ${env:ProgramFiles(x86)}, $SysDrive, $UserHome, $LocalApp, $RoamingApp, (Join-Path $LocalApp 'Programs'), $env:ProgramData)) {
                if ($b -and $loc -ieq (Get-FullPath $b)) { $bad = $true }
            }
            if ((Test-Under $loc $env:windir) -or -not (Test-Path -LiteralPath $loc)) { $bad = $true }
            if ($bad) { $loc = $null }
        }
        $installed = [datetime]::MinValue
        if ($p.InstallDate) { try { $installed = [datetime]::ParseExact([string]$p.InstallDate, 'yyyyMMdd', $null) } catch { } }
        $est = 0; if ($p.EstimatedSize) { $est = [long]$p.EstimatedSize * 1KB }
        $Apps.Add([pscustomobject]@{
            Name = $p.DisplayName; Publisher = $p.Publisher; Location = $loc; Estimated = $est; Installed = $installed
            UninstallString = $p.UninstallString; KeyPath = $k.PSPath; Scope = $rr.Scope
        })
    }
}
$Apps = @($Apps | Sort-Object Name, Location -Unique)

$seenLoc = @{}
$n = 0
foreach ($a in $Apps) {
    if ($a.Location) {
        if ($seenLoc.ContainsKey($a.Location)) { $seenLoc[$a.Location].Name += " + $($a.Name)"; continue }
    }
    $n++
    Write-Progress -Activity 'Scanning installed apps' -Status $a.Name -PercentComplete ($n * 100 / [Math]::Max(1, $Apps.Count))
    $bytes = $a.Estimated; $last = $a.Installed
    if ($a.Location) {
        $r = [PcCleaner.Fs]::Measure($a.Location)
        if ($r.Bytes -gt 0) { $bytes = $r.Bytes }
        if ($r.Newest -gt $last) { $last = $r.Newest }
    }
    if ($bytes -lt ($MinAppMB * 1MB)) { continue }
    $sel = $true
    if ($a.Location -and (Test-InUse $a.Location)) { $note = 'RUNNING now - close it first'; $sel = $false }
    elseif ($last -ne [datetime]::MinValue -and $last -lt (Get-Date).AddDays(-$UnusedDays)) { $note = "Not changed for $UnusedDays+ days - maybe not needed" }
    else { $note = 'Changed recently - probably in use' }
    $where = $a.Location; if (-not $where) { $where = '(install folder unknown)' }
    Add-Item 'REVIEW' 'Uninstall' "App: $($a.Name)" $where $bytes $last $note $sel $a
    if ($a.Location) { $seenLoc[$a.Location] = $Items[$Items.Count - 1] }
}

# --- [REVIEW] big data folders (leftovers, model caches ...) ------------------
$AppLocations = @($Apps | Where-Object { $_.Location } | ForEach-Object { $_.Location })
$AppWords = @($Apps | ForEach-Object { "$($_.Name) $($_.Publisher)" })
$SkipFolderNames = @('Temp', 'Packages', 'Microsoft', 'Programs', 'npm-cache', 'pip', 'uv', 'Yarn', 'NuGet',
    'CrashDumps', 'D3DSCache', 'NVIDIA', 'AMD', 'Google', 'Mozilla', 'BraveSoftware', 'Opera Software',
    'Comms', 'ConnectedDevicesPlatform', 'VirtualStore', 'Publishers', 'Code', 'AppData', '.cache', '.ssh', '.gnupg',
    'Contacts', 'Favorites', 'Links', 'Saved Games', 'Searches', '3D Objects', 'OneDrive', 'IntelGraphicsProfiles')
$KnownFolders = @{
    'huggingface'   = 'AI models (Whisper etc.) - apps download them again, but big and slow'
    'torch'         = 'AI models (PyTorch) - downloaded again when needed'
    'ms-playwright' = 'Browsers for Playwright - get back with: npx playwright install'
    'pnpm'          = 'pnpm package store - downloaded again when needed'
    'Docker'        = 'Docker data (images, containers) - check before deleting'
}
$candidates = New-Object System.Collections.Generic.List[string]
foreach ($base in @($LocalApp, $RoamingApp, (Join-Path $LocalApp 'Programs'), (Join-Path $UserHome '.cache'), $UserHome)) {
    if (-not (Test-Path -LiteralPath $base)) { continue }
    foreach ($d in @(Get-ChildItem -LiteralPath $base -Directory -Force -ErrorAction SilentlyContinue)) {
        if ($d.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($SkipFolderNames -contains $d.Name -or $d.Name -like 'OneDrive*') { continue }
        $fp = Get-FullPath $d.FullName
        if ($AppLocations -contains $fp) { continue }
        $isSafe = $false; foreach ($s in $SafePaths) { if (Test-Under $s $fp) { $isSafe = $true } }
        if ($isSafe) { continue }
        if (-not (Test-SafeToDelete $fp)) { continue }
        $candidates.Add($fp)
    }
}
$n = 0
foreach ($fp in $candidates) {
    $n++
    Write-Progress -Activity 'Scanning big data folders' -Status $fp -PercentComplete ($n * 100 / [Math]::Max(1, $candidates.Count))
    $r = [PcCleaner.Fs]::Measure($fp)
    if ($r.Bytes -lt ($MinFolderMB * 1MB)) { continue }
    $leaf = Split-Path $fp -Leaf
    $word = ($leaf.TrimStart('.') -split '[\s\-_\.]+' | Where-Object { $_.Length -ge 3 } | Select-Object -First 1)
    $owner = $null
    if ($word) { $owner = $Apps | Where-Object { "$($_.Name) $($_.Publisher)" -match [regex]::Escape($word) } | Select-Object -First 1 }
    $sel = $true
    $known = $null
    foreach ($kk in $KnownFolders.Keys) { if ($leaf -ieq $kk) { $known = $KnownFolders[$kk] } }
    $inHomeRoot = ((Split-Path $fp -Parent) -ieq $UserHome)
    if ($inHomeRoot -and -not $leaf.StartsWith('.') -and -not $known) {
        # a normal folder directly in the user folder is most likely the user's own work - never offer it for deletion
        Add-Item 'KEEP' 'Info' "Folder: $leaf" $fp $r.Bytes $r.Newest 'Looks like your own folder - never deleted here' $false $null
        continue
    }
    if (Test-InUse $fp) { $note = 'IN USE by a running program - close it first'; $sel = $false }
    elseif ($known) { $note = $known }
    elseif ($owner) { $note = "Data of installed app '$($owner.Name)' - deleting resets it" }
    elseif ($inHomeRoot) { $note = 'Data of a tool or program - look inside before deleting' }
    else { $note = 'No installed app with this name found - may be left over. Look inside before deleting' }
    Add-Item 'REVIEW' 'Folder' "Folder: $leaf" $fp $r.Bytes $r.Newest $note $sel $null
}

# --- [KEEP] information only -------------------------------------------------
foreach ($kv in $UserFolders.GetEnumerator()) {
    $fp = Get-FullPath $kv.Value
    if (-not $fp -or -not (Test-Path -LiteralPath $fp) -or -not (Test-Under $fp $SysDrive)) { continue }
    Write-Progress -Activity 'Measuring your own folders (not touched)' -Status $kv.Key
    $r = [PcCleaner.Fs]::Measure($fp)
    Add-Item 'KEEP' 'Info' "Your $($kv.Key)" $fp $r.Bytes $r.Newest 'Your own files - move big videos/photos to another drive by hand' $false $null
}
$browsers = @(
    @{ Name = 'Chrome profile';  Path = "$LocalApp\Google\Chrome\User Data";  Tip = 'Clear cache inside Chrome: Ctrl+Shift+Delete > Cached images and files' }
    @{ Name = 'Edge profile';    Path = "$LocalApp\Microsoft\Edge\User Data"; Tip = 'Clear cache inside Edge: Ctrl+Shift+Delete > Cached images and files' }
    @{ Name = 'Firefox profile'; Path = "$LocalApp\Mozilla\Firefox\Profiles"; Tip = 'Clear cache inside Firefox: Ctrl+Shift+Delete > Cache' }
)
foreach ($b in $browsers) {
    if (-not (Test-Path -LiteralPath $b.Path)) { continue }
    Write-Progress -Activity 'Measuring browser profiles (not touched)' -Status $b.Name
    $r = [PcCleaner.Fs]::Measure($b.Path)
    if ($r.Bytes -ge 100MB) { Add-Item 'KEEP' 'Info' $b.Name $b.Path $r.Bytes $r.Newest $b.Tip $false $null }
}
$sysTips = @{
    'hiberfil.sys' = 'Hibernate file. If you never use Hibernate: admin PowerShell > powercfg /h off'
    'pagefile.sys' = 'Windows memory file - leave it'
}
foreach ($f in @(Get-ChildItem -LiteralPath ($SysDrive + '\') -Force -File -ErrorAction SilentlyContinue | Where-Object { $sysTips.ContainsKey($_.Name) })) {
    Add-Item 'KEEP' 'Info' "System: $($f.Name)" $f.FullName $f.Length $null $sysTips[$f.Name] $false $null
}
Write-Progress -Activity 'Scanning' -Completed

# ---------------------------------------------------------------- report ----
$ordered = @()
$ordered += @($Items | Where-Object Group -eq 'SAFE'   | Sort-Object Bytes -Descending)
$ordered += @($Items | Where-Object Group -eq 'REVIEW' | Sort-Object Bytes -Descending)
$ordered += @($Items | Where-Object Group -eq 'KEEP'   | Sort-Object Bytes -Descending)
$id = 0; foreach ($it in $ordered) { $id++; $it.Id = $id }

function Show-Group($Group, $Title, $Color) {
    $list = @($ordered | Where-Object Group -eq $Group)
    Write-Host ''
    Write-Host ('  ' + ('=' * 78)) -ForegroundColor $Color
    Write-Host "  $Title" -ForegroundColor $Color
    Write-Host ('  ' + ('=' * 78)) -ForegroundColor $Color
    if ($list.Count -eq 0) { Write-Host '   (nothing found)' -ForegroundColor DarkGray; return }
    Write-Host ('  {0,4}  {1,9}  {2,-22}  {3}' -f '#', 'SIZE', 'LAST CHANGED', 'NAME') -ForegroundColor DarkGray
    foreach ($it in $list) {
        $num = '{0,4}' -f $it.Id
        if (-not $it.Selectable) { $num = '{0,4}' -f '-' }
        $line = '  {0}  {1,9}  {2,-22}  {3}' -f $num, (Format-Size $it.Bytes), (Format-Age $it.LastChanged), $it.Name
        Write-Host $line -ForegroundColor White
        Write-Host ('{0,40}{1}' -f '', $it.Note) -ForegroundColor DarkGray
        Write-Host ('{0,40}{1}' -f '', $it.Path) -ForegroundColor DarkGray
    }
    $sum = ($list | Measure-Object Bytes -Sum).Sum
    Write-Host ('  {0}' -f ("Total: " + (Format-Size $sum))) -ForegroundColor $Color
}

Write-Host ''
Write-Host ('  Drive {0}  free: {1} of {2}' -f $SysDrive, (Format-Size $FreeBefore), (Format-Size $TotalBytes)) -ForegroundColor Cyan
Show-Group 'SAFE'   '[SAFE] Caches that rebuild themselves - OK to clean'                      Green
Show-Group 'REVIEW' '[REVIEW] Big apps and data folders - clean only if you do not need them' Yellow
Show-Group 'KEEP'   '[KEEP] Your files and system - shown for info, never deleted here'       DarkCyan

Write-Host ''
Write-Host '  More free space, the Windows way (not done by this tool):' -ForegroundColor Gray
Write-Host '   - Settings > System > Storage > Temporary files  (Windows Update cleanup)' -ForegroundColor Gray
Write-Host '   - Settings > System > Storage > Storage Sense    (auto clean every month)' -ForegroundColor Gray

# JSON report (for a dashboard later)
$jsonFile = Join-Path $ReportDir "scan-$Stamp.json"
[pscustomobject]@{
    Version = $Version; Time = (Get-Date).ToString('s'); Drive = $SysDrive; FreeBytes = $FreeBefore; TotalBytes = $TotalBytes
    Items = @($ordered | ForEach-Object { [pscustomobject]@{
        Id = $_.Id; Group = $_.Group; Kind = $_.Kind; Name = $_.Name; Path = $_.Path; Bytes = $_.Bytes
        LastChanged = $(if ($_.LastChanged -and $_.LastChanged -ne [datetime]::MinValue) { $_.LastChanged.ToString('s') } else { $null })
        Note = $_.Note; Selectable = $_.Selectable } })
} | ConvertTo-Json -Depth 4 | Set-Content -Path $jsonFile -Encoding UTF8
foreach ($it in $ordered) { Write-Log ('SCAN  #{0} [{1}] {2} | {3} | {4}' -f $it.Id, $it.Group, $it.Name, (Format-Size $it.Bytes), $it.Path) }

if ($ScanOnly) {
    Write-Host ''
    Write-Host "  Scan only - nothing was deleted. Report: $jsonFile" -ForegroundColor Cyan
    Write-Log 'ScanOnly - end.'
    return
}

# ------------------------------------------------------------- choose ----
Write-Host ''
Write-Host '  Which items do you want to clean?' -ForegroundColor Cyan
Write-Host '   Type numbers like  1,3,5-7   or  safe  (= all green caches + Recycle Bin)' -ForegroundColor Gray
Write-Host '   Press Enter alone to exit without changing anything.' -ForegroundColor Gray
$answer = Read-Host '  Your choice'
if (-not $answer -or -not $answer.Trim()) { Write-Host '  Nothing changed. Bye!' -ForegroundColor Green; Write-Log 'User exited without choosing.'; return }

$ids = New-Object System.Collections.Generic.List[int]
foreach ($part in ($answer -split '[,\s]+')) {
    $p = $part.Trim(); if (-not $p) { continue }
    if ($p -ieq 'safe') { $ordered | Where-Object { $_.Group -eq 'SAFE' -and $_.Kind -in 'Cache', 'RecycleBin' -and $_.Selectable } | ForEach-Object { $ids.Add($_.Id) }; continue }
    if ($p -match '^(\d+)-(\d+)$') { for ($x = [int]$Matches[1]; $x -le [int]$Matches[2]; $x++) { $ids.Add($x) }; continue }
    if ($p -match '^\d+$') { $ids.Add([int]$p); continue }
    Write-Host "   Ignored '$p' (not a number)" -ForegroundColor Yellow
}
$chosen = @()
foreach ($x in ($ids | Sort-Object -Unique)) {
    $it = $ordered | Where-Object Id -eq $x
    if (-not $it) { Write-Host "   #$x does not exist - ignored" -ForegroundColor Yellow; continue }
    if (-not $it.Selectable) { Write-Host "   #$x '$($it.Name)' cannot be cleaned here - ignored" -ForegroundColor Yellow; continue }
    $chosen += $it
}
if ($chosen.Count -eq 0) { Write-Host '  Nothing selected. Nothing changed.' -ForegroundColor Green; Write-Log 'Nothing valid selected.'; return }

# ------------------------------------------------------------ preview ----
Write-Host ''
Write-Host '  PREVIEW - this is what will happen:' -ForegroundColor Cyan
foreach ($it in $chosen) {
    switch ($it.Kind) {
        'Cache'      { $what = 'delete the cache files inside (files in use are skipped)' }
        'RecycleBin' { $what = 'empty the Recycle Bin' }
        'Files'      { $what = "delete $($it.Extra.Files.Count) setup files" }
        'Uninstall'  { $what = "open the app's own uninstaller (you confirm there too)" }
        'Folder'     { $what = 'delete this folder PERMANENTLY (not to Recycle Bin)' }
    }
    Write-Host ('   #{0,-3} {1,9}  {2}' -f $it.Id, (Format-Size $it.Bytes), $it.Name) -ForegroundColor White
    Write-Host ('         -> {0}' -f $what) -ForegroundColor DarkGray
}
$planned = ($chosen | Measure-Object Bytes -Sum).Sum
Write-Host ('   Up to {0} can be freed.' -f (Format-Size $planned)) -ForegroundColor Cyan

if ($DryRun) {
    Write-Host ''
    Write-Host '  DRY RUN - nothing was deleted. Run without -DryRun to really clean.' -ForegroundColor Green
    foreach ($it in $chosen) { Write-Log "DRYRUN would clean #$($it.Id) $($it.Name) | $(Format-Size $it.Bytes) | $($it.Path)" }
    return
}

Write-Host ''
Write-Host '  Deleted files do NOT go to the Recycle Bin. Close the apps listed above first.' -ForegroundColor Yellow
$ok = Read-Host '  Type YES to continue (anything else cancels)'
if ($ok -ne 'YES' -and $ok -ne 'yes') { Write-Host '  Cancelled. Nothing changed.' -ForegroundColor Green; Write-Log 'User cancelled at confirm.'; return }
Write-Log "User confirmed: $(($chosen | ForEach-Object { '#' + $_.Id }) -join ', ')"

# --------------------------------------------------------------- clean ----
foreach ($it in $chosen) {
    Write-Host ''
    Write-Host "  >> #$($it.Id) $($it.Name)" -ForegroundColor Cyan
    switch ($it.Kind) {
        'Cache' {
            $cut = Get-Date
            if ($it.Extra.OlderDays -gt 0) { $cut = (Get-Date).AddDays(-$it.Extra.OlderDays) }
            foreach ($p in $it.Extra.Paths) {
                if (-not (Test-SafeToDelete $p -AllowRoot)) { Write-Host "     Skipped (protected): $p" -ForegroundColor Yellow; continue }
                $r = [PcCleaner.Fs]::DeleteTree($p, $false, $cut)
                Write-Host ('     Freed {0}, {1} files deleted, {2} in use (skipped)' -f (Format-Size $r.FreedBytes), $r.DeletedFiles, $r.SkippedFiles) -ForegroundColor Green
                Write-Log ('CLEAN cache {0} | freed {1} | deleted {2} | skipped {3}' -f $p, (Format-Size $r.FreedBytes), $r.DeletedFiles, $r.SkippedFiles)
                foreach ($s in $r.Skipped) { Write-Log "      in use: $s" }
            }
        }
        'RecycleBin' {
            try {
                Clear-RecycleBin -DriveLetter $SysDrive.TrimEnd(':') -Force -ErrorAction Stop
                Write-Host '     Recycle Bin emptied.' -ForegroundColor Green
                Write-Log "CLEAN recycle bin | about $(Format-Size $it.Bytes)"
            } catch { Write-Host "     Could not empty Recycle Bin: $($_.Exception.Message)" -ForegroundColor Yellow; Write-Log "FAIL recycle bin: $($_.Exception.Message)" }
        }
        'Files' {
            foreach ($f in $it.Extra.Files) {
                if ((Split-Path $f -Parent) -ine $Downloads) { continue }
                try { $len = [PcCleaner.Fs]::DeleteFile($f); Write-Log "DELETE file $f | $(Format-Size $len)" }
                catch { Write-Host "     In use, skipped: $f" -ForegroundColor Yellow; Write-Log "SKIP file in use $f" }
            }
            Write-Host '     Setup files deleted.' -ForegroundColor Green
        }
        'Uninstall' {
            $a = $it.Extra
            $yn = Read-Host "     Open the uninstaller for '$($a.Name)' now? (y/n)"
            if ($yn -ne 'y' -and $yn -ne 'Y') { Write-Host '     Skipped.' -ForegroundColor DarkGray; Write-Log "SKIP uninstall $($a.Name) (user said no)"; continue }
            Write-Log "UNINSTALL start $($a.Name) | $($a.UninstallString)"
            try {
                $us = $a.UninstallString
                if ($us -match 'msiexec' -and $us -match '(\{[0-9A-Fa-f\-]{36}\})') {
                    Start-Process -FilePath 'msiexec.exe' -ArgumentList "/x $($Matches[1])" -Wait
                } else {
                    Start-Process -FilePath 'cmd.exe' -ArgumentList "/c `"$us`"" -Wait -WindowStyle Hidden
                }
            } catch { Write-Host "     Could not start the uninstaller: $($_.Exception.Message)" -ForegroundColor Yellow; Write-Log "FAIL uninstall start $($a.Name): $($_.Exception.Message)"; continue }
            Read-Host '     When the uninstaller window is finished, press Enter here' | Out-Null
            if (Test-Path -LiteralPath $a.KeyPath) {
                Write-Host '     The app still looks installed (maybe cancelled). Nothing else done.' -ForegroundColor Yellow
                Write-Log "UNINSTALL not finished $($a.Name)"
                continue
            }
            Write-Host '     Uninstalled.' -ForegroundColor Green
            Write-Log "UNINSTALL done $($a.Name)"
            if ($a.Location -and (Test-Path -LiteralPath $a.Location)) {
                if (Test-SafeToDelete $a.Location) {
                    $r = [PcCleaner.Fs]::Measure($a.Location)
                    $yn = Read-Host ("     Leftover folder {0} ({1}). Delete it too? (y/n)" -f $a.Location, (Format-Size $r.Bytes))
                    if ($yn -eq 'y' -or $yn -eq 'Y') {
                        $d = [PcCleaner.Fs]::DeleteTree($a.Location, $true, (Get-Date).AddDays(1))
                        Write-Host ('     Leftover removed: {0}' -f (Format-Size $d.FreedBytes)) -ForegroundColor Green
                        Write-Log ('DELETE leftover {0} | freed {1} | skipped {2}' -f $a.Location, (Format-Size $d.FreedBytes), $d.SkippedFiles)
                    }
                } else {
                    Write-Host "     Leftover folder $($a.Location) is in a protected place - not touched." -ForegroundColor DarkGray
                }
            }
            Write-Host '     Tip: run PC Cleaner again to see this app''s leftover data folders.' -ForegroundColor DarkGray
        }
        'Folder' {
            if (-not (Test-SafeToDelete $it.Path)) { Write-Host '     Skipped (protected place).' -ForegroundColor Yellow; Write-Log "SKIP protected $($it.Path)"; continue }
            if (Test-InUse $it.Path) { Write-Host '     Skipped - a program from this folder is running.' -ForegroundColor Yellow; Write-Log "SKIP in use $($it.Path)"; continue }
            $r = [PcCleaner.Fs]::DeleteTree($it.Path, $true, (Get-Date).AddDays(1))
            Write-Host ('     Freed {0}, {1} files deleted, {2} in use (skipped)' -f (Format-Size $r.FreedBytes), $r.DeletedFiles, $r.SkippedFiles) -ForegroundColor Green
            if ($r.SkippedFiles -gt 0) { Write-Host '     Some files were in use - restart the PC and run again to finish.' -ForegroundColor DarkGray }
            Write-Log ('DELETE folder {0} | freed {1} | deleted {2} | skipped {3}' -f $it.Path, (Format-Size $r.FreedBytes), $r.DeletedFiles, $r.SkippedFiles)
            foreach ($s in $r.Skipped) { Write-Log "      in use: $s" }
        }
    }
}

# ------------------------------------------------------------- result ----
$FreeAfter = Get-FreeBytes
$gained = $FreeAfter - $FreeBefore
Write-Host ''
Write-Host ('  ' + ('=' * 78)) -ForegroundColor Green
Write-Host ('  DONE.  Free space on {0}: {1}  ->  {2}   (+{3})' -f $SysDrive, (Format-Size $FreeBefore), (Format-Size $FreeAfter), (Format-Size ([Math]::Max(0, $gained)))) -ForegroundColor Green
Write-Host ('  Log of everything done: {0}' -f $LogFile) -ForegroundColor Gray
Write-Host ('  ' + ('=' * 78)) -ForegroundColor Green
Write-Log ('END. Free before {0}, after {1}, gained {2}' -f (Format-Size $FreeBefore), (Format-Size $FreeAfter), (Format-Size $gained))
