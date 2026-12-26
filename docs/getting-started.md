# Getting started

## 1. Install Wisko

Install Wisko 1.0.0 as described in [Installation](installation.md), then start it from the Start menu.

## 2. Choose your workspace

The first time Wisko starts, it asks where your workspace goes. The workspace is one folder for everything you make:
projects, reusable models and sounds, exported games and backups. Pick the suggested folder or one of your own; Wisko
checks it first and creates its standard folders. More in [Workspaces and projects](workspaces-and-projects.md).

## 3. Make a project

Choose **New World** for an empty world, or **More Templates…** to start from a template: Empty 3D, 3D Exploration,
Lua Gameplay, GUI and Lua, Physics Playground, or one of the examples (Animation Demo, Graphics Showcase, Editor and
Chat Showcase).

## 4. Build the world

- Fly the camera with **W A S D**, **Space** and **C**; hold the **right mouse button** and drag to look around.
- Add Parts (cube, sphere, cylinder, wedge, pyramid) or import a model, then move, rotate and resize them.
- Undo and redo with **Ctrl+Z** and **Ctrl+Y**.

The [editor guide](editor.md) covers every tool.

## 5. Add a script

Scripts are Lua files in the project's `Assets/Scripts` folder, edited in Wisko's script editor with code completion.
A script attached to a Part can move it, react to touches and input, show GUI and more:

```lua
-- Spin the Part this script belongs to.
function Update(dt)
    self:Rotate(0, 90 * dt, 0)
end
```

Start with the [Lua API](lua-api.md) and the Lua Gameplay template.

## 6. Play

Press **Play** (or **F5**). Physics starts and scripts run; **Esc** returns to the editor and restores the world exactly
as it was. **Shift+F5** plays inside the editor with every panel visible, for debugging.

## 7. Save, back up and export

- **Ctrl+S** saves the project. Saves are atomic: a crash or a full disk never leaves a damaged project.
- **Back Up Project** (Project menu) makes a checked ZIP of the project in the workspace's `Backups` folder.
- **Export Game** turns the project into a standalone Windows game. See [Exporting a game](export.md).
