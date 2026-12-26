<#
.SYNOPSIS
    Builds the Windows desktop app: dist\Wisko\Wisko.exe (x64, self-contained .NET 10, a normal folder).

.DESCRIPTION
    Publishes the editor (Game\Wisko.Editor.csproj) for win-x64 with the .NET runtime included, so the folder runs
    without an installed .NET and without this repository. Wisko.exe carries the Wisko icon and uses the Windows GUI
    subsystem (no console window; output goes to %LOCALAPPDATA%\Wisko\Logs\Wisko.log). Needs only the .NET SDK.

    The app folder carries its licenses: LICENSE.txt, NOTICE.txt, THIRD-PARTY-NOTICES.md and BRANDING.md from this
    repository, and licenses\dotnet\ (the license and third-party notices of the bundled .NET runtime, copied from the
    runtime pack the publish used). It also carries PlayerRuntime\win-x64 (scripts\build-player-runtime.ps1, built
    from the same engine): the runtime Export Game copies into every exported game.

    The editor is stamped with the build: a build id (UTC time), the source commit and branch, and whether the source had
    uncommitted changes (from git; a build outside a git checkout is a "local build"). About Wisko, the Project Hub and the
    log show it, and dist\Wisko\build-info.json records it (no paths). Only the editor's own assembly carries the stamp:
    Wisko.Engine.dll stays identical to the one in the player runtime.

    -Install also copies the app to %LOCALAPPDATA%\Programs\Wisko (per user, no administrator rights) and creates or
    updates the "Wisko" shortcut on the desktop. Projects, history and logs live outside the app folder and are never
    touched. Only this script's own output is ever replaced. That folder is the public release's install, so -Install
    refuses a development version (one with a pre-release label such as 1.0.0-dev): those go to the Wisko 1.0.0
    Developer Test installation with scripts\update-developer-install.ps1.

    The app folder also carries Templates\ (Workspace V1): the built-in project templates the Hub offers (Empty 3D,
    3D Exploration, Lua Gameplay, GUI and Lua, Physics Playground, and the other example projects), made by the test
    runner from the example projects, with their models' credits. They are part of the app (replaced by every update);
    a developer's own templates live in their workspace.

    -Package also makes the release files in dist\: the portable zip (Wisko-<version>-win-x64-portable.zip) and, when
    Inno Setup 6 is installed, the installer (Wisko-<version>-win-x64-setup.exe, from packaging\windows\Wisko.iss).
    A development version's installer never replaces an installed release of Wisko: it refuses and changes nothing.
    -InnoCompiler names ISCC.exe when it is not in a standard place. See packaging\windows\README.md.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\build-windows-app.ps1 -Install

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\build-windows-app.ps1 -Package
#>
[CmdletBinding()]
param(
    [switch]$Install,
    [switch]$Package,
    [string]$InnoCompiler
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root 'Game\Wisko.Editor.csproj'
$Rid = 'win-x64'
$Executable = 'Wisko.exe'
$Dist = Join-Path $Root 'dist'
$FinalApp = Join-Path $Dist 'Wisko'
$InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\Wisko'

function Fail([string]$Message) {
    [Console]::Error.WriteLine("error: $Message")
    exit 1
}

# Replaces $To with a copy of $From. $To must not exist or must be an earlier copy of this app (it holds Wisko.exe),
# and Wisko must not be running from it.
function Copy-App([string]$From, [string]$To) {
    if (Test-Path $To) {
        if (-not (Test-Path (Join-Path $To $Executable))) {
            Fail "$To exists but is not a Wisko app folder; not replacing it"
        }
        $running = @(Get-Process -Name Wisko -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -and $_.Path.StartsWith("$To\", [StringComparison]::OrdinalIgnoreCase) })
        if ($running.Count -gt 0) {
            Fail "Wisko is running from $To; close it and run the script again"
        }
        Remove-Item -Recurse -Force $To
    }
    Copy-Item -Recurse $From $To
}

if ($env:OS -ne 'Windows_NT') { Fail 'build on Windows' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Fail 'missing required tool: dotnet (.NET SDK)' }

$Version = (& dotnet msbuild $Project -getProperty:Version | Out-String).Trim()
if ($LASTEXITCODE -ne 0 -or -not $Version) { Fail "could not read <Version> from $Project" }
Write-Host "==> Wisko $Version ($Rid)"

# %LOCALAPPDATA%\Programs\Wisko is the public release's install (Inno Setup); a development build must never replace it.
if ($Install -and $Version -match '-') {
    Fail "Wisko $Version is a development version; -Install would replace the public Wisko install in $InstallDir. Use scripts\update-developer-install.ps1 (the Wisko 1.0.0 Developer Test installation)."
}

# The build stamp (Game\Wisko.Editor.csproj): build id, source commit and branch, build time, uncommitted changes.
$BuiltUtc = [DateTime]::UtcNow
$BuildId = $BuiltUtc.ToString('yyyyMMdd.HHmm', [Globalization.CultureInfo]::InvariantCulture)
$SourceCommit = $null
$SourceBranch = $null
$SourceModified = $null
if (Get-Command git -ErrorAction SilentlyContinue) {
    # Windows PowerShell turns a native command's error output into a terminating error here: outside a git checkout
    # this is caught and the build is simply not stamped.
    try { $SourceCommit = (& git -C $Root rev-parse HEAD 2>$null | Out-String).Trim() } catch { $SourceCommit = $null }
    if ($LASTEXITCODE -ne 0 -or $SourceCommit -notmatch '^[0-9a-f]{40}$') {
        $SourceCommit = $null
    } else {
        $SourceBranch = (& git -C $Root rev-parse --abbrev-ref HEAD | Out-String).Trim()
        $SourceModified = @(& git -C $Root status --porcelain).Count -gt 0
    }
}
$StampArguments = @()
if ($SourceCommit) {
    $StampArguments = @("-p:WiskoBuildId=$BuildId", "-p:WiskoSourceCommit=$SourceCommit", "-p:WiskoSourceBranch=$SourceBranch",
        "-p:WiskoBuiltUtc=$($BuiltUtc.ToString('yyyy-MM-ddTHH:mm:ssZ', [Globalization.CultureInfo]::InvariantCulture))",
        "-p:WiskoSourceModified=$($SourceModified.ToString().ToLowerInvariant())")
    $modifiedNote = ''
    if ($SourceModified) { $modifiedNote = ', with uncommitted changes' }
    Write-Host "==> Build $BuildId from $($SourceCommit.Substring(0, 10)) ($SourceBranch$modifiedNote)"
} else {
    Write-Warning 'no git checkout here: the build is not stamped (About Wisko shows a local build)'
}

# Fail before building rather than after: an existing shortcut is only ever updated if it already opens this app.
$Shell = New-Object -ComObject WScript.Shell
$ShortcutPath = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Wisko.lnk'
$InstalledExe = Join-Path $InstallDir $Executable
if ($Install -and (Test-Path $ShortcutPath)) {
    $existingTarget = $Shell.CreateShortcut($ShortcutPath).TargetPath
    if ($existingTarget -ne $InstalledExe) {
        Fail "$ShortcutPath already exists and opens '$existingTarget'; not replacing it"
    }
}

$Work = Join-Path ([IO.Path]::GetTempPath()) ('wisko-app-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$Staged = Join-Path $Work 'Wisko'
try {
    Write-Host "==> dotnet publish (Release, self-contained, $Rid)"
    # WiskoWindowsApp: Wisko.exe, GUI subsystem (see Game\Wisko.Editor.csproj).
    & dotnet publish $Project -c Release -r $Rid --self-contained true `
        -p:WiskoWindowsApp=true -p:UseAppHost=true -p:PublishSingleFile=false -p:PublishTrimmed=false `
        @StampArguments -o $Staged
    if ($LASTEXITCODE -ne 0) { Fail 'dotnet publish failed' }

    Write-Host '==> Validate'
    # The app, the bundled .NET host and runtime, and the native libraries: windowing (GLFW), Lua, model import
    # (Assimp) and file dialogs (NFD).
    foreach ($required in $Executable, 'Wisko.dll', 'Wisko.Engine.dll', 'Wisko.runtimeconfig.json', 'Wisko.deps.json',
                          'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll',
                          'glfw3.dll', 'lua54.dll', 'Assimp64.dll', 'nfd.dll') {
        if (-not (Test-Path (Join-Path $Staged $required))) { Fail "publish output is missing $required" }
    }

    $runtimeConfig = Get-Content (Join-Path $Staged 'Wisko.runtimeconfig.json') -Raw | ConvertFrom-Json
    if (-not $runtimeConfig.runtimeOptions.PSObject.Properties['includedFrameworks']) {
        Fail 'Wisko.runtimeconfig.json does not include the .NET runtime (not self-contained)'
    }
    $RuntimeVersion = $runtimeConfig.runtimeOptions.includedFrameworks[0].version

    $exeBytes = [IO.File]::ReadAllBytes((Join-Path $Staged $Executable))
    $peHeader = [BitConverter]::ToInt32($exeBytes, 0x3C)
    if ([BitConverter]::ToUInt16($exeBytes, $peHeader + 4) -ne 0x8664) { Fail "$Executable is not x64" }
    # IMAGE_OPTIONAL_HEADER.Subsystem (offset 68): 2 = Windows GUI (no console window), 3 = console.
    if ([BitConverter]::ToUInt16($exeBytes, $peHeader + 24 + 68) -ne 2) { Fail "$Executable is not a GUI-subsystem executable" }
    if ([Text.Encoding]::ASCII.GetString($exeBytes) -match 'requireAdministrator|highestAvailable') {
        Fail "$Executable asks for administrator rights"
    }

    Add-Type -Namespace WiskoBuild -Name Shell32 -MemberDefinition @'
[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
public static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);
'@
    if ([WiskoBuild.Shell32]::ExtractIconEx((Join-Path $Staged $Executable), -1, $null, $null, 0) -lt 1) {
        Fail "$Executable has no icon"
    }

    # The runtime's configuration files must not point at this machine (absolute paths).
    foreach ($config in Get-ChildItem $Staged -Filter *.json) {
        if ((Get-Content $config.FullName -Raw) -match '[A-Za-z]:(\\\\|/)') {
            Fail "$($config.Name) contains an absolute path"
        }
    }

    # Game Export V1: the player runtime Export Game copies into every exported game, next to Wisko.exe
    # (PlayerRuntime\win-x64). Built from the same engine sources as this editor, which is checked.
    Write-Host '==> Player runtime (copied into every exported game)'
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build-player-runtime.ps1')
    if ($LASTEXITCODE -ne 0) { Fail 'building the player runtime failed (scripts\build-player-runtime.ps1)' }
    $playerRuntime = Join-Path $Dist 'PlayerRuntime\win-x64'
    if (-not (Test-Path (Join-Path $playerRuntime 'runtime-template.json'))) { Fail "the player runtime is missing ($playerRuntime)" }
    $editorEngine = (Get-FileHash (Join-Path $Staged 'Wisko.Engine.dll') -Algorithm SHA256).Hash
    $playerEngine = (Get-FileHash (Join-Path $playerRuntime 'Runtime\Wisko.Engine.dll') -Algorithm SHA256).Hash
    if ($editorEngine -ne $playerEngine) {
        Fail 'the editor and the player runtime were not built from the same engine (their Wisko.Engine.dll differ)'
    }
    $stagedRuntime = Join-Path $Staged 'PlayerRuntime'
    New-Item -ItemType Directory -Force $stagedRuntime | Out-Null
    Copy-Item -Recurse $playerRuntime $stagedRuntime
    if (-not (Test-Path (Join-Path $stagedRuntime 'win-x64\runtime-template.json'))) { Fail 'the player runtime was not copied into the app' }

    # build-info.json: what this build is (the same stamp Wisko.exe --build-info prints), without any path.
    $buildInfo = [ordered]@{
        product        = 'Wisko Engine'
        version        = $Version
        buildId        = $(if ($SourceCommit) { $BuildId } else { $null })
        commit         = $SourceCommit
        branch         = $SourceBranch
        sourceModified = $SourceModified
        builtUtc       = $BuiltUtc.ToString('yyyy-MM-ddTHH:mm:ssZ', [Globalization.CultureInfo]::InvariantCulture)
        dotnetRuntime  = $RuntimeVersion
        engineSha256   = $editorEngine
    }
    [IO.File]::WriteAllText((Join-Path $Staged 'build-info.json'), ($buildInfo | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))

    # Microsoft's Visual C++ runtime DLLs that Assimp64.dll and nfd.dll import, for the installer to place next to
    # Wisko.exe on a computer whose Windows lacks them (Wisko.iss, InstallBundledVisualCpp). They come from Visual
    # Studio's redistributable files (Microsoft.VC14x.CRT), which its license lets an application ship. They stay
    # outside the app folder: setup decides per computer, and a computer with the runtime keeps using Windows' own.
    $VcRuntimeDir = Join-Path $Dist 'VcRuntime'
    if (Test-Path $VcRuntimeDir) { Remove-Item -Recurse -Force $VcRuntimeDir }
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $crt = $null
    if (Test-Path $vswhere) {
        $crt = & $vswhere -all -products * -property installationPath | ForEach-Object {
            Get-ChildItem (Join-Path $_ 'VC\Redist\MSVC\*\x64\Microsoft.VC14*.CRT') -Directory -ErrorAction SilentlyContinue
        } | Where-Object { Test-Path (Join-Path $_.FullName 'msvcp140.dll') } |
            Sort-Object { [version](Get-Item (Join-Path $_.FullName 'msvcp140.dll')).VersionInfo.FileVersion } | Select-Object -Last 1
    }
    if ($crt) {
        New-Item -ItemType Directory -Force $VcRuntimeDir | Out-Null
        foreach ($dll in 'msvcp140.dll', 'vcruntime140.dll', 'vcruntime140_1.dll') {
            $file = Join-Path $crt.FullName $dll
            $signature = Get-AuthenticodeSignature $file
            if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') { Fail "$file is not signed by Microsoft" }
            $fileVersion = [version](Get-Item $file).VersionInfo.FileVersion
            if ($fileVersion -lt [version]'14.44') { Fail "$file is $fileVersion; Assimp64.dll and nfd.dll need 14.44 or later" }
            Copy-Item $file $VcRuntimeDir
        }
        $VcRuntimeVersion = (Get-Item (Join-Path $VcRuntimeDir 'msvcp140.dll')).VersionInfo.FileVersion
    } else {
        $VcRuntimeDir = $null
        Write-Warning 'Visual Studio''s Visual C++ redistributable files were not found: the installer will not bundle the runtime (it links to Microsoft''s download instead).'
    }

    Write-Host '==> Licenses and notices'
    Copy-Item (Join-Path $Root 'LICENSE') (Join-Path $Staged 'LICENSE.txt')
    Copy-Item (Join-Path $Root 'NOTICE') (Join-Path $Staged 'NOTICE.txt')
    Copy-Item (Join-Path $Root 'THIRD-PARTY-NOTICES.md') $Staged
    Copy-Item (Join-Path $Root 'BRANDING.md') $Staged
    # The bundled runtime's own license and notices, from the runtime pack this publish used (same version).
    $packagesListing = (& dotnet nuget locals global-packages --list | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $packagesListing -notmatch 'global-packages:\s*(.+)$') { Fail 'could not find the NuGet packages folder' }
    $runtimePack = Join-Path $Matches[1].Trim() "microsoft.netcore.app.runtime.$Rid\$RuntimeVersion"
    $dotnetLicenses = Join-Path $Staged 'licenses\dotnet'
    New-Item -ItemType Directory -Force $dotnetLicenses | Out-Null
    foreach ($file in 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT') {
        $source = Join-Path $runtimePack $file
        if (-not (Test-Path $source)) { Fail ".NET runtime pack $RuntimeVersion has no $file ($runtimePack)" }
        Copy-Item $source $dotnetLicenses
    }

    # Workspace V1: the built-in project templates, made by the test runner from the example projects (each model with
    # its credits and licences: CC BY 4.0 requires the attribution).
    Write-Host '==> Project templates (made by the test runner)'
    $ExampleProjects = Join-Path $Work 'Examples'
    New-Item -ItemType Directory -Force $ExampleProjects | Out-Null
    $tests = Join-Path $Root 'Tests\Wisko.Tests\Wisko.Tests.csproj'
    & dotnet build $tests -c Release -nologo -v q
    if ($LASTEXITCODE -ne 0) { Fail 'building the test runner (it makes the templates) failed' }
    $runner = (& dotnet msbuild $tests -p:Configuration=Release -getProperty:TargetPath | Out-String).Trim()
    foreach ($maker in '--make-demo', '--make-v5-demo', '--make-anim-demo', '--make-graphics-demo', '--make-release-demo', '--make-lua-gui-demo') {
        & dotnet $runner $maker $ExampleProjects
        if ($LASTEXITCODE -ne 0) { Fail "the test runner could not make an example project ($maker)" }
    }

    $animationModels = Join-Path $Root 'examples\animation-demo\Models'
    $graphicsModels = Join-Path $Root 'examples\graphics-demo\Models'
    $credits = @{
        'Animation Demo'            = @(@{ From = $animationModels; Name = 'CREDITS.md' })
        'Gameplay Systems Showcase' = @(@{ From = $animationModels; Name = 'CREDITS.md' })
        'Graphics Showcase'         = @(@{ From = $graphicsModels; Name = 'CREDITS.md' }, @{ From = $animationModels; Name = 'CREDITS-animation-models.md' })
    }
    foreach ($project in Get-ChildItem -Directory $ExampleProjects) {
        $models = Join-Path $project.FullName 'Assets\Models'
        if (-not (Test-Path $models)) { continue }
        if (-not $credits.ContainsKey($project.Name)) { Fail "example project '$($project.Name)' has models but no credits are known for it" }
        foreach ($credit in $credits[$project.Name]) { Copy-Item (Join-Path $credit.From 'CREDITS.md') (Join-Path $models $credit.Name) }
        if (Test-Path (Join-Path $models 'animation_with_skeleton')) {
            Copy-Item (Join-Path $animationModels 'AnimationWithSkeletonFbx\LICENSE-assimp.txt') (Join-Path $models 'animation_with_skeleton')
        }
        if (Test-Path (Join-Path $models 'Fox')) { Copy-Item (Join-Path $animationModels 'Fox\LICENSE.md') (Join-Path $models 'Fox') }
    }

    $templates = Join-Path $Staged 'Templates'
    & dotnet $runner --make-templates $ExampleProjects $templates
    if ($LASTEXITCODE -ne 0) { Fail 'the test runner could not make the project templates (--make-templates)' }
    foreach ($template in Get-ChildItem -Directory $templates) {
        if (-not (Test-Path (Join-Path $template.FullName 'template.json'))) { Fail "the template '$($template.Name)' has no template.json" }
        $models = Join-Path $template.FullName 'Assets\Models'
        if ((Test-Path $models) -and -not (Get-ChildItem $models -Filter 'CREDITS*.md')) { Fail "the template '$($template.Name)' has models without their credits" }
        # A template is shipped to everyone: no saves, editor state, export settings or path of this computer.
        foreach ($file in Get-ChildItem -Recurse -File $template.FullName) {
            if ($file.Name -eq 'ExportSettings.json' -or $file.FullName -match '\\(Saves|\.wisko[^\\]*)\\') { Fail "the template '$($template.Name)' carries $($file.Name)" }
            if ($file.Extension -in '.json', '.lua', '.md' -and ((Get-Content -Raw -LiteralPath $file.FullName) -match ('(?i)' + [Regex]::Escape($env:USERPROFILE) + '|' + [Regex]::Escape($env:USERPROFILE.Replace('\', '\\'))))) {
                Fail "the template file $($file.FullName) names this computer's user folder"
            }
        }
    }
    Write-Host ('    {0}' -f ((Get-ChildItem -Directory $templates | ForEach-Object Name) -join ', '))

    New-Item -ItemType Directory -Force $Dist | Out-Null
    Copy-App $Staged $FinalApp
}
finally {
    if (Test-Path $Work) { Remove-Item -Recurse -Force $Work }
}

if ($Install) {
    Write-Host "==> Install for this user: $InstallDir"
    New-Item -ItemType Directory -Force (Split-Path $InstallDir) | Out-Null
    Copy-App $FinalApp $InstallDir

    $shortcut = $Shell.CreateShortcut($ShortcutPath)
    $shortcut.TargetPath = $InstalledExe
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.IconLocation = "$InstalledExe,0"
    $shortcut.Description = 'Wisko game engine editor'
    $shortcut.Save()
    Write-Host "==> Desktop shortcut: $ShortcutPath"
}

if ($Package) {
    $PackageWork = Join-Path ([IO.Path]::GetTempPath()) ('wisko-package-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
    New-Item -ItemType Directory -Force $PackageWork | Out-Null
    try {
        # Earlier builds made dist\Examples for the installer's example copy; the templates in the app replace it.
        $oldExamples = Join-Path $Dist 'Examples'
        if (Test-Path $oldExamples) { Remove-Item -Recurse -Force $oldExamples }

        Write-Host '==> Portable zip'
        # The app folder (its Templates\ included: the Hub offers them).
        $zipRoot = Join-Path $PackageWork 'zip\Wisko'
        New-Item -ItemType Directory -Force (Split-Path $zipRoot) | Out-Null
        Copy-Item -Recurse $FinalApp $zipRoot
        $PortableZip = Join-Path $Dist "Wisko-$Version-win-x64-portable.zip"
        if (Test-Path $PortableZip) { Remove-Item -Force $PortableZip }
        # Entries are written one by one: Windows PowerShell's ZipFile.CreateFromDirectory stores backslashes, but zip
        # entry names use forward slashes.
        Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
        $zipBase = Split-Path $zipRoot
        $zipStream = [IO.File]::Open($PortableZip, [IO.FileMode]::CreateNew)
        $archive = New-Object IO.Compression.ZipArchive($zipStream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in Get-ChildItem -Recurse -File $zipRoot) {
                $entryName = $file.FullName.Substring($zipBase.Length + 1).Replace('\', '/')
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entryName, [IO.Compression.CompressionLevel]::Optimal)
            }
        }
        finally {
            $archive.Dispose()
            $zipStream.Dispose()
        }

        Write-Host '==> Installer (Inno Setup 6)'
        $iscc = $null
        if ($InnoCompiler) {
            if (-not (Test-Path $InnoCompiler)) { Fail "-InnoCompiler: $InnoCompiler does not exist" }
            $iscc = $InnoCompiler
        } else {
            $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
                      "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
        }

        $Installer = Join-Path $Dist "Wisko-$Version-win-x64-setup.exe"
        if ($iscc) {
            if (Test-Path $Installer) { Remove-Item -Force $Installer }
            & $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$FinalApp" "/DOutputDir=$Dist" `
                "/DIconFile=$(Join-Path $Root 'branding\AppIcon\Wisko-AppIcon.ico')" `
                "/DWizardImages=$(Join-Path $Root 'branding\Installer\Wisko-WizardImage-*.png')" `
                "/DWizardSmallImages=$(Join-Path $Root 'branding\Installer\Wisko-WizardSmallImage-*.png')" `
                $(if ($VcRuntimeDir) { "/DVcRuntimeDir=$VcRuntimeDir" } else { '/DNoBundledVcRuntime' }) `
                (Join-Path $Root 'packaging\windows\Wisko.iss')
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path $Installer)) { Fail 'Inno Setup could not build the installer' }
        } else {
            $Installer = $null
            Write-Warning 'Inno Setup 6 (ISCC.exe) was not found: the installer was not built (the portable zip was).'
        }
    }
    finally {
        if (Test-Path $PackageWork) { Remove-Item -Recurse -Force $PackageWork }
    }
}

$files = @(Get-ChildItem -Recurse -File $FinalApp)
$megabytes = ($files | Measure-Object Length -Sum).Sum / 1MB
Write-Host ''
Write-Host "Built: dist\Wisko\$Executable"
Write-Host ('  version {0}, .NET {1} included, {2} files, {3:N0} MB' -f $Version, $RuntimeVersion, $files.Count, $megabytes)
Write-Host ('  templates: {0}' -f ((Get-ChildItem -Directory (Join-Path $FinalApp 'Templates') | ForEach-Object Name) -join ', '))
if ($SourceCommit) { Write-Host "  build $BuildId, source $SourceCommit ($SourceBranch), uncommitted changes: $SourceModified" }
if ($Install) {
    Write-Host "Installed: $InstalledExe (desktop shortcut: Wisko)"
}
if ($Package) {
    Write-Host ('Portable zip: dist\{0} ({1:N0} MB)' -f (Split-Path -Leaf $PortableZip), ((Get-Item $PortableZip).Length / 1MB))
    if ($Installer) { Write-Host ('Installer: dist\{0} ({1:N0} MB)' -f (Split-Path -Leaf $Installer), ((Get-Item $Installer).Length / 1MB)) }
    if ($Installer) { Write-Host $(if ($VcRuntimeDir) { "  bundles the Visual C++ runtime $VcRuntimeVersion (setup installs it only where Windows lacks 14.44 or later)" } else { '  does NOT bundle the Visual C++ runtime' }) }
}
