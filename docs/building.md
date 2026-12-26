# Building from source

This page is for developers. To use Wisko, [install a release](installation.md) instead.

## Requirements

- The [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), version 10.0.402 or a later 10.0 SDK
  (`global.json`).
- Windows with a graphics driver that provides OpenGL 3.3.
- For the installer: [Inno Setup 6](https://jrsoftware.org/isinfo.php).

## Build and run

```sh
dotnet build Wisko.sln
dotnet run --project Game
```

Command-line options: `--workspace <folder>` opens a workspace for one session, and `--renderer=opengl` or
`--renderer=bgfx` picks the rendering backend.

## Packages

From PowerShell (your execution policy must allow local scripts):

```powershell
.\scripts\build-windows-app.ps1 -Package
```

This builds the app folder, a portable ZIP and, with Inno Setup 6, the installer in `dist\`. Before exporting games
from a build, the game runtime must come from the same engine code: the package build makes it, and
`scripts\build-player-runtime.ps1` rebuilds it alone. See [windows.md](windows.md) and
[packaging/windows/README.md](../packaging/windows/README.md).

## Tests

```sh
dotnet run --project Tests/Wisko.Tests                   # the headless suite
dotnet run --project Tests/Wisko.Tests -- --gui-smoke     # the real editor, driven by scripts (keep the computer idle)
```

See [Tests/Wisko.Tests/README.md](../Tests/Wisko.Tests/README.md).

## macOS

macOS development is temporarily suspended. The macOS code, the bgfx/Metal renderer and `scripts/build-macos-app.sh`
are kept in the repository; see [macOS](macos.md).
