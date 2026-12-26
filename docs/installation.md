# Installation

## System requirements

| | |
|---|---|
| Operating system | Windows 11, 64-bit. Windows 10 version 1809 or later is accepted but not tested. |
| Graphics | A graphics card and driver with OpenGL 3.3 |
| Disk | About 210 MB for Wisko, plus room for your projects and exports |
| Visual C++ runtime | Included. Model import and file dialogs need Microsoft's Visual C++ runtime 14.44 or later; if Windows lacks it, setup puts Microsoft's runtime files in Wisko's folder (no administrator rights needed). |

Wisko includes its own .NET runtime: you do not need to install .NET. Linux is not supported, and there is no macOS
download for 1.0.0 (see [macOS](macos.md)).

## Install with the installer

1. Download `Wisko-1.0.0-win-x64-setup.exe` from the [1.0.0 release](https://github.com/MrWisko/Wisko-Engine/releases/tag/v1.0.0).
2. Optionally, check it: in PowerShell, `Get-FileHash .\Wisko-1.0.0-win-x64-setup.exe` must print the SHA-256 listed
   with the release.
3. Run it. Wisko installs for your account only (in `%LOCALAPPDATA%\Programs\Wisko`), adds a Start menu entry, and
   needs no administrator rights.

The installer is not code-signed yet, so Windows SmartScreen may show a warning for it. Download it only from the
official release page and compare its checksum. On Windows 11 PCs with Smart App Control turned on, Windows blocks
unsigned apps, so Wisko cannot be installed there yet (see [Known limitations](known-limitations.md)).

## Install with PowerShell

This downloads the installer from the official release over HTTPS, checks it against the checksum published with the
release, and starts it only if they match. It needs no package manager, no administrator rights and no change to your
security settings.

```powershell
& { $url = 'https://github.com/MrWisko/Wisko-Engine/releases/download/v1.0.0/Wisko-1.0.0-win-x64-setup.exe'
    $file = "$env:TEMP\Wisko-1.0.0-win-x64-setup.exe"; $web = New-Object Net.WebClient
    try { $web.DownloadFile($url, $file)
          if ((Get-FileHash $file).Hash -ne $web.DownloadString("$url.sha256").Split()[0]) { throw 'the checksum does not match' }
          Start-Process $file }
    catch { Remove-Item $file -ErrorAction SilentlyContinue; Write-Error "Wisko was not installed: $_" } }
```

If the download fails or the checksum does not match, nothing is started and the downloaded file is removed.

## First start

Wisko asks where your **workspace** goes: the folder for your projects, assets, exports and backups. See
[Getting started](getting-started.md) and [Workspaces and projects](workspaces-and-projects.md).

## Upgrading from 0.1.0

Run the 1.0.0 installer. It replaces Wisko 0.1.0 in the same folder. Your projects are not touched: on first start,
Wisko offers your existing projects folder as the workspace, and choosing it keeps every project where it is.

Setup and the uninstaller refuse to continue while Wisko is running, so unsaved work is never lost to an update.

## Uninstalling

Use **Settings > Apps > Installed apps > Wisko > Uninstall**. This removes the program only. Your workspace, projects,
saves, assets, exported games and backups stay where they are.
