# Known limitations of Wisko 1.0.0

Wisko 1.0.0 is tested extensively, but it is not free of bugs. These are the limitations we know about. Please report
others as [issues](https://github.com/MrWisko/Wisko-Engine/issues).

## Platform and installation

- **Windows only.** Windows 11 (64-bit) is tested. Windows 10 version 1809 or later is accepted but not tested.
  Linux is not supported.
- **macOS development is temporarily suspended** while Windows is prioritized. The macOS code stays in the repository,
  but there is no macOS download for 1.0.0 (see [macOS](macos.md)).
- **The installer is not code-signed.** Windows SmartScreen may warn about it; compare its SHA-256 checksum with the
  one published with the release. On Windows 11 PCs with **Smart App Control** turned on, Windows blocks unsigned apps
  and offers no exception for a single app, so Wisko cannot be installed there until it is signed. We do not recommend
  turning Smart App Control off.
- **The portable folder has no Visual C++ runtime.** The installer adds it when Windows lacks it. A copy of Wisko's
  folder taken to another PC needs the Microsoft Visual C++ Redistributable (x64) there for model import and file
  dialogs; Wisko says so when it is missing.
- **OpenGL 3.3** is required. Graphics drivers that do not provide it cannot run Wisko.

## Editor

- **Camera rotation needs a mouse:** you look around by holding the right mouse button. Mouse-free camera rotation
  will come in a future update.
- **GUI editor:** one element at a time (no multi-select or group alignment), no snapping guides, no arrow-key nudging,
  pictures by path only, three built-in fonts. See [GUI editor](gui.md#limitations-in-this-version).
- **Game text boxes** have no text selection, undo or IME composition window.

## Scripting

- **Lua limits:** each callback has an instruction budget and all scripts share a 256 MB memory limit
  ([Lua limits](lua-limits.md)). Calls to `table.insert`, `table.remove` and `table.move` count towards the budget:
  about 2,000,000 appends fit in one callback.
- **Plain text search on huge strings:** `string.find` with plain matching (or a pattern without special characters)
  on strings of several megabytes, built on purpose, can stall Play for a long time.
- **No networking:** chat and everything else are local only.

## Projects and export

- **Scene entries Wisko cannot read** (for example from a newer version of Wisko) are skipped. The editor warns when
  it opens such a project and keeps the original scene file aside, but `Wisko.exe --export` from the command line does
  not warn, and the exported game skips them too. Opening such a project repeatedly without saving keeps one more copy
  of the original each time.
- **Copied projects keep their export folder.** A project copied by hand to another workspace still exports to the
  folder it was set to, if that was a full path. Wisko asks before replacing an earlier export.
- **Imported models need a collider** to take part in physics: the Default collider is not simulated
  ([Physics](physics.md)).
- More limits of exporting: [Exporting a game](export.md#limits-of-this-version).

## Safety

Open projects only from people you trust: their scripts run on your computer, and their model and image files are
decoded by third-party libraries. See [SECURITY.md](../SECURITY.md).
