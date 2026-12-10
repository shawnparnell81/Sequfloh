<#
TORQ'D X: Drive sync
Author: Shawn Parnell

Copies new and changed files from the X: drive into TORQ'D, one way only.
Nothing in TORQ'D is ever deleted, renamed or renumbered by this program.

  -DryRun   Lists what would be sent and changes nothing. Run this first.
  -Watch    Keeps running while you're logged on: sends a saved file about a minute
            after it's saved, and does a full catch-up scan at start, after the
            laptop wakes up, and every 10 minutes. This is what the scheduled task runs.
            The scan copies new files first. Files that are the same size as the app
            copy are compared after that, so the compare cannot hold the copy back.
  (none)    One full scan, then stops.

Left out, here and again on the server: pictures, CAD files, backup and batch files,
packed archives, videos, and program files (including the Probe program's support
files). The CTW Automation folder, the Suspension Calculator folder, and the 3D Scans
drawing folder are left out. A new folder is created only when a file this sync copies
is in that folder or in a folder under it. A folder already in TORQ'D is left as it is.
Drawings: only a new PDF that is not already in the app.
A changed drawing is left for a person. OLD drawing copies are left out. Two PDFs
whose names differ only by invisible characters after .pdf count as one copy, and
the file is not renamed. LST-EQP-001 is not updated from the X: drive.
#>
[CmdletBinding()]
param(
    [switch]$DryRun,
    [switch]$Watch,
    [string]$ConfigPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $ConfigPath) { $ConfigPath = Join-Path $Here 'config.txt' }
$DataDir = Join-Path $env:LOCALAPPDATA 'TORQD X Drive Sync'
if (-not (Test-Path -LiteralPath $DataDir)) { New-Item -ItemType Directory -Path $DataDir | Out-Null }
$StateFile = Join-Path $DataDir 'state.tsv'
$LogFile = Join-Path $DataDir 'sync.log'
$DryRunDone = Join-Path $DataDir 'dry-run-done.txt'
$BatchSize = 200
$Sep = [string][IO.Path]::DirectorySeparatorChar

# ---------------------------------------------------------------- log

function Write-Log([string]$Text) {
    $line = '{0}  {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Text
    try {
        if ((Test-Path -LiteralPath $LogFile) -and (Get-Item -LiteralPath $LogFile).Length -gt 5MB) {
            Move-Item -LiteralPath $LogFile -Destination (Join-Path $DataDir 'sync.old.log') -Force
        }
        Add-Content -LiteralPath $LogFile -Value $line -Encoding UTF8
    } catch { }
    if (-not $Watch) { Write-Host $Text }
}

# ---------------------------------------------------------------- config

