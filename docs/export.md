# Exporting a game

Export Game turns a Wisko project into a Windows game that anyone can play: no Wisko, no .NET and no other software to
install. You get a game folder, and optionally a ZIP and an installer.

## Before you export

- **Save the project.** The export uses the project as it was last saved. With unsaved changes, Export Game asks:
  *Save and Export*, *Export Last Save* or *Cancel*.
- **Play it in Wisko first.** The exported game runs the same engine as Play: what works in Play works in the game.
- **For an installer:** install [Inno Setup 6](https://jrsoftware.org/isinfo.php) (free). Without it, Wisko still makes
  the game folder and the ZIP, and the Installer option says "needs Inno Setup 6".

## Opening the Export Game window

**Project › Export Game…** (not while playing). The window has four tabs. Changes are saved at once in the project's
`ExportSettings.json`, so every later export reuses them.

### Game

| Setting | Meaning |
|---|---|
| Name | the game's name: window title, Start menu, Apps list, installer |
| Executable | the file players start (`MyGame.exe`): up to 64 of the letters A–Z, digits, spaces, `-` `_` `.` `(` `)`; not starting or ending with a space or dot; not a name Windows reserves (`CON`, `NUL`, …) |
| Version | `1.0.0`, `1.2.0.5` or `1.0.0-beta`; shown in the file's properties and the Apps list |
| Publisher, Description, Copyright | shown in the executable's properties and by the installer; optional |
| Icon | a PNG inside the project (Wisko copies one from elsewhere into `Assets/Export`); square, at least 256×256 or Explorer shows it blurry (a warning); made into the executable's and the installer's icon |
| Platform | Windows x64 (the only target in this version) |

The **Game ID** shown under the identity (for example `my-game-1a2b3c4d`) is made once and kept. Players' saves are
filed under it, so they carry over to every later version. Renaming the game does not change it.

### Display

| Setting | Meaning |
|---|---|
| Starts | Windowed, Borderless or Fullscreen |
| Window size | the window's size when windowed |
| Resizable, F11 fullscreen | whether players may resize the window and switch with F11 or Alt+Enter |
| VSync, Frame limit, Quality | frame pacing and the graphics quality (*Project* uses the project's own graphics settings) |
| Remember | the game remembers the player's own window choices |
| Window title, Loading screen, Splash image and time | what players see while the game starts |
| Show cursor, Capture cursor, Pause unfocused | mouse and focus behaviour |

### Build

| Setting | Meaning |
|---|---|
| Build | **Release** for players. **Development** also shows script messages and the statistics overlay (F3): for testers |
| Detailed log | more detail in the player's log file |
| Export folder | where the exports go; must not be inside the project |
| ZIP archive | also make `<Game>-<version>-windows-x64.zip` (one folder inside; good for itch.io) |
| Installer | also make `<Game>-<version>-windows-x64-setup.exe` (needs Inno Setup 6) |
| Desktop icon | whether the installer's "desktop shortcut" box starts ticked (players can change it) |
| Assets | **All** (safe: every file in Assets) or **Used only** (leaves out files nothing refers to; each one is listed) |
| Leave out | folders or files of Assets never to package, such as `Assets/Dev` |
| Source models | also ship the original model files (not needed: the game uses Wisko's cooked models) |
| Licence file | your game's own licence, copied into the game's `Licenses` folder |

### Export

| Button | What it does |
|---|---|
| **Validate Project** | runs every check without writing anything. Errors are shown in red and must be fixed; warnings and notes say what to look at. Also shows the estimated size |
| **Export Game** | validates, then builds the game. The window shows the progress; the editor stays usable, and you may close the window (the export carries on and reports when done) |
| **Cancel Export** | stops the export; the export folder is left exactly as it was |
| **Open Export Folder**, **Launch Exported Game**, **View Export Report** | after an export |

If the export folder already holds an earlier export of this game, Wisko asks before replacing it. The earlier export
stays in place until the new one is complete and checked. A folder of the same name that Wisko did not make is never
replaced.

## What you get

```
Exports\
  MyGame\                              the game: give players this folder (or the ZIP or installer)
    MyGame.exe
    Runtime\  Content\  Licenses\
  MyGame-1.0.0-windows-x64.zip
  MyGame-1.0.0-windows-x64-setup.exe
  Export Reports\MyGame 1.0.0 <date> <time>.txt / .json
```

- **Folder or ZIP**: players unpack it anywhere and start `MyGame.exe`. Nothing to install.
- **Installer**: installs for the current Windows user only, with no administrator rights
  (`%LOCALAPPDATA%\Programs\MyGame`). It adds a Start menu shortcut, an optional desktop shortcut and an entry in
  Settings › Apps to uninstall. Running a newer installer updates the game. While the game is running, the installer
  and uninstaller ask the player to close it first.

### Where players' saves go

`%LOCALAPPDATA%\Wisko Games\<Game ID>\Saves` (settings and logs next to it). Not in the game folder. Saves survive
updates, reinstalls and uninstalls. Your own saves from Play in the editor are never packaged.

### Telling a player where the log is

If a player reports a problem, ask for `%LOCALAPPDATA%\Wisko Games\<Game ID>\Logs\game.log` (and
`game.previous.log` for the run before).

## Scripts and exported games

Lua scripts behave as in Play. They can tell where they run:

```lua
if Game.IsExported then
  print(Game.Name .. " " .. Game.Version)
end
-- a Quit button:
Game.Quit()      -- in an exported game: quits; in the editor: leaves Play
```

Escape belongs to the game in an exported game (it does not quit). Give players a way to quit (a menu button calling
`Game.Quit()`); closing the window always quits.

Files a script names at run time (`"Assets/Sounds/" .. name .. ".wav"`) are found by the export and kept. With
*Used only* content, every file under such a path is kept. The validation notes list where.

## Exporting from the command line

```
Wisko.exe --export "C:\Path\To\Project" [--output <folder>] [--replace] [--zip|--no-zip]
          [--installer|--no-installer] [--release|--development] [--validate-only] [--save-settings]
```

Uses the project's `ExportSettings.json` (or the defaults); options override it for this run, and `--save-settings`
keeps them. Exit codes: 0 done, 1 failed, 2 validation errors or a usage problem, 3 cancelled (Ctrl+C).

## Troubleshooting

| Message | What to do |
|---|---|
| *… is not in the project (used by …)* | a model, texture or sound the scene uses is missing: put it back or remove its use |
| *… looks like a private file* | move keys, passwords and similar files out of the project |
| *The installer needs Inno Setup 6* | install Inno Setup 6, or switch the installer off |
| *… already exists in the export folder* | choose Replace, or another export folder |
| *The game runtime is not available* | reinstall Wisko (the runtime ships in `PlayerRuntime\` next to `Wisko.exe`) |
| Windows says "Windows protected your PC" on another computer | the game is not code-signed; players choose *More info › Run anyway*. Signing needs a code-signing certificate |

## Limits of this version

Windows x64 only. One scene per project (the project's scene starts). No Steamworks, achievements, DRM, networking or
automatic updates. The game and installer are not code-signed.
