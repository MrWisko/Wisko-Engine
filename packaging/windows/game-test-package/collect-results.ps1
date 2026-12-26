<#
.SYNOPSIS
    Collects what a Wisko game test on another computer needs to be judged (Game Export V1, the portable test package).

.DESCRIPTION
    Read-only: changes nothing on this computer. It writes one new folder next to this script, "results-<date>", with:
      - system.txt: Windows version, processor, graphics card and driver, memory, and whether this computer has the .NET
        runtime or SDK and the Microsoft Visual C++ runtime (an exported game needs neither);
      - for each Wisko game played here: its log files (Logs\*.log) and its display settings (Settings\*.json) from
        %LOCALAPPDATA%\Wisko Games\<game>\. Saves are not copied.
    Send that folder back (zip it first if you like). Read it before sending: it holds nothing else.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File collect-results.ps1
#>
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$out = Join-Path $PSScriptRoot ("results-" + (Get-Date -Format 'yyyy-MM-dd-HHmmss'))
New-Item -ItemType Directory $out | Out-Null

$os = Get-CimInstance Win32_OperatingSystem
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
$gpus = @(Get-CimInstance Win32_VideoController)
$dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
$runtimes = @()
foreach ($root in @("$env:ProgramFiles\dotnet\shared\Microsoft.NETCore.App", "${env:ProgramFiles(x86)}\dotnet\shared\Microsoft.NETCore.App")) {
    if ($root -and (Test-Path $root)) { $runtimes += @(Get-ChildItem $root -Directory | ForEach-Object { "$($_.Name) ($root)" }) }
}
$vc = Join-Path $env:SystemRoot 'System32\vcruntime140.dll'

$lines = @(
    "Collected: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')",
    "Windows: $($os.Caption) $($os.Version) build $($os.BuildNumber), $($os.OSArchitecture)",
    "Processor: $($cpu.Name.Trim()), $($cpu.NumberOfLogicalProcessors) logical processors",
    "Memory: $([math]::Round($os.TotalVisibleMemorySize / 1MB, 1)) GB"
)
foreach ($gpu in $gpus) { $lines += "Graphics: $($gpu.Name), driver $($gpu.DriverVersion), $($gpu.CurrentHorizontalResolution)x$($gpu.CurrentVerticalResolution) at $($gpu.CurrentRefreshRate) Hz" }
$lines += "dotnet command: $(if ($dotnetCommand) { $dotnetCommand.Source } else { 'not found' })"
$lines += ".NET runtimes installed: $(if ($runtimes.Count -gt 0) { $runtimes -join '; ' } else { 'none found' })"
$lines += "Visual C++ runtime (vcruntime140.dll): $(if (Test-Path $vc) { (Get-Item $vc).VersionInfo.FileVersion } else { 'not installed' })"
$lines | Set-Content -Path (Join-Path $out 'system.txt') -Encoding UTF8

$games = Join-Path $env:LOCALAPPDATA 'Wisko Games'
$copied = 0
if (Test-Path $games) {
    foreach ($game in Get-ChildItem $games -Directory) {
        $target = Join-Path $out $game.Name
        foreach ($part in @(@('Logs', '*.log'), @('Settings', '*.json'))) {
            $from = Join-Path $game.FullName $part[0]
            if (Test-Path $from) {
                New-Item -ItemType Directory (Join-Path $target $part[0]) -Force | Out-Null
                foreach ($file in Get-ChildItem $from -Filter $part[1] -File) {
                    Copy-Item $file.FullName (Join-Path $target $part[0])
                    $copied++
                }
            }
        }
    }
}

Write-Host "Written to $out ($copied log and settings file(s))."
Write-Host 'Nothing on this computer was changed.'
