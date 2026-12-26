# The GUI editor

The GUI editor builds a game's menus, HUDs and dialogs visually. What it builds is saved in the project's `UI.json`,
the same file and the same GUI that scripts use (`UI.Find("Name")`). Everything you place here can also be created or
changed from Lua (see the [component reference](lua-api/WISKO-GUI-COMPONENT-REFERENCE.md)).

## Opening it

1. Open a project in Edit mode (not Play).
2. In the ToolBench section menu (top left), choose **UI**.

The 3D View tab becomes the 2D GUI workspace: your GUI drawn exactly as Play draws it, with the canvas bounds. The
right-hand panel becomes the **UI** panel, with the **Hierarchy** at the top and the selected element's
**Properties** below. Switching back to another section keeps both the part selection and the GUI selection.

## The toolbar

| Control | What it does |
|---|---|
| **Frame**, **Text**, **Button** | Adds one element of that type and selects it. |
| **Elements** | A menu of all ten element types: Frame, Text, Button, Image, TextBox, then ScrollFrame, Toggle, Slider, ProgressBar and Dropdown. |
| **Preview** | The canvas size: **Viewport** (the game view as it is), or a fixed screen size. See [Previewing other screens](#previewing-other-screens). |

A new element appears centred in its parent:

- inside the selected **Frame** or **ScrollFrame**;
- next to the selected element, when that is any other type;
- on the Canvas, when nothing is selected.

## Selecting, moving and resizing on the canvas

- **Click** an element to select it: the topmost visible element under the pointer, of any type. Click empty canvas
  to clear the selection.
- **Drag** the selected element to move it. This changes its Position *offset* only; its scale stays as it was.
- **Drag a handle** (corners and edges) to resize it. This changes its Size offset; the opposite edge stays where it
  was. An element is never smaller than 1 pixel.
- **Escape** during a drag puts the element back exactly where it started; nothing is recorded.
- Each completed move or resize is one undo step. A click that only selects records nothing.

## The Hierarchy

Every element, in saved order, indented by depth. The **Canvas** row is the top.

- **Click** a row to select the element; click the Canvas row to clear the selection.
- **Click the selected row again** soon after to rename it (Enter to keep, Escape to drop).
- **Drag a row** to move the element:
  - onto the **Canvas**, a **Frame** or a **ScrollFrame**: it becomes that one's last child;
  - onto any other element: it goes right after that one, in the same parent.

  Moving keeps its own Position and Size values. A move that would put an element inside itself, or more than 64
  levels deep, is refused with a message.

## Properties

The panel shows the selected element's values. They are read from the document every frame, so an undo or redo shows
at once.

**For every element:**

- Name, Visible and ZOrder.
- **Position** and **Size**, each as Scale and Offset for X and Y. Scale is a fraction of the parent; Offset is in
  pixels.
- **Anchor Point** (X, Y), from 0 to 1: the point of the element that its Position places.
- **Place** (anchor + position): nine presets, Top/Middle/Bottom × Left/Center/Right. Each sets the anchor point and
  the position scale together, with offsets 0. For example, Top Right gives anchor (1, 0) at position (1, 0).

**For each type:**

| Type | Properties |
|---|---|
| Frame | Color and an Opacity slider. |
| Text | Text, Font Size (8 to 72), Text Color, and horizontal and vertical alignment. |
| Button | Color, Text, Font Size and Text Color. |
| Image | **Picture**: a project path such as `Assets/Images/Logo.png`, or empty for none. |

**Generated properties:** below those, every property that element type has, grouped by category (Appearance,
Behaviour, Layout, Size, Text, and the type's own group such as Slider or Scrolling). They are generated from the same
registry that Lua and `UI.json` use, so the editor always offers exactly what the engine supports.

| Kind of value | How you edit it |
|---|---|
| Numbers and text | Type into the field; Enter to keep. |
| Colours | `#RRGGBB`, or `#RRGGBBAA` for the generated colour properties. The swatch beside the field shows the colour. |
| On/off | Click the switch. |
| A choice from a list (Layout, Orientation, FontWeight...) | Click it to move to the next value. |
| Pairs (Vector2) | Two numbers: `x, y`. |

A value that cannot be used is refused with a message saying what the field takes; the old value stays. After a
refused Enter the field stays open so you can correct it; Escape drops the typing. Each change is one undo step.

**Pictures.** The Picture field takes only paths inside the project's `Assets` folder: the same rule the engine
applies to scripts. A path outside the project, such as `../outside.png` or a drive path, is refused. A path to a file
that is not there yet is kept, with a message; the picture shows once the file exists.

**Fonts.** Font Size, and FontWeight: Regular, SemiBold or Monospace, the engine's built-in faces. Importing your own
font files is not supported in this version.

## Layout, alignment and layering

- **Anchors and responsive placement:** use Scale for positions and sizes that should follow the screen. Use the
  anchor point (or a Place preset) for the corner or edge an element should stay attached to.
- **Automatic layout:** set a Frame's or ScrollFrame's **Layout** to Vertical, Horizontal or Grid, under the Layout
  category. Its children are then arranged with the alignment, justify, spacing, padding and LayoutOrder values. The
  other Layout and Size properties include AutoSize, aspect ratio, and minimum and maximum size.
- **Text alignment:** the Align H and Align V toggles for Text.
- **Layering:** ZOrder decides which sibling draws on top. Hierarchy order (drag a row) decides the order within
  automatic layouts.

## Copy, paste, duplicate, delete, undo

| Action | Windows / Linux | macOS |
|---|---|---|
| Copy the selected element (with everything inside it) | Ctrl+C | Command+C |
| Paste | Ctrl+V | Command+V |
| Duplicate | Ctrl+D | Command+D |
| Delete (with everything inside it) | Delete or Backspace | Delete |
| Undo | Ctrl+Z (Ctrl+W, the same key on AZERTY) | Command+Z |
| Redo | Ctrl+Y | Command+Shift+Z or Command+Y |
| Save the project | Ctrl+S | Command+S |

- Paste puts the copy inside the selected Frame or ScrollFrame; otherwise beside the selection, or on the Canvas.
- Paste and Duplicate rename the copy when its name is taken (Button → Button2) and move it 10 pixels right and down.
- The clipboard holds GUI elements for this editor session only. It is never saved, and it is separate from the
  system clipboard.

On Windows, shortcut letters are physical key positions, as everywhere else in the Wisko editor.

## Previewing other screens

The **Preview** menu lays the canvas out at a chosen size, then draws it scaled to fit the view, so you see exactly how
the GUI arranges itself on that screen:

- **Viewport** (the game view as it is);
- 1280 × 720, 1920 × 1080, 1366 × 768, 2560 × 1440 and 3840 × 2160;
- 2560 × 1080 (ultrawide), 1024 × 768 (4:3) and **1080 × 1920 (portrait)**.

The area outside a fixed size is dimmed. Moving and resizing work at any preview size.

## Trying it in Play

Press **Play** to run the game with the GUI live: buttons, toggles, sliders, dropdowns, text boxes, scrolling and
keyboard or controller navigation all work as in an exported game. The GUI cannot be edited during Play ("Stop Play
Mode to edit UI."). Stopping Play puts the GUI back exactly as you authored it, whatever the scripts changed.

## Saving and reopening

Save the project (Ctrl+S). The GUI is written to `UI.json`:

- New properties are written only when they differ from their defaults, so a project that uses none of them saves
  exactly as before.
- When the project is reopened, everything comes back as saved.

## Limitations in this version

- **One element at a time.** There is no multi-select, group move or group align.
- **No snapping or alignment guides.** Type exact values, or use the Place presets and automatic layouts.
- **No arrow-key nudging** of the selection.
- **Pictures by path only.** There is no image picker; type the project path.
- **No custom font files** (three built-in faces).
- **Elements from scripts:** Play shows elements that scripts create at run time, but the editor does not, because
  they do not exist until the scripts run.
