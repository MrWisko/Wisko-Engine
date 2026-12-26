<#
.SYNOPSIS
    Builds the player runtime every exported game copies: dist\PlayerRuntime\win-x64 (Game Export V1).

.DESCRIPTION
    Publishes Player\Wisko.Player.csproj for win-x64, self-contained (.NET included, no trimming, no single file), and
    lays out the runtime template the editor's Export Game uses:

        runtime-template.json   what the template holds: engine and .NET versions, every file with its size and SHA-256
        apphost.exe             the .NET application host, unchanged from the .NET host pack of the same version; each
                                export copies it as the game's executable and sets its app path, icon and version
        Runtime\                the published player (Wisko.Player.dll, the engine, the .NET runtime, glfw3.dll, lua54.dll)
        Licenses\Wisko Engine\  Wisko's license and notices, and the bundled .NET runtime's (dotnet\)

    The player leaves out nfd.dll (file dialogs, editor only) and Assimp64.dll (exported games load cooked models), the
    two shipped native libraries that need Microsoft's Visual C++ runtime. Needs only the .NET SDK. Writes nothing
    outside dist\PlayerRuntime and a temporary folder.

    The editor finds the template (Engine\Export\PlayerRuntimeLocator.cs) next to Wisko.exe in PlayerRuntime\win-x64
    (scripts\build-windows-app.ps1 copies it there), or in this repository's dist\PlayerRuntime\win-x64 when run from a
    build, or where the WISKO_PLAYER_RUNTIME environment variable points.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\build-player-runtime.ps1
