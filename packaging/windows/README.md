# Windows packaging

Wisko for Windows ships as an installer (`Wisko-<version>-win-x64-setup.exe`, Inno Setup 6) and a portable zip
(`Wisko-<version>-win-x64-portable.zip`). Both hold the same app folder: `Wisko.exe` with the .NET runtime included
(self-contained, x64), its native libraries, the licenses, and the built-in project templates in `Templates\`.

## Building

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-windows-app.ps1 -Package
```

This publishes `dist\Wisko` (every build, also without `-Package`, makes the built-in project templates in
`dist\Wisko\Templates` with the test runner, each with its models' credits and licenses), writes the portable zip and,
when Inno Setup 6 is installed, compiles
[Wisko.iss](Wisko.iss) into the installer. Without Inno Setup the zip is still made and the script says the installer
was skipped; `-InnoCompiler <path to ISCC.exe>` names a compiler in another place. Needs the .NET SDK (see
`global.json`) and nothing else.

The version is the `<Version>` of `Game\Wisko.Editor.csproj`; product, company and copyright come from
`Directory.Build.props`, so `Wisko.exe`'s properties and the installer show the same.

## What is in the app folder

| | |
|---|---|
| `Wisko.exe`, `*.dll`, `Wisko.runtimeconfig.json`, `Wisko.deps.json` | the editor and the .NET 10 runtime |
| `glfw3.dll`, `lua54.dll`, `Assimp64.dll`, `nfd.dll` | windows, Lua, model import, file dialogs |
| `LICENSE.txt`, `NOTICE.txt`, `THIRD-PARTY-NOTICES.md`, `BRANDING.md` | Wisko's license and notices |
| `licenses\dotnet\` | the .NET runtime's license and third-party notices, from the runtime pack the build used |
| `Templates\` | Workspace V1: the built-in project templates the Hub offers (New World > More Templates): Empty 3D, 3D Exploration, Lua Gameplay, GUI and Lua, Physics Playground, and the example projects; each a project folder with `template.json`, without saves, editor state or export settings. Replaced whole by every update; a developer's own templates live in their workspace |
| `PlayerRuntime\win-x64\` | Game Export V1: the self-contained player runtime Export Game copies into every exported game (no file dialogs, no Assimp, no Visual C++ runtime needed by players); built by `scripts\build-player-runtime.ps1` from the same engine as the editor (the build checks it) |

`Assimp64.dll` and `nfd.dll` need the Microsoft Visual C++ Redistributable (x64), version 14.44 or later, which Wisko
does not include ([NATIVE-LIBRARIES.md](NATIVE-LIBRARIES.md), option 1). Nothing downloads or installs it silently:

- **Setup** checks `vcruntime140.dll`, `vcruntime140_1.dll` and `msvcp140.dll` in Windows' system folder. When one is
  missing or older than 14.44, the finished page asks whether to open Microsoft's link,
  https://aka.ms/vc14/vc_redist.x64.exe. A silent install only writes it to the setup log.
- **Wisko itself** (installed or portable zip) makes the same check at start, logs it (`[Startup] Visual C++
  runtime: ...`), and explains it once with the same offer. Import and file dialogs then say why they cannot work
  instead of failing; everything else works. Model import is also refused with a runtime older than 14.44.

Exported games do not need the Visual C++ runtime: the player runtime has neither library (see
`docs\game-export-v1\WISKO-STANDALONE-RUNTIME-ARCHITECTURE.md`). Making a game's installer from Export Game needs
Inno Setup 6 on the developer's computer (as building Wisko's own installer does); players need nothing.

Test it on a clean computer (below, and CLEAN-MACHINE-TESTING.md tests T2 to T7). `/DInstallerTestNoVcRuntime`
(with `/DInstallerTest`) builds a test setup that acts as if the runtime were missing.

## Windows versions

**Wisko 0.1.0 supports Windows 11**, the only version tested. Windows 10 version 1809 or later is not blocked: the
installer accepts it (`MinVersion=10.0.17763`) and Wisko does not check the Windows version. But it is **not verified**
and not advertised as supported until it has been tested on a suitable installation. Microsoft no longer offers a
Windows 10 evaluation, so that test needs a licensed Windows 10 image. What sets the floor:

- **.NET 10** lists Windows 11 and, of Windows 10, only the Enterprise LTSC and IoT editions (1607, 1809, 21H2) as
  supported; Windows 10 22H2 (Home, Pro) is out of Microsoft's support and not on that list.
- **The native libraries' headers** ask for nothing newer than Windows 7, and they import no Windows API sets beyond the
  Universal C runtime, which is part of Windows 10 and 11.
- **Wisko** needs an OpenGL 3.3 driver.

## The installer

- **Per user by default**: `%LOCALAPPDATA%\Programs\Wisko`, no administrator rights. "Install for all users" on the
  first page installs to `Program Files\Wisko` (administrator).
- **Start menu** entry "Wisko"; a **desktop shortcut** only when the task is chosen (off by default).
- **No projects are copied anywhere** (Workspace V1). The example projects are built-in templates in `{app}\Templates`;
  Wisko asks where the developer's workspace goes when it first starts and never puts it in a synchronized folder
  (OneDrive, iCloud) unless the developer chooses one. Earlier versions' setups copied the examples into
  `%USERPROFILE%\Documents\Wisko\Projects` (a task that is gone); those copies stay the developer's projects.
- **Upgrades**: a newer installer (same AppId) installs over the previous version in the same folder and first removes
  the previous version's program files, so nothing outdated stays behind. It only removes files in a folder that
  already held `Wisko.exe` when setup started.
- **Uninstall** (Settings > Apps, or the uninstaller in the app folder) removes the app folder only. Workspaces and
  everything in them (projects, reusable assets, exports, backups, the developer's templates), the Hub's History, and
  `%LOCALAPPDATA%\Wisko` (preferences, the workspace choice, logs) stay.
- **A running Wisko is never closed by setup** (it may hold unsaved work): while `Wisko.exe` in the folder runs, setup
  and the uninstaller stop before changing anything and say why; close Wisko and run them again.
- **Development versions** (a pre-release label, such as `1.0.0-dev`) build an installer too:
  `Wisko-1.0.0-dev-win-x64-setup.exe`. Windows' numeric file version leaves the label out (`1.0.0.0`); the Apps list,
  the setup's product version and the file name keep the full version. A development version **never replaces an
  installed release** of Wisko: it refuses before any page and changes nothing, as `build-windows-app.ps1 -Install`
  does. It installs on a computer without a release, or over another development version, and a later release
  installs over it as an ordinary upgrade. A release version builds exactly as before.
- Not code-signed yet: Windows SmartScreen warns about the downloaded file ("Windows protected your PC" > More info >
  Run anyway).

The icons and images are the branding files: setup uses `branding\AppIcon\Wisko-AppIcon.ico`, the shortcuts and Apps
list use `Wisko.exe`'s own icon (the same file, through `Game\Wisko.Editor.csproj`), and the wizard shows the golden W
on black from `branding\Installer` (the large image on the Finished page, the small one at the top right of the other
pages; one file per display scaling).

## The portable zip

Unzip anywhere and start `Wisko\Wisko.exe`; nothing is installed and nothing outside the folder is written except
the workspace the developer chooses at the first start and `%LOCALAPPDATA%\Wisko` (as with the installer). The example
projects are in the Hub's New World > More Templates. `--workspace <folder>` uses another workspace for one session;
`--projects <folder>` still opens a bare projects folder, as before.

## Testing the installer

**On a development computer**, test only an isolated test build: it has its own AppId and the name "Wisko Installer
Test" (its own shortcuts and Apps entry). Install it silently into a scratch folder, so a real Wisko, its shortcut and
the projects are never touched (run it from PowerShell, not Git Bash, which rewrites `/SWITCH` arguments):

```powershell
ISCC.exe /DInstallerTest=1 /DAppVersion=0.1.0 /DSourceDir=dist\Wisko `
    /DOutputDir=C:\scratch\out /DIconFile=branding\AppIcon\Wisko-AppIcon.ico `
    /DWizardImages=branding\Installer\Wisko-WizardImage-*.png /DWizardSmallImages=branding\Installer\Wisko-WizardSmallImage-*.png `
    packaging\windows\Wisko.iss
C:\scratch\out\Wisko-0.1.0-win-x64-setup-INSTALLER-TEST.exe /VERYSILENT /SUPPRESSMSGBOXES /CURRENTUSER /DIR=C:\scratch\app
```

An isolated test build of a development version (`/DInstallerTest=1 /DAppVersion=1.0.0-dev`) behaves as the real
one, with the test build's own AppId: install it, install a newer build over it (an update), check that an installed
test build with a release version (`/DAppVersion=1.0.0`) is not replaced by it, then uninstall. A workspace kept next
to the scratch app folder must come through every step unchanged.

**On a clean computer or virtual machine** (no .NET SDK, no Visual Studio, no Visual C++ runtime), test the release
installer itself:

| # | Test | Expected |
|---|---|---|
| 1 | Run setup with the defaults | Installed in `%LOCALAPPDATA%\Programs\Wisko` with `Templates\`; Start menu entry; no desktop shortcut; nothing written in Documents; Wisko starts from the last page |
| 2 | Start Wisko from the Start menu | The Hub asks where the workspace goes (a local folder, not OneDrive); Create Workspace makes its nine folders; the log `%LOCALAPPDATA%\Wisko\Logs\Wisko.log` has `[Startup] First frame` and no errors |
| 3 | New World > More Templates: make a project from each template and press Play | Every template makes its own project and plays; the Lua Gameplay template bakes its navigation; no script faults |
| 4 | Import a model (the toolbar's Import) | The file dialog opens and the model imports (Assimp and nfd; fails without the Visual C++ runtime) |
| 5 | Make, save and reopen a project | Saved files in the project folder; `.wisko` hidden; reopens unchanged |
| 6 | Run setup again with the desktop task | Same folder (no folder page); desktop shortcut appears; projects and History unchanged |
| 7 | Change a project made from a template, then run setup again | The project is left exactly as it was; the templates are the new version's |
| 8 | Upgrade with a newer build (version raised) | Installed over the old one; old program files gone; projects, History, preferences unchanged |
| 9 | Run setup, and then the uninstaller, while Wisko is open with unsaved changes | Both refuse before changing anything and say Wisko is running; Wisko keeps running with its changes |
| 10 | Uninstall | App folder and Start menu entry gone; the workspace (projects, assets, exports, backups) and `%LOCALAPPDATA%\Wisko` still there |
| 11 | "Install for all users" (administrator) | Installed in `Program Files\Wisko`; Start menu entry for all users; uninstalls cleanly |
| 12 | Silent install `setup.exe /VERYSILENT /SUPPRESSMSGBOXES` and `unins000.exe /VERYSILENT` | Same results as 1 and 10 without any window |
| 13 | Portable zip on a clean computer | Unzips, starts, asks for a workspace, plays a project made from a template |
| 14 | Windows 10 (1809 or later), on a suitable licensed installation | As 1 to 5; needed before Windows 10 may be called supported |

Setup writes a log (`Setup Log <date>.txt` in `%TEMP%`).
