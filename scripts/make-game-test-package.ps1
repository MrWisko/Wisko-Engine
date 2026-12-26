<#
.SYNOPSIS
    Puts exported Wisko games into a portable test package for another computer (Game Export V1, section 18).

.DESCRIPTION
    Copies the given ZIPs and installers made by Export Game into a new folder, with:
      - SHA256SUMS.txt (to check the copy on the other computer: Get-FileHash);
      - WISKO-EXPORT-HUMAN-TEST-GUIDE.md (what to try and what to write down);
      - collect-results.ps1 (read-only: gathers the games' logs and whether that computer has .NET or the Visual C++
        runtime).
    Never overwrites: the output folder must not exist yet. Nothing is uploaded or installed.

.EXAMPLE
    From a PowerShell prompt (a list cannot be passed through "powershell -File"):
    & .\scripts\make-game-test-package.ps1 -Output C:\Temp\game-test `
        -Files C:\Exports\PolyMetropolitan-1.0.0-windows-x64.zip, C:\Exports\PolyMetropolitan-1.0.0-windows-x64-setup.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$Files,
    [Parameter(Mandatory)][string]$Output
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$Output = [IO.Path]::GetFullPath($Output)
if (Test-Path $Output) { throw "$Output already exists: choose a new folder" }

foreach ($file in $Files) {
    if (-not (Test-Path $file -PathType Leaf)) { throw "not a file: $file" }
    if ($file -notmatch '\.(zip|exe)$') { throw "only the ZIPs and installers an export makes belong in the package: $file" }
}

New-Item -ItemType Directory $Output | Out-Null
$sums = @()
foreach ($file in $Files) {
    $name = Split-Path $file -Leaf
    if (Test-Path (Join-Path $Output $name)) { throw "two files named $name" }
    Copy-Item $file (Join-Path $Output $name)
    $hash = (Get-FileHash (Join-Path $Output $name) -Algorithm SHA256).Hash
    if ($hash -ne (Get-FileHash $file -Algorithm SHA256).Hash) { throw "the copy of $name differs from the original" }
    $sums += "$($hash.ToLowerInvariant())  $name"
}

$sums | Set-Content (Join-Path $Output 'SHA256SUMS.txt') -Encoding ASCII
Copy-Item (Join-Path $repo 'docs\game-export-v1\WISKO-EXPORT-HUMAN-TEST-GUIDE.md') $Output
Copy-Item (Join-Path $repo 'packaging\windows\game-test-package\collect-results.ps1') $Output
$size = (Get-ChildItem $Output -File | Measure-Object Length -Sum).Sum
Write-Host "Test package: $Output ($([math]::Round($size / 1MB)) MB, $($Files.Count) game file(s))"
Get-Content (Join-Path $Output 'SHA256SUMS.txt') | ForEach-Object { Write-Host "  $_" }