#>
[CmdletBinding()]
param(
    [string]$Output
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root 'Player\Wisko.Player.csproj'
$Rid = 'win-x64'
if (-not $Output) { $Output = Join-Path $Root "dist\PlayerRuntime\$Rid" }
$Placeholder = 'c3ab8ff13720e8ad9047dd39466b3c8974e592c2fa383d4a3960714caef0c4f2'

function Fail([string]$Message) {
    [Console]::Error.WriteLine("error: $Message")
    exit 1
}

if ($env:OS -ne 'Windows_NT') { Fail 'build on Windows' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Fail 'missing required tool: dotnet (.NET SDK)' }

$Version = (& dotnet msbuild $Project -getProperty:Version | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or -not $Version) { Fail "could not read <Version> from $Project" }
Write-Host "==> Wisko player runtime $Version ($Rid)"

$Work = Join-Path ([IO.Path]::GetTempPath()) ('wisko-player-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$Staged = Join-Path $Work 'template'
$Published = Join-Path $Staged 'Runtime'
try {
    Write-Host "==> dotnet publish (Release, self-contained, $Rid)"
    & dotnet publish $Project -c Release -r $Rid --self-contained true `
        -p:UseAppHost=true -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=none `
        -o $Published
    if ($LASTEXITCODE -ne 0) { Fail 'dotnet publish failed' }

    Write-Host '==> Validate'
    foreach ($required in 'Wisko.Player.dll', 'Wisko.Engine.dll', 'Wisko.Player.runtimeconfig.json', 'Wisko.Player.deps.json',
                          'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'glfw3.dll', 'lua54.dll') {
        if (-not (Test-Path (Join-Path $Published $required))) { Fail "publish output is missing $required" }
    }
    foreach ($forbidden in 'nfd.dll', 'Assimp64.dll') {
        if (Test-Path (Join-Path $Published $forbidden)) { Fail "publish output contains $forbidden (the player must not ship it)" }
    }

    $runtimeConfig = Get-Content (Join-Path $Published 'Wisko.Player.runtimeconfig.json') -Raw | ConvertFrom-Json
    if (-not $runtimeConfig.runtimeOptions.PSObject.Properties['includedFrameworks']) {
        Fail 'Wisko.Player.runtimeconfig.json does not include the .NET runtime (not self-contained)'
    }
    $RuntimeVersion = $runtimeConfig.runtimeOptions.includedFrameworks[0].version
    Write-Host "    .NET runtime $RuntimeVersion"

    foreach ($config in Get-ChildItem $Published -Filter *.json) {
        if ((Get-Content $config.FullName -Raw) -match '[A-Za-z]:(\\\\|/)') { Fail "$($config.Name) contains an absolute path" }
    }

    # The game's executable: the unchanged application host of this .NET version. The published Wisko.Player.exe is the
    # same host already bound to Wisko.Player.dll; it is not part of the template.
    $packagesListing = (& dotnet nuget locals global-packages --list | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $packagesListing -notmatch 'global-packages:\s*(.+)$') { Fail 'could not find the NuGet packages folder' }
    $packages = $Matches[1].Trim()
    $dotnetRoot = Split-Path -Parent (Get-Command dotnet).Source
    $hostCandidates = @(
        (Join-Path $packages "microsoft.netcore.app.host.$Rid\$RuntimeVersion\runtimes\$Rid\native\apphost.exe"),
        (Join-Path $dotnetRoot "packs\Microsoft.NETCore.App.Host.$Rid\$RuntimeVersion\runtimes\$Rid\native\apphost.exe"))
    $appHost = $hostCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $appHost) { Fail "no .NET application host $RuntimeVersion found (looked in: $($hostCandidates -join '; '))" }
    $hostBytes = [IO.File]::ReadAllBytes($appHost)
    $hostText = [Text.Encoding]::ASCII.GetString($hostBytes)
    $first = $hostText.IndexOf($Placeholder)
    if ($first -lt 0 -or $hostText.IndexOf($Placeholder, $first + 1) -ge 0) { Fail "$appHost does not hold exactly one app path placeholder" }
    # The published host must be this host bound to Wisko.Player.dll (same version, same build).
    $playerHost = [IO.File]::ReadAllBytes((Join-Path $Published 'Wisko.Player.exe'))
    $bound = [Text.Encoding]::ASCII.GetString($playerHost, $first, 16)
    if ($bound -ne 'Wisko.Player.dll') { Fail "the published Wisko.Player.exe is not built from $appHost" }
    Copy-Item $appHost (Join-Path $Staged 'apphost.exe')
    Remove-Item (Join-Path $Published 'Wisko.Player.exe')
    Get-ChildItem $Published -Filter *.pdb | Remove-Item

    Write-Host '==> Licenses and notices'
    $licenses = Join-Path $Staged 'Licenses\Wisko Engine'
    New-Item -ItemType Directory -Force (Join-Path $licenses 'dotnet') | Out-Null
    Copy-Item (Join-Path $Root 'LICENSE') (Join-Path $licenses 'LICENSE.txt')
    Copy-Item (Join-Path $Root 'NOTICE') (Join-Path $licenses 'NOTICE.txt')
    Copy-Item (Join-Path $Root 'THIRD-PARTY-NOTICES.md') $licenses
    $runtimePack = Join-Path $packages "microsoft.netcore.app.runtime.$Rid\$RuntimeVersion"
    foreach ($file in 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT') {
        $source = Join-Path $runtimePack $file
        if (-not (Test-Path $source)) { Fail ".NET runtime pack $RuntimeVersion has no $file ($runtimePack)" }
        Copy-Item $source (Join-Path $licenses 'dotnet')
    }

    Write-Host '==> runtime-template.json'
    $files = Get-ChildItem $Staged -Recurse -File | Sort-Object { $_.FullName.Substring($Staged.Length + 1).Replace('\', '/') } -CaseSensitive | ForEach-Object {
        $relative = $_.FullName.Substring($Staged.Length + 1).Replace('\', '/')
        [ordered]@{ Path = $relative; Size = $_.Length; Sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    }
    $template = [ordered]@{
        Format = 'wisko-player-runtime'
        FormatVersion = 1
        EngineVersion = $Version
        Rid = $Rid
        DotnetVersion = $RuntimeVersion
        AppHost = 'apphost.exe'
        EntryAssembly = 'Runtime/Wisko.Player.dll'
        Files = @($files)
    }
    $json = $template | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText((Join-Path $Staged 'runtime-template.json'), $json, (New-Object Text.UTF8Encoding($false)))

    if (Test-Path $Output) {
        if (-not (Test-Path (Join-Path $Output 'runtime-template.json'))) { Fail "$Output exists but is not a player runtime template; not replacing it" }
        Remove-Item -Recurse -Force $Output
    }
    New-Item -ItemType Directory -Force (Split-Path -Parent $Output) | Out-Null
    Move-Item $Staged $Output
    $size = (Get-ChildItem $Output -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
    Write-Host ("==> {0} ({1} files, {2:N1} MB)" -f $Output, (@($files).Count + 1), $size)
}
finally {
    if (Test-Path $Work) { Remove-Item -Recurse -Force $Work }
}