function Read-Config([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { throw "The config file wasn't found: $Path" }
    $cfg = @{ ServerUrl = ''; SyncKey = ''; FilesFolder = @(); IncludeFolders = @(); DrawingsFolder = @(); ScanEveryMinutes = 10; WaitSeconds = 30 }
    foreach ($raw in Get-Content -LiteralPath $Path -Encoding UTF8) {
        $line = $raw.Trim()
        if ($line -eq '' -or $line.StartsWith('#')) { continue }
        $i = $line.IndexOf('=')
        if ($i -lt 1) { continue }
        $name = $line.Substring(0, $i).Trim()
        $value = $line.Substring($i + 1).Trim().Trim('"')
        switch ($name) {
            'ServerUrl'        { $cfg.ServerUrl = $value.TrimEnd('/') }
            'SyncKey'          { $cfg.SyncKey = $value }
            'FilesFolder'      { if ($value) { $cfg.FilesFolder += $value.TrimEnd('\', '/') } }
            'IncludeFolders'   { if ($value) { $cfg.IncludeFolders += $value.Trim().TrimEnd('\', '/') } }
            'DrawingsFolder'   { if ($value) { $cfg.DrawingsFolder += $value.TrimEnd('\', '/') } }
            'ScanEveryMinutes' { $n = 0; if ([int]::TryParse($value, [ref]$n) -and $n -ge 1) { $cfg.ScanEveryMinutes = $n } }
            'WaitSeconds'      { $n = 0; if ([int]::TryParse($value, [ref]$n) -and $n -ge 5) { $cfg.WaitSeconds = $n } }
        }
    }
    if (-not $cfg.ServerUrl) { throw 'ServerUrl is empty in config.txt.' }
    if (-not $cfg.SyncKey -or $cfg.SyncKey -like '*paste*') { throw 'SyncKey is empty in config.txt. Make a key in TORQ''D under Admin > X: Drive sync and paste it in.' }
    if ($cfg.FilesFolder.Count -eq 0 -and $cfg.DrawingsFolder.Count -eq 0) { throw 'Add at least one FilesFolder (or DrawingsFolder) line to config.txt.' }
    return $cfg
}

# ---------------------------------------------------------------- server

Add-Type -AssemblyName System.Net.Http
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

function New-Client($cfg) {
    $c = New-Object System.Net.Http.HttpClient
    $c.Timeout = [TimeSpan]::FromMinutes(30)
    $c.DefaultRequestHeaders.Add('X-Torqd', '1')
    $c.DefaultRequestHeaders.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $cfg.SyncKey)
    return $c
}

class StopSync : System.Exception { StopSync([string]$m) : base($m) { } }

# Sends a request, trying again after a short wait when the network or the server hiccups.
function Invoke-Server([scriptblock]$MakeRequest) {
    $waits = @(5, 20, 60)
    for ($try = 0; ; $try++) {
        $err = $null
        try {
            $res = & $MakeRequest
            $body = $res.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            $code = [int]$res.StatusCode
            if ($code -ge 200 -and $code -lt 300) { if ($body) { return ($body | ConvertFrom-Json) } else { return $null } }
            $msg = $body
            try { $msg = ($body | ConvertFrom-Json).error } catch { }
            if ($code -eq 401 -or $code -eq 403) { throw [StopSync]::new("TORQ'D refused the sync: $msg") }
            if ($code -eq 409) { return [pscustomobject]@{ outcome = 'locked'; message = $msg; id = $null } }   # a locked record: left alone
            if ($code -ne 429 -and $code -lt 500) { throw "TORQ'D answered $code`: $msg" }
            $err = "TORQ'D answered $code"
        } catch [StopSync] { throw }
        catch {
            if ($_.Exception.Message -like "TORQ'D answered*") { throw }
            $err = $_.Exception.Message
            if ($_.Exception.InnerException) { $err = $_.Exception.InnerException.Message }
        }
        if ($try -ge $waits.Count) { throw "Couldn't reach TORQ'D: $err" }
        Start-Sleep -Seconds $waits[$try]
    }
}

function Send-Json($client, [string]$url, $payload) {
    $json = $payload | ConvertTo-Json -Depth 6 -Compress
    Invoke-Server { $client.PostAsync($url, (New-Object System.Net.Http.StringContent($json, [Text.Encoding]::UTF8, 'application/json'))).GetAwaiter().GetResult() }
}

# ---------------------------------------------------------------- files

$TempNames = '^(~\$|\.~lock)|^(thumbs\.db|desktop\.ini|\.ds_store)$|\.(tmp|crdownload|partial)$'
$SkipDirs = '^(\$recycle\.bin|system volume information)$'
# The server refuses these same names, so an older copy of this script cannot upload them either.
$PictureExt = @('.jpg', '.jpeg', '.png', '.bmp', '.tif', '.tiff', '.gif', '.webp')
$CadExt = @('.dwg', '.dxf', '.dwl', '.dwl2', '.step', '.stp', '.iges', '.igs', '.stl', '.obj', '.ply', '.ipt', '.iam', '.idw', '.sldprt', '.sldasm', '.slddrw', '.3dm', '.sat', '.prt', '.asm', '.catpart', '.catproduct')
$ArchiveExt = @('.zip', '.rar', '.7z', '.tar', '.gz', '.tgz', '.bz2', '.xz', '.cab', '.iso')
$VideoExt = @('.mp4', '.mov', '.avi', '.wmv', '.mkv', '.m4v', '.mpeg', '.mpg', '.webm', '.flv', '.3gp')
$BackupExt = @('.bak', '.bat', '.cmd', '.wbk', '.xlk', '.orig', '.backup', '.bkp', '.old')
$ProgramExt = @('.dll', '.exe', '.lib', '.sys', '.application', '.manifest', '.config', '.ini', '.cat', '.inf')
$ExcludedDirNames = @{ '3d scans' = $true; 'ctw automation' = $true; 'suspension calculator' = $true }
$Zw = [char]0x200C

function Test-TempName([string]$Name) { return $Name.ToLowerInvariant() -match $TempNames }

function Get-NameWithoutZw([string]$Name) {
    while ($Name.Length -gt 0 -and $Name[$Name.Length - 1] -eq $Zw) { $Name = $Name.Substring(0, $Name.Length - 1) }
    return $Name
}

function Get-PlainExtension([string]$Name) {
    $n = Get-NameWithoutZw $Name
    $i = $n.LastIndexOf('.')
    if ($i -lt 0 -or $i -eq $n.Length - 1) { return '' }
    return $n.Substring($i).ToLowerInvariant()
}

function Test-ExcludedDirName([string]$Name) { return $ExcludedDirNames.ContainsKey($Name.ToLowerInvariant()) }

function Test-OldDrawingCopy([string]$Name) {
    $stem = [IO.Path]::GetFileNameWithoutExtension((Get-NameWithoutZw $Name))
    return $stem -match '(^|[\s_\-])old(\s+\d+)?\s*$'
}

function Test-ProbeProgramFile([string]$Rel, [string]$Name, [string]$Ext) {
    $top = ($Rel -split '/')[0]
    if ($top.ToLowerInvariant() -ne 'probe') { return $false }
    if ($Ext -in @('.xml', '.json', '.lic', '.licence', '.license')) { return $true }
    return (Get-NameWithoutZw $Name) -match '^(?i)licen[cs]e(\.|$)'
}

# True when this file is one of the kinds the sync leaves out. The file is not renamed.
function Test-LeaveOut([string]$Target, [string]$Rel, [string]$Name) {
    foreach ($part in $Rel.Split('/')) { if ($part -and (Test-ExcludedDirName $part)) { return $true } }
    $plain = Get-NameWithoutZw $Name
    if ($plain.StartsWith('LST-EQP-001', [StringComparison]::OrdinalIgnoreCase)) { return $true }
    $ext = Get-PlainExtension $Name
    if ($PictureExt -contains $ext -or $CadExt -contains $ext -or $ArchiveExt -contains $ext -or $VideoExt -contains $ext -or $BackupExt -contains $ext -or $ProgramExt -contains $ext) { return $true }
    if (Test-ProbeProgramFile $Rel $Name $ext) { return $true }
    if ($Target -eq 'drawings') {
        if ($ext -ne '.pdf') { return $true }
        if (Test-OldDrawingCopy $Name) { return $true }
    }
    return $false
}

function Test-RootExcluded($root) {
    if ($root.Prefix) {
        foreach ($part in ($root.Prefix -split '[\\/]')) { if ($part -and (Test-ExcludedDirName $part)) { return $true } }
    }
    $leaf = Split-Path -Leaf $root.Path
    return ($leaf -and (Test-ExcludedDirName $leaf))
}

function Get-RelFromRoot($root, [string]$Dir) {
    $dirTrim = $Dir.TrimEnd('\', '/')
    $rootTrim = $root.Path.TrimEnd('\', '/')
    if ($dirTrim.Equals($rootTrim, [StringComparison]::OrdinalIgnoreCase)) { return [string]$root.Prefix }
    if (-not $Dir.StartsWith($root.Path, [StringComparison]::OrdinalIgnoreCase)) { return $null }
    $rel = $Dir.Substring($root.Path.Length).TrimStart('\', '/').Replace('\', '/')
    if ($root.Prefix) { $rel = if ($rel) { $root.Prefix + '/' + $rel } else { $root.Prefix } }
    return $rel
}

function Test-DirUnderExcluded($root, [string]$Dir) {
    if (Test-RootExcluded $root) { return $true }
    $rel = Get-RelFromRoot $root $Dir
    if (-not $rel) { return $false }
    foreach ($part in $rel.Split('/')) { if ($part -and (Test-ExcludedDirName $part)) { return $true } }
    return $false
}

# True when another file in the same folder is the same name with fewer invisible characters after it.
# That other file is the one kept. This file is not renamed.
function Test-ZwExtraCopy([string]$Full) {
    $name = [IO.Path]::GetFileName($Full)
    $extra = 0
    $clean = $name
    while ($clean.Length -gt 0 -and $clean[$clean.Length - 1] -eq $Zw) { $extra++; $clean = $clean.Substring(0, $clean.Length - 1) }
    if ($extra -eq 0) { return $false }
    $dir = [IO.Path]::GetDirectoryName($Full)
    if (-not $dir) { return $false }
    foreach ($other in [IO.Directory]::EnumerateFiles($dir)) {
        $on = [IO.Path]::GetFileName($other)
        if ($on.Equals($name, [StringComparison]::Ordinal)) { continue }
        $oc = $on
        $oe = 0
        while ($oc.Length -gt 0 -and $oc[$oc.Length - 1] -eq $Zw) { $oe++; $oc = $oc.Substring(0, $oc.Length - 1) }
        if ($oc.Equals($clean, [StringComparison]::OrdinalIgnoreCase) -and $oe -lt $extra) { return $true }
    }
    return $false
}

# A new folder is sent only when a file this sync copies is inside it or under it.
function Select-FoldersToSend($folders, $files) {
    $keep = New-Object System.Collections.Generic.List[object]
    $withFile = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    if ($null -ne $files) {
        foreach ($f in $files) {
            if ($null -eq $f -or $f.IsFolder) { continue }
            $rel = [string]$f.Rel
            $target = [string]$f.Target
            while ($rel.Contains('/')) {
                $rel = $rel.Substring(0, $rel.LastIndexOf('/'))
                [void]$withFile.Add($target + '|' + $rel)
            }
        }
    }
    if ($null -eq $folders) { return $keep }
    foreach ($folder in $folders) {
        if ($null -eq $folder) { continue }
        if ($withFile.Contains([string]$folder.Target + '|' + [string]$folder.Rel)) { $keep.Add($folder) }
    }
    return $keep
}

function Get-Roots($cfg) {
    $roots = @()
    foreach ($p in $cfg.FilesFolder) {
        if ($cfg.IncludeFolders.Count -eq 0) {
            $roots += [pscustomobject]@{ Path = $p; Prefix = ''; Target = 'files' }
            continue
        }
        foreach ($name in $cfg.IncludeFolders) {
            $roots += [pscustomobject]@{ Path = (Join-Path $p $name); Prefix = $name.Replace('\', '/').Trim('/'); Target = 'files' }
        }
    }
    foreach ($p in $cfg.DrawingsFolder) { $roots += [pscustomobject]@{ Path = $p; Prefix = ''; Target = 'drawings' } }
    return $roots
}

function Get-RootFor($roots, [string]$FullPath) {
    # the deepest root wins, so a drawings folder inside the files folder goes to Drawings
    $best = $null
    foreach ($r in $roots) {
        if ($FullPath.StartsWith($r.Path + $Sep, [StringComparison]::OrdinalIgnoreCase) -and ($null -eq $best -or $r.Path.Length -gt $best.Path.Length)) { $best = $r }
    }
    return $best
}

function New-Entry($root, [IO.FileInfo]$fi) {
    if (Test-RootExcluded $root) { return $null }
    $rel = $fi.FullName.Substring($root.Path.Length).TrimStart('\', '/').Replace('\', '/')
    if ($root.Prefix) { $rel = if ($rel) { $root.Prefix + '/' + $rel } else { $root.Prefix } }
    if (Test-LeaveOut $root.Target $rel $fi.Name) { return $null }
    if (Test-ZwExtraCopy $fi.FullName) { return $null }
    $mod = $fi.LastWriteTimeUtc
    $mod = [DateTime]::new($mod.Ticks - ($mod.Ticks % [TimeSpan]::TicksPerSecond), [DateTimeKind]::Utc)
    [pscustomobject]@{ Target = $root.Target; Rel = $rel; Full = $fi.FullName; Size = $fi.Length; Modified = $mod; Key = ($root.Target + '|' + $rel.ToLowerInvariant()); IsFolder = $false }
}

# A folder entry. The drawings root itself is not a folder in the app; every folder under it is. File roots use their IncludeFolders name.
function New-FolderEntry($root, [string]$Dir) {
    if (Test-RootExcluded $root) { return $null }
    $leaf = Split-Path -Leaf $Dir
    if (Test-TempName $leaf) { return $null }
    $dirTrim = $Dir.TrimEnd('\', '/')
    $rootTrim = $root.Path.TrimEnd('\', '/')
    $isRoot = ($dirTrim.Equals($rootTrim, [StringComparison]::OrdinalIgnoreCase))
    if ($isRoot) {
        if (-not $root.Prefix) { return $null }
        $rel = $root.Prefix
    } else {
        if (-not $Dir.StartsWith($root.Path, [StringComparison]::OrdinalIgnoreCase)) { return $null }
        $rel = $Dir.Substring($root.Path.Length).TrimStart('\', '/').Replace('\', '/')
        if ($root.Prefix) { $rel = $root.Prefix + '/' + $rel }
    }
    if (-not $rel) { return $null }
    foreach ($part in $rel.Split('/')) {
        if (Test-TempName $part) { return $null }
        if (Test-ExcludedDirName $part) { return $null }
    }
    $di = New-Object IO.DirectoryInfo $Dir
    $mod = $di.LastWriteTimeUtc
    $mod = [DateTime]::new($mod.Ticks - ($mod.Ticks % [TimeSpan]::TicksPerSecond), [DateTimeKind]::Utc)
    [pscustomobject]@{ Target = $root.Target; Rel = $rel; Full = $di.FullName; Size = [long]0; Modified = $mod; Key = ($root.Target + '|folder|' + $rel.ToLowerInvariant()); IsFolder = $true }
}

# Walks one root folder. A folder that can't be read is noted and skipped; the rest of the walk carries on.
function Get-Entries($root, $allRoots, $problems, [string]$Start) {
    $list = New-Object System.Collections.Generic.List[object]
    if (Test-RootExcluded $root) { return $list }
    $nested = @($allRoots | Where-Object { $_.Path -ne $root.Path -and $_.Path.StartsWith($root.Path + $Sep, [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { $_.Path })
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push($(if ($Start) { $Start } else { $root.Path }))
    while ($stack.Count -gt 0) {
        $dir = $stack.Pop()
        try {
            if (Test-DirUnderExcluded $root $dir) { continue }
            $folderEntry = New-FolderEntry $root $dir
            if ($null -ne $folderEntry) { $list.Add($folderEntry) }
            $di = New-Object IO.DirectoryInfo $dir
            foreach ($sub in $di.EnumerateDirectories()) {
                if ($sub.Name.ToLowerInvariant() -match $SkipDirs) { continue }
                if (Test-ExcludedDirName $sub.Name) { continue }
                if (($sub.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { continue }
                if ($nested -contains $sub.FullName) { continue }
                $stack.Push($sub.FullName)
            }
            foreach ($fi in $di.EnumerateFiles()) {
                if (Test-TempName $fi.Name) { continue }
                if (($fi.Attributes -band [IO.FileAttributes]::Hidden) -ne 0 -and ($fi.Attributes -band [IO.FileAttributes]::System) -ne 0) { continue }
                $entry = New-Entry $root $fi
                if ($null -ne $entry) { $list.Add($entry) }
            }
        } catch {
            $problems.Add([pscustomobject]@{ path = $dir; message = "Couldn't read this folder: $($_.Exception.Message)" })
        }
    }
    return $list
}

# Opens the file so nobody can write to it while it's read. Fails while someone still has it open for editing or is still saving it.
function Open-Quiet([string]$Path) { return [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read) }

function Get-Sha([string]$Path) {
    $fs = Open-Quiet $Path
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { return ([BitConverter]::ToString($sha.ComputeHash($fs)) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
    } finally { $fs.Dispose() }
}

# ---------------------------------------------------------------- state

function Read-State {
    $s = @{}
    if (Test-Path -LiteralPath $StateFile) {
        foreach ($line in [IO.File]::ReadLines($StateFile, [Text.Encoding]::UTF8)) {
            $p = $line.Split("`t")
            if ($p.Count -ge 5) { $s[$p[0]] = [pscustomobject]@{ Size = [long]$p[1]; Ticks = [long]$p[2]; Outcome = $p[3]; Rel = $p[4] } }
        }
    }
    return $s
}

function Save-State($state) {
    $tmp = $StateFile + '.new'
    $w = New-Object IO.StreamWriter($tmp, $false, (New-Object Text.UTF8Encoding($false)))
    try { foreach ($k in $state.Keys) { $v = $state[$k]; $w.WriteLine(('{0}{5}{1}{5}{2}{5}{3}{5}{4}' -f $k, $v.Size, $v.Ticks, $v.Outcome, $v.Rel, "`t")) } } finally { $w.Dispose() }
    Move-Item -LiteralPath $tmp -Destination $StateFile -Force
}

function Set-State($state, $e, [string]$Outcome) {
    $state[$e.Key] = [pscustomobject]@{ Size = $e.Size; Ticks = $e.Modified.Ticks; Outcome = $Outcome; Rel = $e.Rel }
}

function Test-Changed($state, $e) {
    $old = $state[$e.Key]
    if ($null -eq $old) { return $true }
    if ($old.Outcome -eq 'error') { return $true }   # try again
    return ($old.Size -ne $e.Size -or $old.Ticks -ne $e.Modified.Ticks)
}

# ---------------------------------------------------------------- one pass

function Invoke-Pass($cfg, $client, $state, $entries, [string]$Kind, [int]$Scanned, $problems, $dryList) {
    $runId = [guid]::NewGuid().ToString()
    $counts = @{ added = 0; updated = 0; unchanged = 0; skipped = 0; busy = 0; error = 0; new = 0; update = 0; wouldcheck = 0 }
    $skipLogged = @{}
    $queue = New-Object System.Collections.Generic.List[object]
    foreach ($e in $entries) { $queue.Add($e) }
    $total = $entries.Count
    $settled = 0
    $handled = 0
    $hashes = @{}
    $defer = New-Object System.Collections.Generic.List[object]
    # Pass 1. Decide every file and copy the new and changed ones. A file that is the same size as the
    # app copy is set aside here: reading it from the X: drive can take a long time, and doing that
    # before the copy is what left the log sitting on "Checked 13" while nothing new was added.
    for ($i = 0; $i -lt $queue.Count; $i += $BatchSize) {
        $batch = $queue.GetRange($i, [Math]::Min($BatchSize, $queue.Count - $i))
        $items = @($batch | ForEach-Object { @{ target = $_.Target; path = $_.Rel; size = $_.Size; modified = $_.Modified.ToString('o') } })
        $res = Send-Json $client "$($cfg.ServerUrl)/api/xdrive/check" @{ runId = $runId; kind = $Kind; computer = $env:COMPUTERNAME; dryRun = [bool]$DryRun; items = $items }
        for ($j = 0; $j -lt $batch.Count; $j++) {
            $e = $batch[$j]; $r = $res.results[$j]
            $handled++
            switch ($r.action) {
                { $_ -eq 'would-check' -or ($_ -eq 'need-hash' -and $DryRun) } {
                    $counts.wouldcheck++
                    $settled++
                    if ($null -ne $dryList) { $dryList.Add([pscustomobject]@{ Target = $e.Target; Path = $e.Rel; Action = 'would-check'; Note = 'Same size as the app copy. The dry run does not compare the contents; the real sync does.' }) }
                    break
                }
                'need-hash' {
                    $defer.Add($e)
                    break
                }
                { $_ -in 'new', 'update' } {
                    $settled++
                    if ($DryRun) { $counts[$r.action]++; $dryList.Add([pscustomobject]@{ Target = $e.Target; Path = $e.Rel; Action = $r.action; Note = [string]$r.message }); break }
                    $out = Send-File $cfg $client $e $runId $Kind
                    if ($out -eq 'busy') { $counts.busy++ } else { Set-State $state $e $out; if ($counts.ContainsKey($out)) { $counts[$out]++ } else { $counts.skipped++ } }
                    break
                }
                default {
                    $settled++
                    if ($DryRun) {
                        if ($r.action -ne 'unchanged') { $dryList.Add([pscustomobject]@{ Target = $e.Target; Path = $e.Rel; Action = $r.action; Note = $r.message }) }
                        if ($r.action -eq 'unchanged') { $counts.unchanged++ } elseif ($r.action -eq 'error') { $counts.error++ } else { $counts.skipped++ }
                    } else {
                        Set-State $state $e $r.action
                        if ($r.action -in 'conflict', 'locked', 'review', 'error') { Write-Log ("{0}: {1} - {2}" -f $r.action, $e.Rel, $r.message) }
                        elseif ($r.action -eq 'skipped' -and $r.message) {
                            $mk = [string]$r.message
                            if (-not $skipLogged.ContainsKey($mk)) { $skipLogged[$mk] = $true; Write-Log ("skipped: {0} - {1}" -f $e.Rel, $r.message) }
                        }
                        if ($r.action -eq 'unchanged') { $counts.unchanged++ } elseif ($r.action -eq 'error') { $counts.error++ } else { $counts.skipped++ }
                    }
                    break
                }
            }
        }
        if (-not $DryRun) { Save-State $state }
        $line = "Checked {0} of {1}. Added {2}, updated {3}." -f $handled, $total, $counts.added, $counts.updated
        if ($DryRun) { Write-Host $line } else { Write-Log $line }
    }
    # Pass 2. The new files are already copied. Compare the same-size files, in batches, and remember each result
    # so a restart does not read them all again.
    if ($defer.Count -gt 0) {
        if (-not $DryRun) { Write-Log ("New files are copied. Comparing {0} files that are the same size as the app copy." -f $defer.Count) }
        $compared = 0
        for ($i = 0; $i -lt $defer.Count; $i += $BatchSize) {
            $slice = $defer.GetRange($i, [Math]::Min($BatchSize, $defer.Count - $i))
            $ready = New-Object System.Collections.Generic.List[object]
            foreach ($e in $slice) {
                try { $hashes[$e.Key] = Get-Sha $e.Full; $ready.Add($e) }
                catch { $counts.busy++; $settled++ }
            }
            if ($ready.Count -eq 0) { continue }
            $items = @($ready | ForEach-Object { @{ target = $_.Target; path = $_.Rel; size = $_.Size; modified = $_.Modified.ToString('o'); sha256 = $hashes[$_.Key] } })
            $res = Send-Json $client "$($cfg.ServerUrl)/api/xdrive/check" @{ runId = $runId; kind = $Kind; computer = $env:COMPUTERNAME; dryRun = [bool]$DryRun; items = $items }
            for ($j = 0; $j -lt $ready.Count; $j++) {
                $e = $ready[$j]; $r = $res.results[$j]
                $compared++
                if ($r.action -eq 'need-hash') { $counts.busy++; $settled++; continue }
                switch ($r.action) {
                    { $_ -in 'new', 'update' } {
                        $settled++
                        $out = Send-File $cfg $client $e $runId $Kind
                        if ($out -eq 'busy') { $counts.busy++ } else { Set-State $state $e $out; if ($counts.ContainsKey($out)) { $counts[$out]++ } else { $counts.skipped++ } }
                        break
                    }
                    default {
                        $settled++
                        Set-State $state $e $r.action
                        if ($r.action -in 'conflict', 'locked', 'review', 'error') { Write-Log ("{0}: {1} - {2}" -f $r.action, $e.Rel, $r.message) }
                        elseif ($r.action -eq 'skipped' -and $r.message) {
                            $mk = [string]$r.message
                            if (-not $skipLogged.ContainsKey($mk)) { $skipLogged[$mk] = $true; Write-Log ("skipped: {0} - {1}" -f $e.Rel, $r.message) }
                        }
                        if ($r.action -eq 'unchanged') { $counts.unchanged++ } elseif ($r.action -eq 'error') { $counts.error++ } else { $counts.skipped++ }
                        break
                    }
                }
            }
            if (-not $DryRun) { Save-State $state }
            if (-not $DryRun) { Write-Log ("Compared {0} of {1} same-size files. Added {2}, updated {3}." -f $compared, $defer.Count, $counts.added, $counts.updated) }
        }
    }
    if (-not $DryRun -and ($Kind -eq 'scan' -or $entries.Count -gt 0)) {
        $errs = @($problems | Select-Object -First 50 | ForEach-Object { @{ path = $_.path; message = $_.message } })
        try { Send-Json $client "$($cfg.ServerUrl)/api/xdrive/runs/$runId/end" @{ scanned = $Scanned; errors = $errs } | Out-Null } catch { Write-Log "Couldn't write the run to the sync log: $($_.Exception.Message)" }
    }
    return $counts
}

function Send-File($cfg, $client, $e, [string]$runId, [string]$Kind) {
    try { $sha = Get-Sha $e.Full } catch { return 'busy' }
    $result = Invoke-Server {
        $fs = Open-Quiet $e.Full
        try {
            $form = New-Object System.Net.Http.MultipartFormDataContent
            foreach ($pair in @(@('target', $e.Target), @('path', $e.Rel), @('size', [string]$e.Size), @('modified', $e.Modified.ToString('o')), @('sha256', $sha), @('runId', $runId), @('kind', $Kind), @('computer', $env:COMPUTERNAME))) {
                $form.Add((New-Object System.Net.Http.StringContent($pair[1], [Text.Encoding]::UTF8)), $pair[0])
            }
            $form.Add((New-Object System.Net.Http.StreamContent($fs)), 'file', 'file')
            $client.PostAsync("$($cfg.ServerUrl)/api/xdrive/upload", $form).GetAwaiter().GetResult()
        } finally { $fs.Dispose() }
    }
    if ($result.outcome -in 'added', 'updated') { Write-Log ("{0}: {1} ({2})" -f $result.outcome, $e.Rel, $e.Target) }
    elseif ($result.outcome -ne 'unchanged') { Write-Log ("{0}: {1} - {2}" -f $result.outcome, $e.Rel, $result.message) }
    return [string]$result.outcome
}

# Sends folder paths, including empty ones. An existing folder in TORQ'D is left as it is.
function Send-Folders($cfg, $client, $state, $folders, [string]$Kind, $dryList) {
    $counts = @{ new = 0; added = 0; unchanged = 0; skipped = 0; error = 0 }
    if ($null -eq $folders -or $folders.Count -eq 0) { return $counts }
    $runId = [guid]::NewGuid().ToString()
    $skipLogged = @{}
    $list = New-Object System.Collections.Generic.List[object]
    foreach ($e in $folders) { $list.Add($e) }
    for ($i = 0; $i -lt $list.Count; $i += $BatchSize) {
        $batch = $list.GetRange($i, [Math]::Min($BatchSize, $list.Count - $i))
        $items = @($batch | ForEach-Object { @{ target = $_.Target; path = $_.Rel } })
        $res = Send-Json $client "$($cfg.ServerUrl)/api/xdrive/folders" @{ runId = $runId; kind = $Kind; computer = $env:COMPUTERNAME; dryRun = [bool]$DryRun; folders = $items }
        for ($j = 0; $j -lt $batch.Count; $j++) {
            $e = $batch[$j]; $r = $res.results[$j]
            switch ($r.action) {
                'new' {
                    $counts.new++
                    if ($null -ne $dryList) { $dryList.Add([pscustomobject]@{ Target = $e.Target; Path = $e.Rel; Action = 'folder'; Note = 'Folder will be created with this name. A folder already in TORQ''D is left as it is.' }) }
                }
                'added' {
                    $counts.added++
                    if (-not $DryRun) { Set-State $state $e 'added'; Write-Log ("added folder: {0} ({1})" -f $e.Rel, $e.Target) }
                }
                'unchanged' {
                    $counts.unchanged++
                    if (-not $DryRun) { Set-State $state $e 'unchanged' }
                }
                'error' {
                    $counts.error++
                    Write-Log ("error: {0} - {1}" -f $e.Rel, $r.message)
                }
                default {
                    $counts.skipped++
                    if ($r.message) {
                        $mk = [string]$r.message
                        if (-not $skipLogged.ContainsKey($mk)) { $skipLogged[$mk] = $true; Write-Log ("skipped: {0} - {1}" -f $e.Rel, $r.message) }
                    }
                }
            }
        }
        if (-not $DryRun) { Save-State $state }
    }
    if (-not $DryRun) {
        try { Send-Json $client "$($cfg.ServerUrl)/api/xdrive/runs/$runId/end" @{ scanned = $list.Count; errors = @() } | Out-Null } catch { Write-Log "Couldn't write the folder run to the sync log: $($_.Exception.Message)" }
    }
    return $counts
}

# ---------------------------------------------------------------- full scan

function Invoke-FullScan($cfg, $client, $state, $roots, $dryList) {
    $problems = New-Object System.Collections.Generic.List[object]
    $changed = New-Object System.Collections.Generic.List[object]
    $folderChanged = New-Object System.Collections.Generic.List[object]
    $keptFiles = New-Object System.Collections.Generic.List[object]
    $scanned = 0
    foreach ($r in $roots) {
        if (Test-RootExcluded $r) { continue }
        if (-not (Test-Path -LiteralPath $r.Path)) {
            $parent = Split-Path -Parent $r.Path
            $leaf = Split-Path -Leaf $r.Path
            if ($parent -and (Test-Path -LiteralPath $parent)) {
                Write-Log "Folder `"$leaf`" was not found in $parent. Check the spelling against the X: drive (capital letters don't matter; the rest of the name must match). Nothing in it was synced."
            } else {
                Write-Log "Can't see $($r.Path) right now (off the network?). It will be tried again."
            }
            continue
        }
        $all = Get-Entries $r $roots $problems $null
        foreach ($e in $all) {
            if ($e.IsFolder) { if ($DryRun -or (Test-Changed $state $e)) { $folderChanged.Add($e) } }
            else { $scanned++; $keptFiles.Add($e); if ($DryRun -or (Test-Changed $state $e)) { $changed.Add($e) } }
        }
    }
    $folderChanged = Select-FoldersToSend $folderChanged $keptFiles
    if ($scanned -eq 0 -and $folderChanged.Count -eq 0 -and $problems.Count -eq 0) { return $null }
    $fc = Send-Folders $cfg $client $state $folderChanged 'scan' $dryList
    if ($DryRun) { Write-Host "Found $scanned files. Asking TORQ'D about them..." }
    $c = $null
    if ($changed.Count -gt 0 -or $scanned -gt 0) { $c = Invoke-Pass $cfg $client $state $changed 'scan' $scanned $problems $dryList }
    if ($null -eq $c) { $c = @{ added = 0; updated = 0; unchanged = 0; skipped = 0; busy = 0; error = 0; new = 0; update = 0; wouldcheck = 0 } }
    $c.foldersNew = $fc['new']
    $c.foldersAdded = $fc['added']
    if (-not $DryRun) { Write-Log ("Scan: {0} files checked, {1} new or changed. Added {2}, updated {3}, unchanged {4}, left alone {5}, busy {6}, errors {7}. Folders added {8}." -f $scanned, $changed.Count, $c.added, $c.updated, $c.unchanged, $c.skipped, $c.busy, ($c.error + $problems.Count + $fc['error']), $fc['added']) }
    return $c
}

# ---------------------------------------------------------------- main

try { $cfg = Read-Config $ConfigPath } catch { Write-Log $_.Exception.Message; exit 1 }
$roots = @(Get-Roots $cfg)
$client = New-Client $cfg

if ($DryRun) {
    Write-Host 'Dry run: nothing will be sent or changed.'
    $dryList = New-Object System.Collections.Generic.List[object]
    try {
        Invoke-Server { $client.GetAsync("$($cfg.ServerUrl)/api/xdrive/ping").GetAwaiter().GetResult() } | Out-Null
        $c = Invoke-FullScan $cfg $client @{} $roots $dryList
    } catch { Write-Host "Stopped: $($_.Exception.Message)" -ForegroundColor Red; exit 1 }
    if ($null -eq $c) { Write-Host 'No files were found. Check the folder paths in config.txt.' -ForegroundColor Yellow; exit 1 }
    $csv = Join-Path $Here ('DryRun-{0}.csv' -f (Get-Date -Format 'yyyy-MM-dd-HHmm'))
    if ($dryList.Count -gt 0) { $dryList | Export-Csv -LiteralPath $csv -NoTypeInformation -Encoding UTF8 }
    Write-Host ''
    Write-Host ("Would add:        {0}" -f $c.new)
    Write-Host ("Would add folders:{0}  (only a folder that has a copied file in it or under it; a folder already in TORQ'D is left as it is)" -f $c.foldersNew)
    Write-Host ("Would update:     {0}" -f $c.update)
    Write-Host ("Already the same: {0}" -f $c.unchanged)
    Write-Host ("Would check:      {0}  (same size as the app copy; the real sync compares the contents)" -f $c.wouldcheck)
    Write-Host ("Left alone:       {0}  (locked forms, changed in the app, drawings needing a person, files TORQ'D leaves out)" -f $c.skipped)
    Write-Host ("Busy right now:   {0}" -f $c.busy)
    Write-Host ("Errors:           {0}" -f $c.error)
    Write-Host ''
    Write-Host 'Top folders that would get new or updated files:'
    $dryList | Where-Object { $_.Action -in 'new', 'update' } | Group-Object { $_.Target + ': ' + ($_.Path.Split('/')[0]) } | Sort-Object Count -Descending | Select-Object -First 25 | ForEach-Object { Write-Host ("  {0,7}  {1}" -f $_.Count, $_.Name) }
    Write-Host ''
    if ($dryList.Count -gt 0) { Write-Host "The full list is in $csv" } else { Write-Host 'Everything on the X: drive is already in TORQ''D.' }
    Set-Content -LiteralPath $DryRunDone -Value (Get-Date -Format 'o')
    exit 0
}

if (-not (Test-Path -LiteralPath $DryRunDone)) { Write-Log 'Run the dry run first (see the setup steps).'; exit 1 }

# Only one copy runs at a time.
$mutex = New-Object System.Threading.Mutex($false, 'Local\TORQD-XDrive-Sync')
if (-not $mutex.WaitOne(0)) { Write-Log 'Another copy is already running; this one stops.'; exit 0 }

try {
    if (-not $Watch) {
        try { Invoke-FullScan $cfg $client (Read-State) $roots $null | Out-Null } catch { Write-Log "Stopped: $($_.Exception.Message)"; exit 1 }
        exit 0
    }

    Write-Log 'Watcher started.'
    $state = Read-State
    $watchers = @{}
    $pending = @{}   # full path -> time of its last change
    $lastScan = [DateTime]::MinValue
    $lastTick = Get-Date
    $needScan = $true
    $paused = $false

    function Start-Watchers {
        foreach ($r in $roots) {
            if ($watchers.ContainsKey($r.Path) -or -not (Test-Path -LiteralPath $r.Path)) { continue }
            try {
                $w = New-Object IO.FileSystemWatcher $r.Path
                $w.IncludeSubdirectories = $true
                $w.InternalBufferSize = 65536
                $w.NotifyFilter = [IO.NotifyFilters]'FileName, DirectoryName, LastWrite, Size'
                $id = 'xds-' + [guid]::NewGuid().ToString('N')
                foreach ($ev in 'Created', 'Changed', 'Renamed') { Register-ObjectEvent -InputObject $w -EventName $ev -SourceIdentifier "$id-$ev" | Out-Null }
                Register-ObjectEvent -InputObject $w -EventName Error -SourceIdentifier "$id-Error" | Out-Null
                $w.EnableRaisingEvents = $true
                $watchers[$r.Path] = @{ W = $w; Id = $id }
            } catch { Write-Log "Couldn't watch $($r.Path): $($_.Exception.Message)" }
        }
    }

    function Stop-Watcher([string]$Path) {
        $x = $watchers[$Path]
        if ($null -eq $x) { return }
        foreach ($ev in 'Created', 'Changed', 'Renamed', 'Error') { Unregister-Event -SourceIdentifier "$($x.Id)-$ev" -ErrorAction SilentlyContinue }
        $x.W.Dispose()
        $watchers.Remove($Path)
    }

    while ($true) {
        try {
            $now = Get-Date
            # A long gap means the laptop was asleep: catch up on everything.
            if (($now - $lastTick).TotalMinutes -gt 3) { Write-Log 'Back from sleep or off the network: catching up.'; $needScan = $true; foreach ($p in @($watchers.Keys)) { Stop-Watcher $p } }

            if ($needScan -or ($now - $lastScan).TotalMinutes -ge $cfg.ScanEveryMinutes) {
                # Network-drive watchers can stop without saying so: start them fresh before every full scan.
                foreach ($p in @($watchers.Keys)) { Stop-Watcher $p }
                Start-Watchers
                $c = Invoke-FullScan $cfg $client $state $roots $null
                $lastScan = Get-Date
                $needScan = $false
                $paused = $false
            }

            # Pick up what the watchers saw.
            foreach ($ev in @(Get-Event -ErrorAction SilentlyContinue | Where-Object { $_.SourceIdentifier -like 'xds-*' })) {
                if ($ev.SourceIdentifier -like '*-Error') { $needScan = $true; $root = ($watchers.GetEnumerator() | Where-Object { $_.Value.Id + '-Error' -eq $ev.SourceIdentifier } | Select-Object -First 1); if ($root) { Stop-Watcher $root.Key } }
                else { $p = $ev.SourceEventArgs.FullPath; if ($p) { $pending[$p] = Get-Date } }
                Remove-Event -EventIdentifier $ev.EventIdentifier -ErrorAction SilentlyContinue
            }

            # Send files that have been quiet for a little while and aren't open for editing any more.
            $ready = New-Object System.Collections.Generic.List[object]
            foreach ($p in @($pending.Keys)) {
                if (((Get-Date) - $pending[$p]).TotalSeconds -lt $cfg.WaitSeconds) { continue }
                $pending.Remove($p)
                $root = Get-RootFor $roots $p
                if ($null -eq $root) { continue }
                if (Test-Path -LiteralPath $p -PathType Container) {
                    $probs = New-Object System.Collections.Generic.List[object]
                    $walked = @(Get-Entries $root $roots $probs $p)
                    $readyFolders = New-Object System.Collections.Generic.List[object]
                    foreach ($e in $walked) {
                        if (-not (Test-Changed $state $e)) { continue }
                        if ($e.IsFolder) { $readyFolders.Add($e) } else { $ready.Add($e) }
                    }
                    $readyFolders = Select-FoldersToSend $readyFolders $walked
                    if ($readyFolders.Count -gt 0) { Send-Folders $cfg $client $state $readyFolders 'watch' $null | Out-Null }
                    continue
                }
                if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { continue }
                $fi = New-Object IO.FileInfo $p
                if (Test-TempName $fi.Name) { continue }
                $nested = @($roots | Where-Object { $_.Path -ne $root.Path -and $p.StartsWith($_.Path + $Sep, [StringComparison]::OrdinalIgnoreCase) })
                if ($nested.Count -gt 0) { continue }
                $e = New-Entry $root $fi
                if ($null -eq $e) { continue }
                if (-not (Test-Changed $state $e)) { continue }
                try { (Open-Quiet $p).Dispose(); $ready.Add($e) } catch { $pending[$p] = Get-Date }   # still open or still being saved: wait
            }
            if ($ready.Count -gt 0) {
                $c = Invoke-Pass $cfg $client $state $ready 'watch' $ready.Count (New-Object System.Collections.Generic.List[object]) $null
                if ($c.busy -gt 0) { foreach ($e in $ready) { if (Test-Changed $state $e) { $pending[$e.Full] = Get-Date } } }
            }
        } catch [StopSync] {
            if (-not $paused) { Write-Log "$($_.Exception.Message) Waiting until the next scan." }
            $paused = $true
            $lastScan = Get-Date
        } catch {
            Write-Log "Problem: $($_.Exception.Message). Trying again shortly."
            $lastScan = (Get-Date).AddMinutes(-$cfg.ScanEveryMinutes + 1)
        }
        $lastTick = Get-Date
        Wait-Event -Timeout 5 -ErrorAction SilentlyContinue | Out-Null
    }
} finally {
    try { $mutex.ReleaseMutex() } catch { }
    $mutex.Dispose()
}
