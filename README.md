<p align="center">
  <img src="branding/Master/Wisko-Master-Transparent.png" alt="The golden W logo of Wisko Engine" width="128">
</p>

<h1 align="center">Wisko Engine</h1>

<p align="center">
  A free, open-source 3D game engine and editor for Windows.<br>
  Build worlds from parts and models, script them in Lua, press Play, and export a standalone game.
</p>

<p align="center">
  <a href="https://github.com/MrWisko/Wisko-Engine/releases/download/v1.0.0/Wisko-1.0.0-win-x64-setup.exe"><b>Download Wisko 1.0.0 for Windows</b></a>
  &nbsp;·&nbsp;
  <a href="docs/README.md">Documentation</a>
  &nbsp;·&nbsp;
  <a href="https://github.com/MrWisko/Wisko-Engine/releases/latest">Release notes</a>
</p>

<p align="center">
  <img src="Engine/Assets/TemplatePreviews/Testing@3x.png" alt="A Wisko world: three coloured cubes on a grey ground under a blue sky" width="420">
  <img src="Engine/Assets/TemplatePreviews/Classic@3x.png" alt="A Wisko world: an empty baseplate under a blue sky" width="420">
</p>

## Install

### Download installer

Download [Wisko-1.0.0-win-x64-setup.exe](https://github.com/MrWisko/Wisko-Engine/releases/download/v1.0.0/Wisko-1.0.0-win-x64-setup.exe)
and run it. It installs for your account only and needs no administrator rights. Its SHA-256 checksum is published
with the [release](https://github.com/MrWisko/Wisko-Engine/releases/tag/v1.0.0).

### Install via PowerShell

Downloads the installer from the official release, checks it against the release's SHA-256 checksum, and starts it
only if they match:

```powershell
& { $url = 'https://github.com/MrWisko/Wisko-Engine/releases/download/v1.0.0/Wisko-1.0.0-win-x64-setup.exe'
    $file = "$env:TEMP\Wisko-1.0.0-win-x64-setup.exe"; $web = New-Object Net.WebClient
    try { $web.DownloadFile($url, $file)
          if ((Get-FileHash $file).Hash -ne $web.DownloadString("$url.sha256").Split()[0]) { throw 'the checksum does not match' }
          Start-Process $file }
    catch { Remove-Item $file -ErrorAction SilentlyContinue; Write-Error "Wisko was not installed: $_" } }
```

More options, upgrading from 0.1.0 and uninstalling: [Installation](docs/installation.md).

## What you can build

- **Editor.** Parts, imported models (glTF/GLB, FBX, OBJ), move, rotate and resize tools, groups, undo and redo,
  eight project templates.
- **Lua scripting.** Lua 5.4 in a sandbox, with an API for movement, cameras, input, physics, GUI, animation, audio,
  navigation, saved games and more.
- **GUI.** A visual editor for menus, HUDs and dialogs, scriptable from Lua.
- **Graphics.** Physically based materials, lights, shadows, HDR, bloom and ambient occlusion, from Low to Ultra.
- **Physics.** Gravity, collisions, triggers, forces and joints (BepuPhysics).
- **Animation, audio and particles.** Skinned models with blended clips, WAV, OGG and MP3 sound, particle effects.
- **Export.** A standalone Windows game (folder, ZIP or installer) that needs no Wisko or .NET to run.
- **Safe projects.** Atomic saves, recovery after an interrupted save, and checked project backups.

## System requirements

- Windows 11, 64-bit. Windows 10 version 1809 or later is accepted but not tested.
- A graphics card and driver with OpenGL 3.3.
- Nothing else to install: Wisko includes its .NET runtime, and setup adds Microsoft's Visual C++ runtime if Windows
  lacks it.

## Documentation

[Getting started](docs/getting-started.md) · [Workspaces and projects](docs/workspaces-and-projects.md) ·
[Editor](docs/editor.md) · [Lua API](docs/lua-api.md) · [GUI](docs/gui.md) · [Graphics](docs/graphics.md) ·
[Exporting a game](docs/export.md) · [All documentation](docs/README.md)

## Status

- **Windows** is the supported platform for 1.0.0.
- **macOS** development is temporarily suspended while Windows is prioritized. The macOS code stays in this repository,
  automatic macOS builds are paused, and there is no macOS download for 1.0.0.
- The installer is **not code-signed** yet: Windows may warn about it, and blocks it where Smart App Control is on.
- See the [known limitations](docs/known-limitations.md).

## Contributing

Bug reports, fixes and examples are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md). Report security problems privately
as described in [SECURITY.md](SECURITY.md). To build Wisko yourself, see [Building from source](docs/building.md).

## License

Wisko Engine is licensed under the [Apache License 2.0](LICENSE). Third-party libraries, fonts and models keep their
own licenses ([THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)). The Wisko name and logo are not covered by the
Apache License ([BRANDING.md](BRANDING.md)).
