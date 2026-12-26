# Workspaces, projects and backups

Your workspace is one folder that holds everything you make with Wisko: your game projects, models, textures, sounds
and scripts you reuse, your exported games, your backups and your own templates.

## Choosing your workspace

The first time Wisko starts, it asks **Choose your workspace**:

- **An existing Wisko folder** it found: earlier projects. Choosing it keeps them where they are.
- **Suggested:** a folder your installation offers.
- **New workspace (recommended):** `Documents\Wisko` when your Documents folder is on this computer only. When
  Documents is synchronized by OneDrive (or iCloud, Dropbox, Google Drive), it is `%USERPROFILE%\Wisko` instead.
  Synchronizing large game files is slow, and edits on two computers can conflict.
- **Choose Another Folder…:** any folder you like, on any drive, including an external one.

Wisko checks the folder before you confirm, and explains any problem:

- **It cannot be used** when it is, for example, a system folder, a drive that isn't connected, a folder you can't
  write to, or a drive with almost no free space.
- **It asks first** when it can be used but you should know something: a synchronized folder, a network folder,
  other files already in it, or less than 2 GB free. You can then choose **Use It Anyway**.

**Create Workspace** (for a new folder) or **Use This Workspace** (for an existing one) then makes the standard
folders. Nothing is moved, renamed or deleted, ever.

## What is in it

| Folder | For |
|---|---|
| Projects | Your game projects, one folder each |
| Models | 3D models you reuse (glTF, GLB, OBJ, FBX) |
| Textures | Images you reuse (PNG, JPEG, TGA, BMP) |
| Audio | Sounds you reuse (WAV, OGG, MP3) |
| Scripts | Lua scripts you reuse |
| Animations | Animated models you reuse (glTF, GLB, FBX) |
| Exports | Your exported games: one folder per project, with the ZIP and the installer |
| Backups | Project backups (ZIP files), one folder per project |
| Templates | Templates you saved from your own projects |

Put files in Models, Textures, Audio, Scripts and Animations with Explorer or with **Add Files…** in the editor's
Workspace Library. When you use one in a project, Wisko copies it into that project. Every project stays complete
on its own, so you can copy it to another computer.

## The Workspace page (hub)

Click the folder icon in the hub's left rail.

- **The location** and each folder, with what it is for, its size and **Open**.
- **Change Workspace…:** use another workspace. Your projects stay where they are.
- **Open Workspace Folder.**
- **Create Missing Folders:** shown when one was deleted or renamed.
- **Copy Projects In…:** copy every project of another folder into this workspace. Wisko first shows what it would
  copy and how much space that needs. It checks every copied file, and never changes or deletes the originals.
- **Restore a Backup…:** choose any backup file. Restore it as a new project, or over its project when that project is
  in this workspace (see Backups below).
- **Backups Folder…:** keep backups somewhere else, for example on an external drive. Earlier backups stay where
  they are.

If the workspace's drive is disconnected, the page says so. Reconnect the drive and click **Retry**, or change the
workspace. Nothing is removed in the meantime.

## Projects

- **New World:** an empty world, or **More Templates…**:
  - Empty 3D;
  - 3D Exploration;
  - Lua Gameplay;
  - GUI and Lua;
  - Physics Playground;
  - the examples (Animation Demo, Graphics Showcase, Editor and Chat Showcase);
  - your own templates.

  Each project made from a template is a new, independent game.
- **Import Project…** (Projects page): copies a project from elsewhere into the workspace.
- **Add Existing…** (Projects page): lists a project that stays where it is, for example on another drive. Its card
  says "kept elsewhere".
- **A card's "…" menu:**
  - Rename…, Duplicate (a new, separate game), Open Folder;
  - Back Up Now, Restore from Backup…, Save as Template…;
  - **Delete Project…**, which deletes it permanently and asks first.
  - For a project kept elsewhere, the last item is **Remove from Hub…** instead: it takes the card away, and the
    project's files are not touched.
- **A project that can't be found** (its drive is disconnected, or its folder was moved) keeps its card, marked "Not
  available". Use **Locate…** to choose its folder again, or **Remove from Hub…**.

## In the editor (Project menu)

- **Back Up Project:** a backup of the project as last saved. With unsaved changes, Wisko asks whether to save first.
- **Workspace Library…:**
  - tabs for Models, Textures, Audio, Scripts, Animations and Templates; search, filters and previews;
  - **Add to Project** (or **Import to Project** for models) copies the file into your project.
  - If your project already has a different file with that name, Wisko asks: **Keep Both** (the new one gets a free
    name), **Use the Project's File**, or Cancel. It never replaces your project's file.
- **Open Project Folder.**
- **Workspace Settings…:** goes to the hub's Workspace page. If you have unsaved changes, Wisko asks first.

## Backups

- **Where they are:** `Backups\<project name>\<project name> <date> <time>.zip`. Wisko checks each backup right after
  making it.
- **Restore from Backup…** (card menu) offers two choices:
  - **Restore as New Project:** keeps both;
  - **Restore Over Project:** replaces the project with the backup. Wisko first makes a backup of the project as it
    is now (`… before restore.zip`), so this can always be undone.
- **Wisko never deletes a backup.** Remove old ones yourself when you no longer need them. The Workspace page shows
  how much space they use.

## Exporting

See [Exporting a game](export.md) for everything Export Game does.

A new project exports to `Exports\<project name>` in your workspace. If you choose another folder in **Export Game**,
Wisko keeps your choice.

An export never replaces another game's build. If the folder holds a different game, Wisko stops and says so.

## Moving a project to another computer

Copy the project's folder, or use Duplicate, Back Up or Export. On the other computer, use **Import Project…** or
**Add Existing…**. Everything the project uses is inside its folder, so it opens, plays and exports there.

## Uninstalling Wisko

Uninstalling removes only the program. Your workspace, projects, library, exports and backups stay.
