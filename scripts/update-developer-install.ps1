<#
.SYNOPSIS
    Updates the Wisko 1.0.0 Developer Test installation (the one Windows development app) to this repository's commit.

.DESCRIPTION
    The developer installation is %LOCALAPPDATA%\Programs\Wisko 1.0.0 Developer Test. Its Start menu and desktop
    shortcuts, both named "Wisko 1.0.0 Developer Test", suggest the developer folder
    (%USERPROFILE%\Documents\Wisko 1.0.0, whose Projects folder holds the developer projects) as the workspace
    (Workspace V1, --suggest-workspace): until a workspace is chosen on this computer, the Hub's first page offers it
    first; the developer confirms it (nothing is moved). Every completed, validated Windows engine update goes into this
    same installation, never into a new one.

    1. Checks: the repository has no uncommitted changes (-AllowModified builds anyway; the build then says so), Wisko is
       not running from the installation, and the folder there is a Wisko developer build (never the public install).
    2. Builds dist\Wisko with scripts\build-windows-app.ps1: stamped with this commit, with the game runtime Export
       Game needs (-SkipBuild uses the dist\Wisko already built, if it is this commit's).
    3. Checks the build: Wisko.exe --build-info names this commit and finds its own game runtime.
    4. Backs up: the current installation is moved, untouched, to
       %USERPROFILE%\WiskoBackups\Wisko 1.0.0 Developer Test\<date time> <its build>. Nothing is deleted: every
       earlier backup is kept. install-history.txt there lists every update.
    5. Installs: copies the build into the installation folder (the same path, so shortcuts stay valid) and compares
       every file's SHA-256 with dist\Wisko. If anything fails, the copy is removed and the backup moved back.
    6. Shortcuts: creates or updates the two shortcuts (a shortcut that opens something else is left alone).

    It never touches the public Wisko install (%LOCALAPPDATA%\Programs\Wisko), its shortcuts, projects, saves or logs.
    Run it from a PowerShell prompt:
        & .\scripts\update-developer-install.ps1

.PARAMETER AllowModified
    Build and install even though the repository has uncommitted changes (About Wisko then says "modified").

.PARAMETER SkipBuild
    Install the dist\Wisko already built (it must name this commit).
#>
[CmdletBinding()]
param(
    [switch]$AllowModified,
    [switch]$SkipBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$Dist = Join-Path $Root 'dist\Wisko'
$AppName = 'Wisko 1.0.0 Developer Test'
$InstallDir = Join-Path $env:LOCALAPPDATA "Programs\$AppName"
$PublicInstall = Join-Path $env:LOCALAPPDATA 'Programs\Wisko'
$WorkspaceDir = Join-Path $env:USERPROFILE 'Documents\Wisko 1.0.0'
$ProjectsDir = Join-Path $WorkspaceDir 'Projects'
$BackupRoot = Join-Path $env:USERPROFILE "WiskoBackups\$AppName"
$StartMenuLink = Join-Path ([Environment]::GetFolderPath('Programs')) "$AppName.lnk"
$DesktopLink = Join-Path ([Environment]::GetFolderPath('Desktop')) "$AppName.lnk"
$Exe = 'Wisko.exe'

function Fail([string]$Message) {
    [Console]::Error.WriteLine("error: $Message")
    exit 1
}

function Get-BuildInfo([string]$Folder) {
    $exe = Join-Path $Folder $Exe
    if (-not (Test-Path $exe)) { return $null }
    $text = (& $exe --build-info | Out-String)
    if ($LASTEXITCODE -ne 0 -or -not $text.Trim()) { return $null }
    try { return $text | ConvertFrom-Json } catch { return $null }
}

# The build an installation folder holds, for its backup's name: its build id and commit, or (builds from before the
# stamp) its version and date.
function Get-BuildLabel([string]$Folder) {
    $infoFile = Join-Path $Folder 'build-info.json'
    if (Test-Path $infoFile) {
        $info = Get-Content $infoFile -Raw | ConvertFrom-Json
        if ($info.commit) { return "build $($info.buildId) $($info.commit.Substring(0, 10))" }
    }
    $item = Get-Item (Join-Path $Folder $Exe)
    return "$($item.VersionInfo.ProductVersion) $($item.LastWriteTime.ToString('yyyy-MM-dd HHmm')) unstamped"
}

function Get-Hashes([string]$Folder) {
    $table = @{}
    foreach ($file in Get-ChildItem -Recurse -File $Folder) {
        $table[$file.FullName.Substring($Folder.Length + 1)] = (Get-FileHash $file.FullName -Algorithm SHA256).Hash
    }
    return $table
}

function Set-Shortcut([string]$Path) {
    $shell = New-Object -ComObject WScript.Shell
    $target = Join-Path $InstallDir $Exe
    if (Test-Path $Path) {
        $existing = $shell.CreateShortcut($Path).TargetPath
        if ($existing -and $existing -ne $target) {
            Write-Warning "$Path opens '$existing'; left as it is"
            return $false
        }
    }
    $link = $shell.CreateShortcut($Path)
    $link.TargetPath = $target
    $link.Arguments = "--suggest-workspace `"$WorkspaceDir`""
    $link.WorkingDirectory = $InstallDir
    $link.IconLocation = "$target,0"
    $link.Description = "$AppName (the Windows development build of Wisko; not a release)"
    $link.Save()
    return $true
}

if ($env:OS -ne 'Windows_NT') { Fail 'run on Windows' }
if ($InstallDir -eq $PublicInstall) { Fail 'the developer installation cannot be the public install' }
if (-not (Get-Command git -ErrorAction SilentlyContinue)) { Fail 'missing required tool: git' }

# 1. Checks.
$Head = (& git -C $Root rev-parse HEAD | Out-String).Trim()
$Branch = (& git -C $Root rev-parse --abbrev-ref HEAD | Out-String).Trim()
$Changes = @(& git -C $Root status --porcelain)
if ($Changes.Count -gt 0 -and -not $AllowModified) {
    Fail "the repository has $($Changes.Count) uncommitted change(s): commit them first (a local checkpoint), or pass -AllowModified"
}
Write-Host "==> $AppName from $($Head.Substring(0, 10)) ($Branch)"

if (Test-Path $InstallDir) {
    $installedExe = Join-Path $InstallDir $Exe
    if (-not (Test-Path $installedExe)) { Fail "$InstallDir exists but holds no $Exe; not touching it" }
    $installedVersion = (Get-Item $installedExe).VersionInfo.ProductVersion
    if ($installedVersion -notmatch '-') { Fail "$InstallDir holds Wisko $installedVersion, not a development build; not touching it" }
}
$running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
    try { $_.Path -and $_.Path.StartsWith("$InstallDir\", [StringComparison]::OrdinalIgnoreCase) } catch { $false } })
if ($running.Count -gt 0) {
    Fail "Wisko is running from $InstallDir (process $($running[0].Id)); close it and run this again"
}
if (-not (Test-Path $ProjectsDir)) { Fail "the developer projects folder $ProjectsDir does not exist" }

# 2. Build.
if (-not $SkipBuild) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build-windows-app.ps1')
    if ($LASTEXITCODE -ne 0) { Fail 'the build failed (scripts\build-windows-app.ps1)' }
}

# 3. The build must be this commit's, with its own game runtime.
$built = Get-BuildInfo $Dist
if (-not $built) { Fail "dist\Wisko\$Exe --build-info gave nothing; build first" }
if ($built.commit -ne $Head) { Fail "dist\Wisko was built from $($built.commit), not $Head; build again" }
if ([bool]$built.sourceModified -and -not $AllowModified) { Fail 'dist\Wisko was built from uncommitted changes' }
if (-not $built.gameRuntime -or $built.gameRuntime -ne $built.version) {
    Fail "dist\Wisko has no game runtime of its own version ($($built.gameRuntime)); Export Game would not work"
}
if (-not ([string]$built.gameRuntimeFolder).StartsWith($Dist, [StringComparison]::OrdinalIgnoreCase)) {
    Fail "dist\Wisko uses a game runtime outside itself ($($built.gameRuntimeFolder)); is WISKO_PLAYER_RUNTIME set?"
}
Write-Host "==> Build $($built.buildId), Wisko $($built.version), game runtime $($built.gameRuntime)"

# 4. Back up: move the current installation, untouched.
New-Item -ItemType Directory -Force $BackupRoot | Out-Null
$backup = $null
$previous = 'none (first install)'
if (Test-Path $InstallDir) {
    $previous = Get-BuildLabel $InstallDir
    $backup = Join-Path $BackupRoot ("{0} {1}" -f (Get-Date -Format 'yyyy-MM-dd HHmmss'), $previous)
    $before = @(Get-ChildItem -Recurse -File $InstallDir)
    $beforeBytes = ($before | Measure-Object Length -Sum).Sum
    Move-Item -LiteralPath $InstallDir -Destination $backup
    $after = @(Get-ChildItem -Recurse -File $backup)
    if ($after.Count -ne $before.Count -or ($after | Measure-Object Length -Sum).Sum -ne $beforeBytes) {
        Fail "the backup in $backup does not match the installation it came from"
    }
    Write-Host ("==> Backup: {0} ({1} files, {2:N0} MB)" -f $backup, $after.Count, ($beforeBytes / 1MB))
}

# 5. Install, then compare every file with the build; undo on any failure.
try {
    Copy-Item -Recurse -LiteralPath $Dist -Destination $InstallDir
    $launcher = "@echo off`r`nstart `"`" `"%~dp0$Exe`" --suggest-workspace `"%USERPROFILE%\Documents\Wisko 1.0.0`"`r`n"
    $expected = Get-Hashes $Dist
    $installed = Get-Hashes $InstallDir
    $wrong = @($expected.Keys | Where-Object { $installed[$_] -ne $expected[$_] })
    if ($wrong.Count -gt 0 -or $installed.Count -ne $expected.Count) {
        throw "the installed files differ from dist\Wisko ($($wrong.Count) differ, $($installed.Count) installed, $($expected.Count) built)"
    }
    [IO.File]::WriteAllText((Join-Path $InstallDir "$AppName.cmd"), $launcher, (New-Object Text.ASCIIEncoding))
    $check = Get-BuildInfo $InstallDir
    if (-not $check -or $check.commit -ne $Head -or -not ([string]$check.gameRuntimeFolder).StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'the installed Wisko.exe does not report this build with its own game runtime'
    }
}
catch {
    [Console]::Error.WriteLine("error: $($_.Exception.Message); restoring the previous installation")
    if (Test-Path $InstallDir) { Remove-Item -Recurse -Force -LiteralPath $InstallDir }
    if ($backup) { Move-Item -LiteralPath $backup -Destination $InstallDir }
    exit 1
}

# 6. Shortcuts.
$startMenu = Set-Shortcut $StartMenuLink
$desktop = Set-Shortcut $DesktopLink

$line = '{0}  installed build {1} {2} ({3}) replacing {4}; backup: {5}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $built.buildId, $Head, $Branch, $previous, $(if ($backup) { $backup } else { 'none' })
Add-Content -LiteralPath (Join-Path $BackupRoot 'install-history.txt') -Value $line -Encoding ASCII

$files = @(Get-ChildItem -Recurse -File $InstallDir)
Write-Host ''
Write-Host "Installed: $InstallDir"
Write-Host ('  Wisko {0}, build {1}, commit {2} ({3}); {4} files, {5:N0} MB' -f $built.version, $built.buildId, $Head, $Branch, $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB))
Write-Host "  game runtime $($built.gameRuntime); Inno Setup 6 found: $($built.innoSetup)"
Write-Host "  Start menu: $StartMenuLink ($(if ($startMenu) { 'set' } else { 'left alone' }))"
Write-Host "  Desktop: $DesktopLink ($(if ($desktop) { 'set' } else { 'left alone' }))"
Write-Host "  Previous: $previous"
if ($backup) { Write-Host "  Backup: $backup" }
