# Wisko Lua API reference

Generated from the engine's API definitions by `Wisko.Tests --generate-lua-api-docs`; do not edit by hand (a test fails when this file and the engine differ). Lua 5.4 in a sandbox: see WISKO-LUA-SECURITY-REPORT.md for what scripts cannot reach.

Search this page for a name (`Tween.Create`, `CornerRadius`, `IsKeyDown`). Notation: `a?` is optional; `x|nil` may be nil; ranges are inclusive; every argument is checked and a wrong one is a script error naming it.

## Contents

- [Globals](#globals)
- [Lifecycle functions](#lifecycle-functions)
- [Generated modules](#generated-modules)
- [Generated types](#generated-types)
- [Extensions of engine values](#extensions-of-engine-values)
- [Enums](#enums)
- [Structs](#structs)
- [Handwritten member lists](#handwritten-member-lists)

## Globals

| Name | Kind | Summary |
|---|---|---|
| `Atmosphere` | Object | Sky, sun, ambient light, fog and image settings (changes last until Stop). |
| `Audio` | Object | Sound: play the project's WAV files (flat or in the world), buses with volume and effects (Wisko 1.0.0). |
| `Camera` | Object | The Play view's camera (changes last until Stop). |
| `Cameras` | Object | Named cameras: switching, blends, shake, paths and feeds for GUI images. |
| `Chat` | Lua standard | Text chat while playing: channels, messages, filters, mute and block, a ready-made chat window (on this machine only: Wisko has no networking). |
| `Color` | Object | Colours {r, g, b, a}, each 0 to 1. Anywhere the engine takes a colour it also takes "#RRGGBB", "#RRGGBBAA" or "#RGB". + and * (by a number or per channel) and == work. |
| `DebugDraw` | Object | Lines, boxes, spheres and paths drawn while playing, for debugging. |
| `Decals` | Object | Pictures projected onto surfaces: scratches, marks, impacts (Wisko 1.0.0). |
| `Dim2` | Object | GUI positions and sizes: a fraction of the parent plus pixels on each axis {xScale, xOffset, yScale, yOffset}. + and - and == work. |
| `Easing` | Object | Easing curves (the ones Tween uses): Linear, Quad/Cubic/Quart/Sine/Expo/Back In, Out and InOut, ElasticIn/Out, BounceIn/Out. |
| `Events` | Object | Named messages between scripts, delivered at the start of the next frame. |
| `Game` | Object | The game itself: its name and version, whether it runs as an exported game, fullscreen, and Quit() (in the editor, Quit leaves Play). |
| `GameSave` | Object | Saves and loads plain Lua data in named slots of the project's Saves folder. |
| `GameTime` | Object | The game's clock: days, hours, day length, schedules. |
| `Graphics` | Object | Rendering settings: tone mapping, bloom, vignette, ambient occlusion, white balance, shadows, quality (changes last until Stop; Universal renderer). |
| `Input` | Object | Keyboard and mouse state for this frame (read-only). |
| `Materials` | Object | The project's shared materials (Assets/Materials): their names and values; object:SetSharedMaterial uses one. |
| `Matrix4` | Object | 4x4 transform matrices: 16 numbers m[1]..m[16], row by row, for column vectors (p' = M * p). M * M combines (the right one first); M * v transforms a point. |
| `Navigation` | Object | Walkable-area paths, reachability and agents that walk objects along them. |
| `Noise` | Object | Seeded smooth noise (Perlin, fractal) for generation. |
| `Particles` | Object | Particle emitters (rain, snow, sparks), drawn while playing. |
| `Path` | Object | Curves through points (linear, Catmull-Rom, Bezier) and objects that follow them. |
| `Perception` | Object | View cones, line of sight, sensors and developer-defined noises. |
| `Physics` | Object | Questions about the running physics world (raycasts, sphere casts, overlaps). |
| `Quaternion` | Object | Rotations as quaternions {x, y, z, w}. q * q combines two rotations (the right one first); q * v turns a Vector3. Euler angles are degrees in the convention object Rotation uses, so Quaternion.fromEuler(object.Rotation) is the object's orientation. |
| `Random` | Object | Seeded random generators: the same seed, the same numbers on every platform. |
| `Scene` | Object | The running scene's objects (changes last until Stop). |
| `Shared` | Object | One plain table every script of this Play session sees (empty at each Play). |
| `Time` | Object | Frame timing (read-only). |
| `Timer` | Object | Runs functions later, in game time (this script's timers end with it). |
| `Tween` | Object | Moves GUI element properties smoothly over time. |
| `UI` | Object | The game GUI while playing (changes last until Stop). |
| `Vector2` | Object | 2D vectors (screen positions, sizes, directions): plain tables {x, y} with + - * / and ==. The functions take Vector2 values (any table with numbers x and y works). |
| `Vector3` | Object | Vector values and math (Vector3.new(x, y, z), add, dot, cross, ...). |
| `Vector4` | Object | Four-component vectors: plain tables {x, y, z, w} with + - * / and ==. |
| `_G` | Lua standard | This script's own global table. |
| `_VERSION` | Lua standard | The Lua version string. |
| `assert` | Lua standard | Raises an error when value is false or nil. |
| `collectgarbage` | Lua standard | "count": memory in use (KB); "collect" / "step": run the collector. |
| `coroutine` | Lua standard | Coroutines (functions that can pause and resume). |
| `debug` | Lua standard | debug.traceback. |
| `error` | Lua standard | Raises an error. |
| `getmetatable` | Lua standard | The metatable of a value. |
| `ipairs` | Lua standard | Iterates over t[1], t[2], ... until the first nil. |
| `load` | Lua standard | Compiles Lua source text into a function (or nil, message). |
| `math` | Lua standard | Math functions and constants. |
| `next` | Lua standard | The next key/value pair of a table. |
| `os` | Lua standard | Time and date functions. |
| `package` | Lua standard | The module system behind require. |
| `pairs` | Lua standard | Iterates over all key/value pairs of a table. |
| `pcall` | Lua standard | Calls f in protected mode; returns ok, results-or-error. |
| `print` | Lua standard | Writes its arguments to the Output panel and the log. |
| `rawequal` | Lua standard | Equality without metamethods. |
| `rawget` | Lua standard | Table read without metamethods. |
| `rawlen` | Lua standard | Length without metamethods. |
| `rawset` | Lua standard | Table write without metamethods. |
| `require` | Lua standard | Loads a Lua module from Assets/Scripts ("Utils", "Combat.Damage") once and returns it. |
| `select` | Lua standard | Arguments after the n-th, or their count with "#". |
| `self` | Object | The scene object this script is attached to. |
| `setmetatable` | Lua standard | Sets a table's metatable (__gc/__close not allowed). |
| `string` | Lua standard | String functions. |
| `table` | Lua standard | Table functions. |
| `tonumber` | Lua standard | Converts to a number, or nil. |
| `tostring` | Lua standard | Converts any value to a string. |
| `type` | Lua standard | The type name of a value ("number", "table", ...). |
| `utf8` | Lua standard | UTF-8 functions. |
| `warn` | Lua standard | Writes a warning to the Output (after warn("@on")). |
| `xpcall` | Lua standard | Like pcall, with an error handler. |

## Lifecycle functions

Functions a script defines for the engine to call.

| Function | Summary |
|---|---|
| `function Start()` | Runs once when Play begins. |
| `function Update(dt)` | Runs every frame while playing; dt = seconds since the last frame. |
| `function LateUpdate(dt)` | Runs every frame after physics has moved everything (follow cameras read final positions here). |
| `function OnCollisionEnter(other, contact)` | This object started touching other (nil: the environment, e.g. the baseplate); contact: where and how hard. |
| `function OnCollisionStay(other, contact)` | Once per frame while this object keeps touching other (nil: the environment); contact: the latest touch. |
| `function OnCollisionExit(other)` | This object stopped touching other (it may no longer exist: check other.Exists). |
| `function OnTriggerEnter(other, contact)` | A trigger started overlapping: this object is the trigger or the Part entering it (contact.Normal is nil). |
| `function OnTriggerStay(other, contact)` | Once per frame while the trigger overlap lasts. |
| `function OnTriggerExit(other)` | The trigger overlap ended (other may no longer exist: check other.Exists). |
| `function OnDestroy()` | Runs once when this object is destroyed while playing (not at Stop); self no longer exists. |

## Generated modules

### Color

Colours {r, g, b, a}, each 0 to 1. Anywhere the engine takes a colour it also takes "#RRGGBB", "#RRGGBBAA" or "#RGB". + and * (by a number or per channel) and == work.

```lua
local gold = Color.fromRGB(255, 200, 40)
label.TextColor = Color.lerp(gold, Color.white, 0.5)
```

| Property | Type | Access | Summary |
|---|---|---|---|
| `black` | `Color` | read | (0, 0, 0). |
| `blue` | `Color` | read | (0, 0, 1). |
| `clear` | `Color` | read | Fully transparent black. |
| `cyan` | `Color` | read | (0, 1, 1). |
| `gray` | `Color` | read | (0.5, 0.5, 0.5). |
| `green` | `Color` | read | (0, 1, 0). |
| `magenta` | `Color` | read | (1, 0, 1). |
| `orange` | `Color` | read | (1, 0.5, 0). |
| `red` | `Color` | read | (1, 0, 0). |
| `white` | `Color` | read | (1, 1, 1). |
| `yellow` | `Color` | read | (1, 1, 0). |

#### `Color.brighten(c, amount)`

Lighter (amount > 0, towards white) or darker (amount < 0), -1 to 1.

- `c`: `Color`
- `amount`: `number`
- returns: `Color`

#### `Color.fromHSV(h, s, v, a?)`

A colour from hue (degrees), saturation and value (0 to 1).

- `h`: `number`
- `s`: `number`
- `v`: `number`
- `a`: `number` (optional, default 1)
- returns: `Color`

#### `Color.fromHex(hex)`

A colour from "#RGB", "#RRGGBB" or "#RRGGBBAA".

- `hex`: `string`
- returns: `Color`

#### `Color.fromRGB(r, g, b, a?)`

A colour from 0 to 255 per channel (alpha 0 to 1, default 1).

- `r`: `number`
- `g`: `number`
- `b`: `number`
- `a`: `number` (optional, default 1)
- returns: `Color`

#### `Color.lerp(a, b, t)`

a + (b - a) * t per channel.

- `a`: `Color`
- `b`: `Color`
- `t`: `number`
- returns: `Color`

#### `Color.new(r, g, b, a?)`

A colour from r, g, b (and a, default 1), each 0 to 1.

- `r`: `number`
- `g`: `number`
- `b`: `number`
- `a`: `number` (optional, default 1)
- returns: `Color`

#### `Color.toHSV(c)`

Hue (degrees), saturation and value.

- `c`: `Color`
- returns: `number, number, number`

#### `Color.toHex(c)`

"#RRGGBB" (or "#RRGGBBAA" when not opaque).

- `c`: `Color`
- returns: `string`

#### `Color.withAlpha(c, a)`

The same colour with another alpha.

- `c`: `Color`
- `a`: `number`
- returns: `Color`


### Dim2

GUI positions and sizes: a fraction of the parent plus pixels on each axis {xScale, xOffset, yScale, yOffset}. + and - and == work.

```lua
panel.Size = Dim2.new(0.5, 0, 0, 120)  -- half the parent's width, 120 px tall
panel.Position = Dim2.fromScale(0.5, 0.5)
```

#### `Dim2.fromOffset(x, y)`

Pixels only.

- `x`: `number`
- `y`: `number`
- returns: `Dim2`

#### `Dim2.fromScale(x, y)`

Fractions of the parent only.

- `x`: `number`
- `y`: `number`
- returns: `Dim2`

#### `Dim2.lerp(a, b, t)`

a + (b - a) * t per component.

- `a`: `Dim2`
- `b`: `Dim2`
- `t`: `number`
- returns: `Dim2`

#### `Dim2.new(xScale?, xOffset?, yScale?, yOffset?)`

A Dim2; no arguments for all zeros.

- `xScale`: `number` (optional, default 0)
- `xOffset`: `number` (optional, default 0)
- `yScale`: `number` (optional, default 0)
- `yOffset`: `number` (optional, default 0)
- returns: `Dim2`


### Easing

Easing curves (the ones Tween uses): Linear, Quad/Cubic/Quart/Sine/Expo/Back In, Out and InOut, ElasticIn/Out, BounceIn/Out.

#### `Easing.evaluate(name, t)`

The eased fraction for t (clamped to 0..1) along the named curve.

- `name`: `string`
- `t`: `number`
- returns: `number`

#### `Easing.names()`

Every curve's name, sorted.

- returns: `string[]`


### Input

Keyboard, mouse and controllers; actions; typed text; the cursor.

#### `Input.AddBinding(name, binding)`

Adds one binding to an action (making the action when it has none yet).

- `name`: `string` At most 64 characters. — the action's name
- `binding`: `string`

#### `Input.BindAction(name, bindings)`

Binds an action to inputs, replacing its bindings: key names ("W", "Space"), "Mouse:Left", "Gamepad:A", or a controller axis direction ("Gamepad:LeftY+", "Gamepad:LeftX-", "Gamepad:RightTrigger"). Actions belong to the Play session: every script sees them; Stop forgets them.

- `name`: `string` At most 64 characters. — the action's name
- `bindings`: `string[]`

```lua
Input.BindAction("Jump", { "Space", "Gamepad:A" })
Input.BindAction("Forward", { "W", "Up", "Gamepad:LeftY+" })
if Input.IsActionPressed("Jump") then jump() end
```

#### `Input.GetActionAxis(negative, positive)`

positive's value minus negative's, -1 to 1: GetActionAxis("Left", "Right") for steering.

- `negative`: `string`
- `positive`: `string`
- returns: `number`

#### `Input.GetActionBindings(name)`

The action's bindings in their canonical spelling (empty when it has none).

- `name`: `string`
- returns: `string[]`

#### `Input.GetActionNames()`

Every action's name, sorted.

- returns: `string[]`

#### `Input.GetActionValue(name)`

How far the action is held, 0 to 1 (keys and buttons: 0 or 1; a stick or trigger: how far, past the dead zone).

- `name`: `string`
- returns: `number`

#### `Input.GetCursorVisible()`

What a script set with SetCursorVisible, or nil for the game's own setting.

- returns: `boolean?`

#### `Input.GetGamepadAxis(axis, gamepad?)`

The axis, with the dead zone: sticks -1 to 1 (y up positive), triggers 0 to 1; 0 without a controller.

- `axis`: `GamepadAxis`
- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `number`

#### `Input.GetGamepadDeadZone()`

The controller dead zone (default 0.2).

- returns: `number`

#### `Input.GetGamepadName(gamepad?)`

The controller's name as the system reports it, or nil when none is connected there.

- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `string?`

#### `Input.GetGamepadStick(stick, gamepad?)`

The stick as a Vector2 (x right, y up), with a round dead zone; (0, 0) without a controller.

- `stick`: `GamepadStick`
- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `Vector2`

#### `Input.GetGamepads()`

The connected controllers' slots (1 to 4), in order.

- returns: `integer[]`

#### `Input.GetKeyLabel(key)`

What the keyboard layout prints on a physical key, for showing players ("Z" for "W" on AZERTY); the key's name when the layout does not say (Space, F1...).

- `key`: `string`
- returns: `string`

#### `Input.GetKeyNames()`

Every key name Input understands.

- returns: `string[]`

#### `Input.GetKeysPressed()`

The keys that went down this frame (for "press a key" rebinding screens).

- returns: `string[]`

#### `Input.GetTextInput()`

The text typed this frame, as characters from the keyboard layout (AZERTY, accents...); empty while a GUI TextBox has the keyboard.

- returns: `string`

#### `Input.IsActionDown(name)`

Whether any of the action's inputs is held (an axis past halfway). An action nobody bound answers false (with one warning).

- `name`: `string`
- returns: `boolean`

#### `Input.IsActionPressed(name)`

True only in the frame the action went down.

- `name`: `string`
- returns: `boolean`

#### `Input.IsActionReleased(name)`

True only in the frame the action went up.

- `name`: `string`
- returns: `boolean`

#### `Input.IsGamepadButtonDown(button, gamepad?)`

Whether the controller button is held.

- `button`: `GamepadButton`
- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `boolean`

#### `Input.IsGamepadButtonPressed(button, gamepad?)`

True only in the frame the controller button went down.

- `button`: `GamepadButton`
- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `boolean`

#### `Input.IsGamepadButtonReleased(button, gamepad?)`

True only in the frame the controller button went up.

- `button`: `GamepadButton`
- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `boolean`

#### `Input.IsGamepadConnected(gamepad?)`

Whether a controller is connected in that slot (1 to 4, default 1).

- `gamepad`: `integer` (optional, default 1) Range: from 1 to 4. — slot 1 to 4
- returns: `boolean`

#### `Input.RemoveAction(name)`

Forgets an action and its bindings. Returns whether there was one.

- `name`: `string`
- returns: `boolean`

#### `Input.SetCursorVisible(visible?)`

Shows (true) or hides (false) the cursor over the game while the mouse is not locked; nil goes back to the game's own setting. Stop puts it back.

- `visible`: `boolean?` (optional)

#### `Input.SetGamepadDeadZone(deadZone)`

Sets the controller dead zone (0 to 0.95, default 0.2): stick movement smaller than this counts as none.

- `deadZone`: `number` Range: from 0 to 0.95. — 0 to 0.95


### Matrix4

4x4 transform matrices: 16 numbers m[1]..m[16], row by row, for column vectors (p' = M * p). M * M combines (the right one first); M * v transforms a point.

#### `Matrix4.fromTRS(position, rotation, scale)`

Translation * rotation * scale.

- `position`: `Vector3`
- `rotation`: `Quaternion|Vector3` — a Quaternion or Euler degrees
- `scale`: `Vector3`
- returns: `Matrix4`

#### `Matrix4.identity()`

The identity matrix.

- returns: `Matrix4`

#### `Matrix4.inverse(m)`

The inverse, or nil when it has none.

- `m`: `Matrix4`
- returns: `Matrix4?`

#### `Matrix4.mul(a, b)`

a * b.

- `a`: `Matrix4`
- `b`: `Matrix4`
- returns: `Matrix4`

#### `Matrix4.new(values)`

A matrix from sixteen numbers, row by row.

- `values`: `number...` — sixteen numbers, row by row
- returns: `Matrix4`

#### `Matrix4.rotation(rotation)`

A rotation from a Quaternion or Euler degrees (a Vector3, as object Rotation).

- `rotation`: `Quaternion|Vector3` — a Quaternion or Euler degrees
- returns: `Matrix4`

#### `Matrix4.scale(scale)`

A scale.

- `scale`: `Vector3`
- returns: `Matrix4`

#### `Matrix4.transformDirection(m, direction)`

A direction transformed (no translation).

- `m`: `Matrix4`
- `direction`: `Vector3`
- returns: `Vector3`

#### `Matrix4.transformPoint(m, point)`

A point transformed (with the perspective divide).

- `m`: `Matrix4`
- `point`: `Vector3`
- returns: `Vector3`

#### `Matrix4.translation(position)`

A translation.

- `position`: `Vector3`
- returns: `Matrix4`

#### `Matrix4.transpose(m)`

Rows and columns swapped.

- `m`: `Matrix4`
- returns: `Matrix4`


### Quaternion

Rotations as quaternions {x, y, z, w}. q * q combines two rotations (the right one first); q * v turns a Vector3. Euler angles are degrees in the convention object Rotation uses, so Quaternion.fromEuler(object.Rotation) is the object's orientation.

```lua
local turn = Quaternion.fromAxisAngle(Vector3.new(0, 1, 0), 90)
local v = turn * Vector3.new(1, 0, 0)
```

| Property | Type | Access | Summary |
|---|---|---|---|
| `identity` | `Quaternion` | read | No rotation (0, 0, 0, 1). |

#### `Quaternion.angle(a, b)`

Degrees between two orientations (0 to 180).

- `a`: `Quaternion`
- `b`: `Quaternion`
- returns: `number`

#### `Quaternion.dot(a, b)`

The dot product.

- `a`: `Quaternion`
- `b`: `Quaternion`
- returns: `number`

#### `Quaternion.fromAxisAngle(axis, degrees)`

A turn of degrees about axis.

- `axis`: `Vector3`
- `degrees`: `number`
- returns: `Quaternion`

#### `Quaternion.fromEuler(x, y?, z?)`

The orientation of an object with this Rotation (degrees): three numbers or a Vector3.

- `x`: `number|Vector3` — X degrees, or a Vector3 of all three
- `y`: `number?` (optional, default nil)
- `z`: `number?` (optional, default nil)
- returns: `Quaternion`

#### `Quaternion.inverse(q)`

The opposite rotation.

- `q`: `Quaternion`
- returns: `Quaternion`

#### `Quaternion.lookRotation(direction, up?)`

The rotation whose forward (0, 0, -1, as object Forward) points along direction, up as close to up (default (0, 1, 0)) as possible.

- `direction`: `Vector3`
- `up`: `Vector3?` (optional, default nil)
- returns: `Quaternion`

#### `Quaternion.mul(a, b)`

Both rotations (b first, then a): a * b.

- `a`: `Quaternion`
- `b`: `Quaternion`
- returns: `Quaternion`

#### `Quaternion.new(x?, y?, z?, w?)`

A quaternion from four numbers; no arguments for the identity.

- `x`: `number` (optional, default 0)
- `y`: `number` (optional, default 0)
- `z`: `number` (optional, default 0)
- `w`: `number` (optional, default 1)
- returns: `Quaternion`

#### `Quaternion.normalize(q)`

Length 1.

- `q`: `Quaternion`
- returns: `Quaternion`

#### `Quaternion.rotate(q, v)`

v turned by q: q * v.

- `q`: `Quaternion`
- `v`: `Vector3`
- returns: `Vector3`

#### `Quaternion.slerp(a, b, t)`

Spherical interpolation from a to b (the short way).

- `a`: `Quaternion`
- `b`: `Quaternion`
- `t`: `number`
- returns: `Quaternion`

#### `Quaternion.toEuler(q)`

The Rotation (degrees, each -180 to 180) that draws with this orientation.

- `q`: `Quaternion`
- returns: `Vector3`


### Tween

Moves GUI element properties smoothly over time.

#### `Tween.Create(element, info, goals)`

A tween of an element's properties to the goal values (not playing yet: call Play). Goals are property names and their end values: numbers, Colors, Vector2s, Dim2s (Position, Size), e.g. { Position = Dim2.new(0.5, 0, 0.5, 0), BackgroundColor = Color.fromHex("#3478F6"), Alpha = 0 }. A tween is the creating script's: it stops when the script does.

- `element`: `GuiElement`
- `info`: `TweenInfo`
- `goals`: `table`
- returns: `TweenHandle`
- errors: an unknown or read-only property; a goal of the wrong kind; an unknown easing

```lua
local tween = Tween.Create(panel, { Time = 0.3, Easing = "BackOut" }, { Position = Dim2.new(0.5, 0, 0.5, 0) })
tween:OnCompleted(function() print("shown") end)
tween:Play()
```


### UI

The game GUI: elements, navigation and the pointer.

#### `UI.GetHovered()`

The topmost element that takes the pointer under it (nil when none).

- returns: `GuiElement?`

#### `UI.GetNavigationEnabled()`

Whether keyboard and controller navigation is on.

- returns: `boolean`

#### `UI.GetSelected()`

The element navigation is on (nil when none).

- returns: `GuiElement?`

#### `UI.GetTypes()`

The element types UI.Create makes, in order.

- returns: `string[]`

#### `UI.IsPointerOverGui()`

Whether the pointer is on the GUI this frame (over an element that takes it, holding one, or anywhere while a Modal shows): the game's mouse buttons and wheel are blocked then.

- returns: `boolean`

#### `UI.SetNavigationEnabled(enabled)`

Turns keyboard and controller navigation on or off: Tab / Shift+Tab, the arrow keys and the D-pad move between controls, Enter, Space or A presses, B steps back; Left / Right change a selected Slider. Off by default; while it is on, the keys it uses do not reach scripts that frame.

- `enabled`: `boolean`

```lua
UI.SetNavigationEnabled(true)
UI.SetSelected(UI.Find("PlayButton"))
```

#### `UI.SetSelected(element?)`

Moves navigation to an element (nil: none). False when it cannot be selected (hidden, disabled, not a control and not Selectable, outside the open Modal).

- `element`: `GuiElement?` (optional, default nil)
- returns: `boolean` — true when selected


### Vector2

2D vectors (screen positions, sizes, directions): plain tables {x, y} with + - * / and ==. The functions take Vector2 values (any table with numbers x and y works).

```lua
local v = Vector2.new(3, 4)
print(Vector2.magnitude(v)) --> 5
local w = v * 2 + Vector2.one
```

| Property | Type | Access | Summary |
|---|---|---|---|
| `down` | `Vector2` | read | (0, -1). |
| `left` | `Vector2` | read | (-1, 0). |
| `one` | `Vector2` | read | (1, 1). |
| `right` | `Vector2` | read | (1, 0). |
| `up` | `Vector2` | read | (0, 1). |
| `zero` | `Vector2` | read | (0, 0), a new value each time. |

#### `Vector2.add(a, b)`

a + b.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `Vector2`

#### `Vector2.angle(a, b)`

Degrees from a to b, -180 to 180 (counter-clockwise positive).

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `number`

#### `Vector2.clampMagnitude(v, maxLength)`

v shortened to at most maxLength.

- `v`: `Vector2`
- `maxLength`: `number`
- returns: `Vector2`

#### `Vector2.cross(a, b)`

The z of the 3D cross product: positive when b is counter-clockwise from a.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `number`

#### `Vector2.distance(a, b)`

The distance between two points.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `number`

#### `Vector2.dot(a, b)`

The dot product.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `number`

#### `Vector2.fromAngle(degrees)`

The unit vector at this angle (degrees, 0 = (1, 0)).

- `degrees`: `number`
- returns: `Vector2`

#### `Vector2.lerp(a, b, t)`

a + (b - a) * t (t is not clamped).

- `a`: `Vector2`
- `b`: `Vector2`
- `t`: `number`
- returns: `Vector2`

#### `Vector2.magnitude(v)`

Its length.

- `v`: `Vector2`
- returns: `number`

#### `Vector2.max(a, b)`

The larger of each component.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `Vector2`

#### `Vector2.min(a, b)`

The smaller of each component.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `Vector2`

#### `Vector2.moveTowards(current, target, maxDelta)`

current moved towards target by at most maxDelta.

- `current`: `Vector2`
- `target`: `Vector2`
- `maxDelta`: `number`
- returns: `Vector2`

#### `Vector2.mul(v, scale)`

v times a number.

- `v`: `Vector2`
- `scale`: `number`
- returns: `Vector2`

#### `Vector2.new(x?, y?)`

A new vector; no arguments for (0, 0).

- `x`: `number` (optional, default 0)
- `y`: `number` (optional, default 0)
- returns: `Vector2`

#### `Vector2.normalize(v)`

The same direction with length 1 ((0, 0) stays (0, 0)).

- `v`: `Vector2`
- returns: `Vector2`

#### `Vector2.perpendicular(v)`

v turned 90 degrees counter-clockwise: (-y, x).

- `v`: `Vector2`
- returns: `Vector2`

#### `Vector2.reflect(v, normal)`

v mirrored off a surface with this normal (length 1).

- `v`: `Vector2`
- `normal`: `Vector2`
- returns: `Vector2`

#### `Vector2.rotate(v, degrees)`

v turned by degrees (counter-clockwise).

- `v`: `Vector2`
- `degrees`: `number`
- returns: `Vector2`

#### `Vector2.sqrMagnitude(v)`

Its length squared (cheaper; for comparisons).

- `v`: `Vector2`
- returns: `number`

#### `Vector2.sub(a, b)`

a - b.

- `a`: `Vector2`
- `b`: `Vector2`
- returns: `Vector2`


### Vector4

Four-component vectors: plain tables {x, y, z, w} with + - * / and ==.

| Property | Type | Access | Summary |
|---|---|---|---|
| `one` | `Vector4` | read | (1, 1, 1, 1). |
| `zero` | `Vector4` | read | (0, 0, 0, 0). |

#### `Vector4.distance(a, b)`

The distance between two points.

- `a`: `Vector4`
- `b`: `Vector4`
- returns: `number`

#### `Vector4.dot(a, b)`

The dot product.

- `a`: `Vector4`
- `b`: `Vector4`
- returns: `number`

#### `Vector4.lerp(a, b, t)`

a + (b - a) * t.

- `a`: `Vector4`
- `b`: `Vector4`
- `t`: `number`
- returns: `Vector4`

#### `Vector4.magnitude(v)`

Its length.

- `v`: `Vector4`
- returns: `number`

#### `Vector4.new(x?, y?, z?, w?)`

A new vector; no arguments for (0, 0, 0, 0).

- `x`: `number` (optional, default 0)
- `y`: `number` (optional, default 0)
- `z`: `number` (optional, default 0)
- `w`: `number` (optional, default 0)
- returns: `Vector4`

#### `Vector4.normalize(v)`

The same direction with length 1.

- `v`: `Vector4`
- returns: `Vector4`


### math

Additions to Lua's math library (with math.clamp, math.lerp, math.sign and math.round that the sandbox already adds).

#### `math.approximately(a, b, epsilon?)`

Whether a and b are equal within epsilon (relative to their size; default 1e-6).

- `a`: `number`
- `b`: `number`
- `epsilon`: `number` (optional, default 1E-06)
- returns: `boolean`

#### `math.deltaAngle(current, target)`

The shortest difference between two angles in degrees (-180 to 180).

- `current`: `number`
- `target`: `number`
- returns: `number`

#### `math.inverseLerp(a, b, value)`

Where value is between a and b, as a fraction (0 at a, 1 at b; not clamped).

- `a`: `number`
- `b`: `number`
- `value`: `number`
- returns: `number`

#### `math.isFinite(x)`

Whether x is a number that is neither NaN nor infinite.

- `x`: `any`
- returns: `boolean`

#### `math.isNaN(x)`

Whether x is NaN.

- `x`: `any`
- returns: `boolean`

#### `math.lerpAngle(a, b, t)`

Interpolates angles in degrees the short way around.

- `a`: `number`
- `b`: `number`
- `t`: `number`
- returns: `number`

#### `math.moveTowards(current, target, maxDelta)`

current moved towards target by at most maxDelta.

- `current`: `number`
- `target`: `number`
- `maxDelta`: `number`
- returns: `number`

#### `math.pingPong(t, length)`

t bounced back and forth between 0 and length.

- `t`: `number`
- `length`: `number`
- returns: `number`

#### `math.remap(value, fromMin, fromMax, toMin, toMax)`

value moved from the range fromMin..fromMax to toMin..toMax (not clamped).

- `value`: `number`
- `fromMin`: `number`
- `fromMax`: `number`
- `toMin`: `number`
- `toMax`: `number`
- returns: `number`

#### `math.smoothDamp(current, target, velocity, smoothTime, deltaTime, maxSpeed?)`

A critically damped spring towards target: the new value and velocity (keep the velocity for the next frame).

- `current`: `number`
- `target`: `number`
- `velocity`: `number`
- `smoothTime`: `number`
- `deltaTime`: `number`
- `maxSpeed`: `number?` (optional, default nil)
- returns: `number, number`

#### `math.smoothstep(edge0, edge1, x)`

0 below edge0, 1 above edge1, a smooth S-curve between.

- `edge0`: `number`
- `edge1`: `number`
- `x`: `number`
- returns: `number`

#### `math.wrap(value, length)`

value kept in 0..length by wrapping around (math.wrap(370, 360) is 10).

- `value`: `number`
- `length`: `number`
- returns: `number`


## Generated types

### TweenHandle

A tween made by Tween.Create: properties of a GUI element moving to goal values over time.

| Property | Type | Access | Summary |
|---|---|---|---|
| `Element` | `GuiElement` | read | The element it moves. |
| `State` | `string` | read | "Created", "Playing", "Paused", "Completed" or "Cancelled". |

#### `TweenHandle:Cancel()`

Stops it for good where it is (OnCompleted does not fire).


#### `TweenHandle:OnCompleted(callback)` (event)

Runs when it reaches its end (after its repeats).

- callback: `function()`; returns a `Connection` (`:Disconnect()`).

#### `TweenHandle:Pause()`

Stops it where it is; Play resumes.


#### `TweenHandle:Play()`

Starts (or resumes) it. Playing again after it completed starts over from the element's values now.



## Extensions of engine values

Members the generated API adds to values the sandbox already has (a GUI element, a scene object). Each section names the element types it applies to.

### GuiElement (GuiButton)

Applies to: Button.

| Property | Type | Access | Summary |
|---|---|---|---|
| `FontWeight` | `FontWeight` | read/write | The label's font: Regular, SemiBold or Monospace. |
| `HoverColor` | `Color` | read/write | The background while the pointer is over it (fully transparent: a little lighter, automatically). Tweenable. |
| `Icon` | `string` | read/write | A picture shown left of the label (a project image "Assets/..."; empty: none). |
| `PressedColor` | `Color` | read/write | The background while it is held (fully transparent: a little darker, automatically). Tweenable. |


### GuiElement (GuiDropdown)

Applies to: Dropdown.

| Property | Type | Access | Summary |
|---|---|---|---|
| `BackgroundColor` | `Color` | read/write | The button's and the list's colour. Tweenable. |
| `Enabled` | `boolean` | read/write | Whether the player can open it. |
| `FontSize` | `integer` | read/write | The text size in pixels (8 to 72). Range: from 8 to 72. |
| `MaxVisibleOptions` | `integer` | read/write | How many options the open list shows before it scrolls (1 to 50). Range: from 1 to 50. |
| `Options` | `string[]` | read/write | The choices, in order (at most 1000, each at most 200 characters). |
| `Placeholder` | `string` | read/write | Shown while nothing is chosen. |
| `Selected` | `string?` | read | The chosen option (nil when none). |
| `SelectedIndex` | `integer` | read/write | The chosen option's position in Options (1 is the first; 0: none chosen). Range: at least 0. |
| `TextColor` | `Color` | read/write | The text colour. Tweenable. |


### GuiElement (GuiElement)

Applies to: every element type.

| Property | Type | Access | Summary |
|---|---|---|---|
| `Active` | `boolean` | read/write | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `Alpha` | `number` | read/write | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). Range: from 0 to 1. Tweenable. |
| `AspectRatio` | `number` | read/write | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. Range: from 0 to 1000. |
| `AutoSize` | `AutoSize` | read/write | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `BorderColor` | `Color` | read/write | The outline's colour. Tweenable. |
| `BorderSize` | `number` | read/write | The outline's width in pixels (0: none), drawn inside the element's box. Range: from 0 to 1000. Tweenable. |
| `ClipsChildren` | `boolean` | read/write | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `CornerRadius` | `number` | read/write | Rounded corners: the radius in pixels (0: square). Range: from 0 to 10000. Tweenable. |
| `Draggable` | `boolean` | read/write | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `GradientColor` | `Color` | read/write | The colour the background fades to. Tweenable. |
| `GradientEnabled` | `boolean` | read/write | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | `number` | read/write | The fade's direction in degrees: 0 left to right, 90 top to bottom. Tweenable. |
| `GridCellSize` | `Vector2` | read/write | Each cell's size in a Grid layout, in pixels. Range: at least 0. |
| `GridColumns` | `integer` | read/write | Cells per row in a Grid layout (0: as many as fit). Range: from 0 to 1000. |
| `Layout` | `LayoutMode` | read/write | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | `LayoutAlign` | read/write | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | `LayoutJustify` | read/write | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | `integer` | read/write | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | `number` | read/write | Pixels between the children of a Layout. Range: from 0 to 10000. |
| `Margin` | `number` | read/write | Space kept around the element in the parent's Layout, in pixels. Range: from 0 to 10000. |
| `MaxSize` | `Vector2` | read/write | The largest size in pixels (0 on an axis: no limit). Range: at least 0. |
| `MinSize` | `Vector2` | read/write | The smallest size in pixels (0 on an axis: no limit). Range: at least 0. |
| `Modal` | `boolean` | read/write | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `PaddingBottom` | `number` | read/write | Space inside the bottom edge kept free of children, in pixels. Range: from 0 to 10000. |
| `PaddingLeft` | `number` | read/write | Space inside the left edge kept free of children, in pixels. Range: from 0 to 10000. |
| `PaddingRight` | `number` | read/write | Space inside the right edge kept free of children, in pixels. Range: from 0 to 10000. |
| `PaddingTop` | `number` | read/write | Space inside the top edge kept free of children, in pixels. Range: from 0 to 10000. |
| `Selectable` | `boolean` | read/write | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `ShadowColor` | `Color` | read/write | The shadow's colour and strength (its alpha). Tweenable. |
| `ShadowOffset` | `Vector2` | read/write | How far the shadow is moved, in pixels (down is positive). Tweenable. |
| `ShadowSize` | `number` | read/write | A soft shadow behind the element: its blur in pixels (0: none). Range: from 0 to 500. Tweenable. |
| `Tooltip` | `string` | read/write | Text shown in a small box while the pointer rests on the element (empty: none). |


### GuiElement (GuiElementEvents)

| Property | Type | Access | Summary |
|---|---|---|---|
| `AnchorPoint` | `Vector2` | read/write | Which point of the element sits at Position: Vector2, 0 to 1 on each axis ((0.5, 0.5): its centre). The same as GetAnchor / SetAnchor. Range: from 0 to 1. |
| `Position` | `Dim2` | read/write | Where the element's AnchorPoint sits in its parent: Dim2 (xScale, xOffset, yScale, yOffset). The same as GetPosition / SetPosition. Tweenable. |
| `Size` | `Dim2` | read/write | Width and height: Dim2 (xScale, xOffset, yScale, yOffset) of the parent. The same as GetSize / SetSize. Tweenable. |

#### `GuiElement:GetAbsolutePosition()`

Where the element is on screen now: its top-left in GUI pixels, as last laid out (0, 0 when it was not laid out yet).

- returns: `Vector2`

#### `GuiElement:GetAbsoluteSize()`

The element's size on screen now in GUI pixels, as last laid out.

- returns: `Vector2`

#### `GuiElement:IsHovered()`

Whether the pointer is over this element now (it is the topmost element taking the pointer there).

- returns: `boolean`

#### `GuiElement:OnDeselected(callback)` (event)

Runs when keyboard / controller navigation leaves the element.

- callback: `function()`; returns a `Connection` (`:Disconnect()`).

#### `GuiElement:OnDrag(callback)` (event)

Runs while a Draggable element moves (dx, dy: how far since the last time).

- callback: `function(x, y, dx, dy)`; returns a `Connection` (`:Disconnect()`).

#### `GuiElement:OnDragEnd(callback)` (event)

Runs when a drag ends (the button was released or the element was let go).

- callback: `function(x, y)`; returns a `Connection` (`:Disconnect()`).

#### `GuiElement:OnDragStart(callback)` (event)

Runs when a Draggable element starts following the pointer (x, y: the pointer in GUI pixels).

- callback: `function(x, y)`; returns a `Connection` (`:Disconnect()`).

#### `GuiElement:OnScroll(callback)` (event)

Runs when the wheel turns over the element (delta: notches, up positive). The element must take the pointer (a control, or Active).

- callback: `function(delta)`; returns a `Connection` (`:Disconnect()`).

#### `GuiElement:OnSelected(callback)` (event)

Runs when keyboard / controller navigation moves to the element.

- callback: `function()`; returns a `Connection` (`:Disconnect()`).

#### `GuiElement:OnValueChanged(callback)` (event)

Runs when the player changes the element: a Slider's Value (value: the number), a Toggle's Checked (value: true or false) or a Dropdown's choice (value: SelectedIndex, option: its text). Script changes do not fire it.

- callback: `function(value, option)`; returns a `Connection` (`:Disconnect()`).

```lua
volume:OnValueChanged(function(value)
  Audio.SetMasterVolume(value)
end)
```


### GuiElement (GuiImage)

Applies to: Image.

| Property | Type | Access | Summary |
|---|---|---|---|
| `ImageColor` | `Color` | read/write | A colour the picture is multiplied by (white: as it is; its alpha fades the picture). Tweenable. |
| `ScaleMode` | `ScaleMode` | read/write | How the picture fills its box: Stretch, Fit (whole picture) or Crop (box filled). |


### GuiElement (GuiProgressBar)

Applies to: ProgressBar.

| Property | Type | Access | Summary |
|---|---|---|---|
| `BackgroundColor` | `Color` | read/write | The empty part's colour. Tweenable. |
| `FillColor` | `Color` | read/write | The filled part's colour. Tweenable. |
| `FontSize` | `integer` | read/write | The percentage's size in pixels (8 to 72). Range: from 8 to 72. |
| `MaxValue` | `number` | read/write | The value of a full bar. |
| `MinValue` | `number` | read/write | The value of an empty bar. |
| `Orientation` | `Orientation` | read/write | Horizontal (fills left to right) or Vertical (bottom to top). |
| `ShowText` | `boolean` | read/write | Whether the percentage is written on the bar. |
| `TextColor` | `Color` | read/write | The percentage's colour. Tweenable. |
| `Value` | `number` | read/write | How full it is, kept from MinValue to MaxValue. Tweenable. |


### GuiElement (GuiScrollFrame)

Applies to: ScrollFrame.

| Property | Type | Access | Summary |
|---|---|---|---|
| `AutomaticCanvasSize` | `boolean` | read/write | Whether the content grows to fit the children (CanvasSize then only sets the least). |
| `BackgroundColor` | `Color` | read/write | The background colour (alpha 0: none). Tweenable. |
| `CanvasPosition` | `Vector2` | read/write | How far the content is scrolled, in pixels from its top-left (kept inside the content). Tweenable. |
| `CanvasSize` | `Dim2` | read/write | The scrolled content's size, relative to the ScrollFrame (default: as wide, twice as tall). |
| `ScrollBarColor` | `Color` | read/write | The scroll bars' colour. |
| `ScrollBarThickness` | `number` | read/write | The scroll bars' thickness in pixels (0: hidden, scrolling still works). Range: from 0 to 100. |
| `ScrollingDirection` | `ScrollDirection` | read/write | Which ways it scrolls: Vertical, Horizontal or Both. |
| `ScrollingEnabled` | `boolean` | read/write | Whether the player can scroll it (scripts can always set CanvasPosition). |


### GuiElement (GuiSlider)

Applies to: Slider.

| Property | Type | Access | Summary |
|---|---|---|---|
| `Enabled` | `boolean` | read/write | Whether the player can change it. |
| `FillColor` | `Color` | read/write | The filled part's colour (from the start to the knob). Tweenable. |
| `KnobColor` | `Color` | read/write | The knob's colour. Tweenable. |
| `KnobSize` | `number` | read/write | The knob's diameter in pixels. Range: from 0 to 200. |
| `MaxValue` | `number` | read/write | The value at the end of the track. |
| `MinValue` | `number` | read/write | The value at the start of the track. |
| `Orientation` | `Orientation` | read/write | Horizontal (left to right) or Vertical (bottom to top). |
| `Step` | `number` | read/write | The value moves in steps of this size (0: smoothly). Range: at least 0. |
| `TrackColor` | `Color` | read/write | The track's colour. Tweenable. |
| `Value` | `number` | read/write | The value, kept from MinValue to MaxValue (and on a Step). Tweenable. |


### GuiElement (GuiText)

Applies to: Text.

| Property | Type | Access | Summary |
|---|---|---|---|
| `FontWeight` | `FontWeight` | read/write | The font: Regular, SemiBold or Monospace. |
| `LineSpacing` | `number` | read/write | Distance between wrapped lines, as a multiple of the font's line height (0.5 to 3). Range: from 0.5 to 3. |
| `TextTruncate` | `boolean` | read/write | Whether text that does not fit ends with "...". |
| `TextWrapped` | `boolean` | read/write | Whether long text continues on the next lines (else one line, cut at the box). |


### GuiElement (GuiTextBox)

Applies to: TextBox.

| Property | Type | Access | Summary |
|---|---|---|---|
| `MultiLine` | `boolean` | read/write | Whether the box holds several lines (Enter starts a new line; Ctrl+Enter submits) and wraps its text. |


### GuiElement (GuiToggle)

Applies to: Toggle.

| Property | Type | Access | Summary |
|---|---|---|---|
| `AccentColor` | `Color` | read/write | The colour of the mark (or the switch's track) while on. Tweenable. |
| `BoxColor` | `Color` | read/write | The box's (or the switch's track's) colour while off. Tweenable. |
| `Checked` | `boolean` | read/write | Whether it is on. |
| `Enabled` | `boolean` | read/write | Whether the player can change it. |
| `FontSize` | `integer` | read/write | The label's size in pixels (8 to 72). Range: from 8 to 72. |
| `Group` | `string` | read/write | Radio buttons with the same Group (and parent) are exclusive: checking one unchecks the others. |
| `Style` | `ToggleStyle` | read/write | Checkbox, Switch or Radio. |
| `Text` | `string` | read/write | The label beside the box. |
| `TextColor` | `Color` | read/write | The label's colour. Tweenable. |


## Enums

Enum values are strings (`element.Layout = "Vertical"`); a wrong one is an error listing the valid ones.

### AutoSize

Which sides of an element grow to fit its content: None, Width, Height or Both.

`"None"`, `"Width"`, `"Height"`, `"Both"`

### FontWeight

A GUI font: Regular, SemiBold or Monospace.

`"Regular"`, `"SemiBold"`, `"Monospace"`

### GamepadAxis

A controller axis: LeftX/LeftY/RightX/RightY from -1 to 1 (y up positive), LeftTrigger/RightTrigger from 0 to 1.

`"LeftX"`, `"LeftY"`, `"RightX"`, `"RightY"`, `"LeftTrigger"`, `"RightTrigger"`

### GamepadButton

A controller button in the standard layout (A is the bottom face button, Y the top one).

`"A"`, `"B"`, `"X"`, `"Y"`, `"LeftBumper"`, `"RightBumper"`, `"Back"`, `"Start"`, `"Guide"`, `"LeftStick"`, `"RightStick"`, `"DPadUp"`, `"DPadRight"`, `"DPadDown"`, `"DPadLeft"`

### GamepadStick

One stick of a controller.

`"Left"`, `"Right"`

### LayoutAlign

Where children sit across a layout: Start, Center, End or Stretch.

`"Start"`, `"Center"`, `"End"`, `"Stretch"`

### LayoutJustify

Where children sit along a layout: Start, Center, End or SpaceBetween.

`"Start"`, `"Center"`, `"End"`, `"SpaceBetween"`

### LayoutMode

How an element arranges its children: None (each by its Position), Vertical, Horizontal or Grid.

`"None"`, `"Vertical"`, `"Horizontal"`, `"Grid"`

### Orientation

Horizontal or Vertical.

`"Horizontal"`, `"Vertical"`

### ScaleMode

How a picture fills its box: Stretch, Fit (all of it) or Crop (box filled).

`"Stretch"`, `"Fit"`, `"Crop"`

### ScrollDirection

Which ways a ScrollFrame scrolls: Vertical, Horizontal or Both.

`"Vertical"`, `"Horizontal"`, `"Both"`

### ToggleStyle

How a Toggle looks: Checkbox, Switch or Radio.

`"Checkbox"`, `"Switch"`, `"Radio"`

## Structs

Plain tables; an unknown field is an error (a misspelt option never goes unnoticed).

### TweenInfo

How a tween moves. Every field is optional.

| Field | Type | Summary |
|---|---|---|
| `Time` | `number` | Seconds from start to end (default 1; 0: at once). Range: from 0 to 3600. |
| `Easing` | `string` | The curve: an Easing name such as "QuadOut" (default), "Linear", "BackOut" (see Easing.names()). |
| `Delay` | `number` | Seconds to wait before starting (default 0). Range: from 0 to 3600. |
| `RepeatCount` | `integer` | Extra times it plays after the first (default 0; -1: forever). Range: from -1 to 1000000. |
| `Reverses` | `boolean` | Whether each play goes back to the start afterwards (default false). |
| `Unscaled` | `boolean` | Whether it uses real time, ignoring Time.SetTimeScale (default false). |

## Handwritten member lists

The sandbox's own tables (the API before the generated layer, and the Lua standard libraries as the sandbox offers them).

### Atmosphere

| Member | Kind | Summary |
|---|---|---|
| `AmbientColor: string` | Property | "#RRGGBB". |
| `AmbientIntensity: number` | Property | 0 to 2. |
| `AmbientMode: string` | Property | "Sky" (ambient from above, GroundColor from below) or "Flat" (Universal renderer). |
| `Contrast: number` | Property | 0.5 to 1.5. |
| `Enabled: boolean` | Property | Atmosphere on (off: the plain environment). |
| `Exposure: number` | Property | Brightness in stops, -3 to 3. |
| `FogColor: string` | Property | "#RRGGBB". |
| `FogDensity: number` | Property | 0 to 1. |
| `FogEnabled: boolean` | Property | Fog on or off. |
| `FogEnd: number` | Property | Distance where fog is full, 1 to 2000 (beyond FogStart). |
| `FogStart: number` | Property | Distance where fog begins, 0 to 1999. |
| `GroundColor: string` | Property | "#RRGGBB": ambient light from below in Sky mode (Universal renderer). |
| `Haze: number` | Property | Distance haze, 0 to 1. |
| `HorizonColor: string` | Property | "#RRGGBB". |
| `ReflectionIntensity: number` | Property | Sky reflections on smooth and metal surfaces, 0 to 2 (Universal renderer). |
| `Saturation: number` | Property | 0 to 2. |
| `SkyColor: string` | Property | "#RRGGBB". |
| `SkyIntensity: number` | Property | 0 to 3. |
| `SunColor: string` | Property | "#RRGGBB". |
| `SunDiscSize: number` | Property | 0 to 3. |
| `SunElevation: number` | Property | Degrees above the horizon, -10 to 90. |
| `SunHeading: number` | Property | Compass degrees, 0 to 359. |
| `SunIntensity: number` | Property | 0 to 4. |

### Audio

| Member | Kind | Summary |
|---|---|---|
| `CreateBus(name)` | Function | A new bus feeding Master (up to 32). |
| `GetBusVolume(bus) -> number` | Function | A bus's volume. |
| `GetBuses() -> {string}` | Function | The bus names, Master first. |
| `GetSounds() -> {string}` | Function | The project's sounds (Assets/Sounds/*.wav). |
| `Play(path, options?) -> Sound` | Function | Plays a project WAV file (options: Volume, Pitch, Loop, Bus, Position, MinDistance, MaxDistance, Pan, FadeIn, StartTime). |
| `PlayAt(path, position, options?) -> Sound` | Function | Plays a sound heard from a point in the world. |
| `Preload(path)` | Function | Loads a sound ahead of its first play (no hitch then). |
| `SetBusEffect(bus, effect, settings | nil)` | Function | LowPass/HighPass { Cutoff }, Echo { Delay, Feedback, Mix }, Reverb { Room, Damping, Mix }; nil removes it. |
| `SetBusMuted(bus, muted)` | Function | Silences a bus (or not). |
| `SetBusVolume(bus, volume)` | Function | A bus's volume, 0 to 2 (Master, Music, Effects, Ambient, UI or a made one). |
| `StopAll()` | Function | Stops every sound. |

### Camera

| Member | Kind | Summary |
|---|---|---|
| `FieldOfView: number` | Property | Vertical field of view in degrees (10 to 120). |
| `Forward: Vector3` | Property | The direction the camera looks (set a direction to turn it). |
| `LookAt(x, y, z)` | Function | Turns the camera to look at a point. |
| `Position: Vector3` | Property | Where the camera is (placing it takes it from the fly controls until Stop). |
| `Right: Vector3` | Property | The camera's right (read-only). |
| `Rotation: Vector3` | Property | x: pitch (-89 to 89, up is positive), y: yaw in degrees, z: always 0. |
| `ScreenPointToRay(x, y)` | Function | Returns the origin and direction of the ray through a screen point (e.g. the mouse). |
| `Up: Vector3` | Property | The camera's up (read-only). |
| `ViewportHeight: number` | Property | The view's height in pixels (read-only). |
| `ViewportWidth: number` | Property | The view's width in pixels (read-only). |
| `WorldToScreen(x, y, z)` | Function | Returns the screen x, y of a world point and whether it is on screen. |

### CameraPlayback

| Member | Kind | Summary |
|---|---|---|
| `OnFinished(function(camera) ... end)` | Function | Runs when the path ends. |
| `Playing: boolean` | Property | Whether it still moves (read-only). |
| `Progress: number` | Property | 0 at the start, 1 at the end (read-only). |
| `Stop()` | Function | Stops the movement. |

### Cameras

| Member | Kind | Summary |
|---|---|---|
| `Create(name, options?)` | Function | A named camera (Position, Rotation, LookAt, FieldOfView). |
| `CreateFeed(camera, options?)` | Function | Renders a camera into an image for GUI Images ("camera:Name"): true, or false and why. |
| `FeedsSupported: boolean` | Property | Whether this renderer can draw camera feeds (read-only). |
| `Find(name)` | Function | A camera by name, or nil. |
| `GetActive()` | Function | The camera shown, or nil for the gameplay camera. |
| `GetAll()` | Function | Every named camera. |
| `OnActivated(function(camera, previous) ... end)` | Function | Runs (next frame) when the shown camera changes. |
| `SetActive(camera?, options?)` | Function | Shows a camera (nil: the gameplay camera), blending over Blend seconds. |
| `Shake(intensity, duration?, frequency?)` | Function | Shakes what is shown, fading out. |

### Canvas

| Member | Kind | Summary |
|---|---|---|
| `Clear(color?)` | Function | Fills it with a colour ("#RRGGBB" or "#RRGGBBAA"; default: transparent). |
| `DrawCircle(x, y, radius, color, thickness?)` | Function | A ring. |
| `DrawImage(path, x, y, width?, height?)` | Function | A project image ("Assets/Textures/logo.png"), scaled into the rectangle (default: its own size). |
| `DrawLine(x1, y1, x2, y2, color, thickness?)` | Function | A line with soft edges. |
| `DrawRect(x, y, width, height, color, thickness?)` | Function | A rectangle's outline. |
| `DrawText(text, x, y, size?, color?)` | Function | Text with its top left at x, y, size pixels tall (default 16, white). |
| `FillCircle(x, y, radius, color)` | Function | A filled circle with soft edges. |
| `FillRect(x, y, width, height, color)` | Function | A filled rectangle (half-transparent colours blend). |
| `GetPixel(x, y) -> string` | Function | A pixel's colour as "#RRGGBBAA". |
| `Height: number` | Property | Pixels down (read-only). |
| `SetPixel(x, y, color)` | Function | One pixel (0, 0 is the top left). |
| `Width: number` | Property | Pixels across (read-only). |

### Chat

| Member | Kind | Summary |
|---|---|---|
| `Block(senderId)` | Function | As Mute; a networked transport would also stop them seeing yours (Wisko is local only). |
| `CreateChannel(name, options?)` | Function | A new channel (MaxLength, HistorySize, PlayersCanSend). |
| `DefaultChannel: string` | Property | "General" (read-only). |
| `DisableDefaultUI()` | Function | Removes the ready-made chat window. |
| `EnableDefaultUI(options?)` | Function | The ready-made chat window (Channel, FontSize, Width, Height, FocusKey, Placeholder). |
| `GetChannel(name)` | Function | A channel by name, or nil. |
| `GetChannels()` | Function | Every channel, "General" first. |
| `GetHistory(channel?, count?)` | Function | A channel's recent messages, oldest first. |
| `IsBlocked(senderId)` | Function | Whether a sender is blocked. |
| `IsMuted(senderId)` | Function | Whether a sender is muted. |
| `IsNetworked: boolean` | Property | false: Wisko has no networking (read-only). |
| `LocalPlayer: table` | Property | { Id, Name } of the person playing (read-only). |
| `Mute(senderId)` | Function | Hides a sender's messages from the local player (a message's Sender works too). |
| `OnMessage(function(message) ... end, channel?)` | Function | Runs for every delivered message (of one channel when given), the frame after it was sent. |
| `Post(text, options?)` | Function | The game's own message, Kind "System" (options: a channel name, or Channel and SenderName for an NPC): its id, or nil and why. |
| `Send(text, channel?)` | Function | The local player says text (default channel "General"): the message's id, or nil and why (too fast, empty). |
| `SetFilter(function(message) ... end)` | Function | Sees every message first: nil or true keeps it, false withholds it, a string replaces its text. |
| `SetPlayerName(name)` | Function | The local player's chat name (not a reserved name such as "System"): true, or false and why. |
| `SetRateLimit(burst, perSecond)` | Function | How fast the local player may send (default: 5 at once, then 1 per second). |
| `Transport: string` | Property | "Local": messages never leave this machine (read-only). |
| `Unblock(senderId)` | Function | Undoes Block. |
| `Unmute(senderId)` | Function | Shows a muted sender's messages again. |

### ChatChannel

| Member | Kind | Summary |
|---|---|---|
| `Count: number` | Property | Messages in its history (read-only). |
| `GetHistory(count?)` | Function | Its recent messages, oldest first. |
| `HistorySize: number` | Property | How many recent messages it keeps (read-only). |
| `MaxLength: number` | Property | The longest message (read-only). |
| `Name: string` | Property | The channel's name (read-only). |
| `OnMessage(function(message) ... end)` | Function | Runs for every message delivered here. |
| `PlayersCanSend: boolean` | Property | Whether players may send here (read-only). |
| `Post(text, options?)` | Function | The game's own message here (SenderName for an NPC): its id, or nil and why. |
| `Send(text)` | Function | The local player says text here: the message's id, or nil and why. |

### ChatMessage

| Member | Kind | Summary |
|---|---|---|
| `Channel: string` | Property | The channel's name. |
| `Id: number` | Property | The message's number (unique in the session). |
| `Kind: string` | Property | "Player" (typed by a player) or "System" (the game's own Chat.Post). |
| `Sender: table` | Property | { Id, Name } of who sent it. |
| `Text: string` | Property | What was said (one line, cleaned). |
| `Time: number` | Property | Seconds since Play started when it was sent. |
| `Timestamp: number` | Property | When it was sent, in Unix seconds (UTC). |

### ChatSender

| Member | Kind | Summary |
|---|---|---|
| `Id: string` | Property | "local" (the person playing), "system" or "npc:Name". |
| `Name: string` | Property | The name shown. |

### Color

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `black (read-only)` | Property | (0, 0, 0). |
| `blue (read-only)` | Property | (0, 0, 1). |
| `Color.brighten(c, amount)` | Function | Lighter (amount > 0, towards white) or darker (amount < 0), -1 to 1. |
| `clear (read-only)` | Property | Fully transparent black. |
| `cyan (read-only)` | Property | (0, 1, 1). |
| `Color.fromHSV(h, s, v, a?)` | Function | A colour from hue (degrees), saturation and value (0 to 1). |
| `Color.fromHex(hex)` | Function | A colour from "#RGB", "#RRGGBB" or "#RRGGBBAA". |
| `Color.fromRGB(r, g, b, a?)` | Function | A colour from 0 to 255 per channel (alpha 0 to 1, default 1). |
| `gray (read-only)` | Property | (0.5, 0.5, 0.5). |
| `green (read-only)` | Property | (0, 1, 0). |
| `Color.lerp(a, b, t)` | Function | a + (b - a) * t per channel. |
| `magenta (read-only)` | Property | (1, 0, 1). |
| `Color.new(r, g, b, a?)` | Function | A colour from r, g, b (and a, default 1), each 0 to 1. |
| `orange (read-only)` | Property | (1, 0.5, 0). |
| `red (read-only)` | Property | (1, 0, 0). |
| `Color.toHSV(c)` | Function | Hue (degrees), saturation and value. |
| `Color.toHex(c)` | Function | "#RRGGBB" (or "#RRGGBBAA" when not opaque). |
| `white (read-only)` | Property | (1, 1, 1). |
| `Color.withAlpha(c, a)` | Function | The same colour with another alpha. |
| `yellow (read-only)` | Property | (1, 1, 0). |

### Connection

| Member | Kind | Summary |
|---|---|---|
| `Connected: boolean` | Property | Whether the function is still connected (read-only). |
| `Disconnect()` | Function | Stops the function from running (doing it again does nothing). |

### Contact

| Member | Kind | Summary |
|---|---|---|
| `IsEnvironment: boolean` | Property | Whether the other side is the environment (read-only). |
| `Normal: Vector3` | Property | The surface direction pointing toward this object; nil for a trigger (read-only). |
| `Point: Vector3` | Property | Where the two touch (read-only). |
| `RelativeVelocity: Vector3` | Property | How fast this object moves relative to the other at the contact (read-only). |

### DebugDraw

| Member | Kind | Summary |
|---|---|---|
| `Box(center, size, color?, seconds?, rotation?)` | Function | A box's edges. |
| `Clear()` | Function | Removes every debug line. |
| `Count: number` | Property | Lines shown now (read-only). |
| `Line(a, b, color?, seconds?)` | Function | A line from a to b ("#RRGGBB"; 0 seconds: this frame). |
| `Path(points, color?, seconds?)` | Function | Lines through points (a list, a Path or a navigation path). |
| `Point(point, size?, color?, seconds?)` | Function | A small cross. |
| `Ray(origin, direction, color?, seconds?)` | Function | A line from origin along direction. |
| `Sphere(center, radius, color?, seconds?)` | Function | Three circles around a point. |

### Decals

| Member | Kind | Summary |
|---|---|---|
| `Spawn(position, normal, options?) -> ScriptObject?` | Function | Places a decal on whatever surface lies under the point (within Depth); returns that object, or nil. |

### Dim2

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Dim2.fromOffset(x, y)` | Function | Pixels only. |
| `Dim2.fromScale(x, y)` | Function | Fractions of the parent only. |
| `Dim2.lerp(a, b, t)` | Function | a + (b - a) * t per component. |
| `Dim2.new(xScale?, xOffset?, yScale?, yOffset?)` | Function | A Dim2; no arguments for all zeros. |

### Easing

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Easing.evaluate(name, t)` | Function | The eased fraction for t (clamped to 0..1) along the named curve. |
| `Easing.names()` | Function | Every curve's name, sorted. |

### Events

| Member | Kind | Summary |
|---|---|---|
| `Emit(name, ...)` | Function | Sends an event with values (nil, booleans, numbers, strings, vectors, objects, GUI elements, plain tables: copied) to every script; delivered next frame. |
| `On(name, function(...) ... end)` | Function | Runs the function for every event of this name (this script's). |

### Game

| Member | Kind | Summary |
|---|---|---|
| `Fullscreen: boolean` | Property | Whether the game fills the screen; set it to switch (an exported game remembers the player's choice). |
| `IsExported: boolean` | Property | True in an exported game, false in the editor's Play. Read-only. |
| `Name: string` | Property | The game's name (an exported game: its product name; the editor: the export settings' name, else the project's name). Read-only. |
| `Quit()` | Function | Ends the game after this frame (an exported game closes its window; the editor leaves Play). |
| `Version: string` | Property | The game's version, such as "1.0.0" (the editor: the export settings' version, else ""). Read-only. |

### GameCamera

| Member | Kind | Summary |
|---|---|---|
| `Active: boolean` | Property | Whether it is the camera shown (read-only). |
| `CreateFeed(options?)` | Function | Renders it into an image for GUI Images ("camera:Name"; Width, Height). |
| `Destroy()` | Function | Removes it (the gameplay camera is shown if it was active). |
| `Exists: boolean` | Property | Whether it still exists (read-only). |
| `FieldOfView: number` | Property | Vertical field of view, 10 to 120 degrees. |
| `Follow(object, options?)` | Function | Follows an object every frame (Offset, LookAt, LookOffset, Smoothing). |
| `Following: boolean` | Property | Whether it follows an object (read-only). |
| `Forward: Vector3` | Property | Where it looks (read-only). |
| `HasFeed: boolean` | Property | Whether it renders into an image (read-only). |
| `LookAt(point)` | Function | Turns it to look at a point or object. |
| `Name: string` | Property | Its name (read-only). |
| `PlayPath(path, options?)` | Function | Moves along a Path (Duration or Speed, LookAt, Loop, Easing). |
| `Position: Vector3` | Property | Where it is. |
| `Rotation: Vector3` | Property | x: pitch, y: yaw (degrees); it never rolls. |
| `StopFollowing()` | Function | Stays where it is. |
| `StopPath()` | Function | Stops its path. |

### GameSave

| Member | Kind | Summary |
|---|---|---|
| `Available: boolean` | Property | Whether saving is possible (the game has a project folder; read-only). |
| `Delete(slot)` | Function | Removes a slot: true, or false and why. |
| `Exists(slot)` | Function | Whether the slot has a save. |
| `GetInfo(slot)` | Function | A slot's info (without loading its data), or nil and why. |
| `List()` | Function | Every slot's info. |
| `Load(slot)` | Function | The data and its info { Slot, Version, SavedAt, Metadata, Recovered }, or nil and why. |
| `Save(slot, data, options?)` | Function | Saves plain data in a slot (Version, Metadata): true, or false and why. |

### GameTime

| Member | Kind | Summary |
|---|---|---|
| `After(hours, function() ... end)` | Function | Runs once after that many game hours. |
| `At(hour, function(day) ... end)` | Function | Runs every day when the clock passes that hour. |
| `Clock()` | Function | The time as "HH:MM". |
| `Day: number` | Property | The day, from 1 (read-only). |
| `DayLength: number` | Property | Real seconds per game day at scale 1. |
| `Every(hours, function() ... end)` | Function | Runs every that many game hours. |
| `GetState()` | Function | The clock as plain data (for GameSave). |
| `Hour: number` | Property | The hour of the day, 0 up to 24 with its fraction (read-only). |
| `IsBetween(fromHour, toHour)` | Function | Whether the time of day is in that range (wraps past midnight). |
| `Minute: number` | Property | The minute of the hour (read-only). |
| `OnDayChanged(function(day) ... end)` | Function | Runs when a new day begins. |
| `OnHourChanged(function(hour, day) ... end)` | Function | Runs when a new hour begins. |
| `Pause()` | Function | Stops the clock. |
| `Paused: boolean` | Property | Whether the clock stands still. |
| `Resume()` | Function | Starts it again. |
| `Scale: number` | Property | How fast the clock runs (1 normal, 0 stopped). |
| `Set(day, hour)` | Function | Jumps to a day and hour. |
| `SetState(state)` | Function | Puts a saved clock back. |
| `TimeOfDay: number` | Property | 0 at midnight, 0.5 at noon (read-only). |
| `TotalHours: number` | Property | Game hours since day 1, 00:00 (read-only). |

### Graphics

| Member | Kind | Summary |
|---|---|---|
| `AmbientOcclusion: boolean` | Property | Soft contact shadows in corners. |
| `AmbientOcclusionIntensity: number` | Property | 0 to 4. |
| `Bloom: boolean` | Property | Glow around very bright things. |
| `BloomIntensity: number` | Property | 0 to 5. |
| `BloomRadius: number` | Property | 0 to 1. |
| `BloomThreshold: number` | Property | 0 to 10. |
| `Quality: string` | Property | "Low", "Medium", "High", "Ultra" or "Custom". |
| `Renderer: string` | Property | "Universal" or "Classic" (read-only: the project chooses it). |
| `ShadowDistance: number` | Property | Studs from the camera that the sun's shadows reach, 10 to 2000. |
| `Shadows: boolean` | Property | Real-time shadows. |
| `Stats: RenderStats` | Property | The latest frame's render statistics: a new table each read (read-only; nil = not measured). |
| `Temperature: number` | Property | White balance, -1 (cool) to 1 (warm). |
| `Tint: number` | Property | White balance, -1 (green) to 1 (magenta). |
| `ToneMapping: string` | Property | "None", "Neutral" or "Filmic". |
| `Vignette: boolean` | Property | Darker edges. |
| `VignetteIntensity: number` | Property | 0 to 1. |

### GuiElement

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `AccentColor` | Property | The colour of the mark (or the switch's track) while on. |
| `Active` | Property | Whether the element takes the pointer: it gets OnClick and the other pointer events and blocks the game under it (Buttons, TextBoxes and the new controls always do). |
| `Alpha` | Property | How opaque the element and everything inside it are: 0 invisible (still there) to 1 (fades whole menus). |
| `AnchorPoint` | Property | Which point of the element sits at Position: Vector2, 0 to 1 on each axis ((0.5, 0.5): its centre). The same as GetAnchor / SetAnchor. |
| `AspectRatio` | Property | Width divided by height kept whatever the parent's shape (0: free). The element shrinks to fit its Size box. |
| `AutoSize` | Property | Which sides grow to fit the content: text for text elements, else the children (with Padding). |
| `AutomaticCanvasSize` | Property | Whether the content grows to fit the children (CanvasSize then only sets the least). |
| `BackgroundColor` | Property | The button's and the list's colour. |
| `BorderColor` | Property | The outline's colour. |
| `BorderSize` | Property | The outline's width in pixels (0: none), drawn inside the element's box. |
| `BoxColor` | Property | The box's (or the switch's track's) colour while off. |
| `CanvasPosition` | Property | How far the content is scrolled, in pixels from its top-left (kept inside the content). |
| `CanvasSize` | Property | The scrolled content's size, relative to the ScrollFrame (default: as wide, twice as tall). |
| `Checked` | Property | Whether it is on. |
| `ClearOnSubmit: boolean` | Property | Whether a TextBox empties itself when Enter submits it. |
| `ClipsChildren` | Property | Whether children are cut to this element's box (a ScrollFrame always cuts). |
| `Color: string` | Property | Background colour "#RRGGBB" (Frame, Button and TextBox). |
| `CornerRadius` | Property | Rounded corners: the radius in pixels (0: square). |
| `Destroy()` | Function | Removes it and everything inside it (this Play session). |
| `Draggable` | Property | Whether the player can drag the element with the left button (it moves; OnDragStart, OnDrag and OnDragEnd follow). |
| `Enabled: boolean` | Property | Whether a Button can be clicked. |
| `FillColor` | Property | The filled part's colour. |
| `FindChild(name)` | Function | The first element directly inside it with this name, or nil. |
| `Focus()` | Function | Gives the TextBox the keyboard: true, or false and why. |
| `Focused: boolean` | Property | Whether the TextBox has the keyboard (read-only). |
| `FontSize: number` | Property | Text size in pixels, 8 to 72 (Text, Button and TextBox). |
| `FontWeight` | Property | The label's font: Regular, SemiBold or Monospace. |
| `GuiElement:GetAbsolutePosition()` | Function | Where the element is on screen now: its top-left in GUI pixels, as last laid out (0, 0 when it was not laid out yet). |
| `GuiElement:GetAbsoluteSize()` | Function | The element's size on screen now in GUI pixels, as last laid out. |
| `GetAnchor()` | Function | Returns the anchor point x, y (0 to 1). |
| `GetChildren()` | Function | The elements directly inside it, in order. |
| `GetPosition()` | Function | Returns xScale, xOffset, yScale, yOffset. |
| `GetSize()` | Function | Returns widthScale, widthOffset, heightScale, heightOffset. |
| `GradientColor` | Property | The colour the background fades to. |
| `GradientEnabled` | Property | Whether the background fades from its colour to GradientColor. |
| `GradientRotation` | Property | The fade's direction in degrees: 0 left to right, 90 top to bottom. |
| `GridCellSize` | Property | Each cell's size in a Grid layout, in pixels. |
| `GridColumns` | Property | Cells per row in a Grid layout (0: as many as fit). |
| `Group` | Property | Radio buttons with the same Group (and parent) are exclusive: checking one unchecks the others. |
| `HorizontalAlignment: string` | Property | "Left", "Center" or "Right" (Text). |
| `HoverColor` | Property | The background while the pointer is over it (fully transparent: a little lighter, automatically). |
| `Icon` | Property | A picture shown left of the label (a project image "Assets/..."; empty: none). |
| `Id: number` | Property | The element's Id (read-only). |
| `Image: string` | Property | An Image's picture: a project path ("Assets/Images/Coin.png", PNG or JPEG), or "" for none. |
| `ImageColor` | Property | A colour the picture is multiplied by (white: as it is; its alpha fades the picture). |
| `GuiElement:IsHovered()` | Function | Whether the pointer is over this element now (it is the topmost element taking the pointer there). |
| `KnobColor` | Property | The knob's colour. |
| `KnobSize` | Property | The knob's diameter in pixels. |
| `Layout` | Property | How the children are arranged: None (each by its Position), Vertical or Horizontal (a list) or Grid. |
| `LayoutAlignment` | Property | Where the children sit across the Layout (Stretch: the content area's full width or height). |
| `LayoutJustify` | Property | Where the children sit along the Layout, or SpaceBetween to share the space out. |
| `LayoutOrder` | Property | Order in the parent's Layout (lower first; equal values keep the children's order). |
| `LayoutSpacing` | Property | Pixels between the children of a Layout. |
| `LineSpacing` | Property | Distance between wrapped lines, as a multiple of the font's line height (0.5 to 3). |
| `Margin` | Property | Space kept around the element in the parent's Layout, in pixels. |
| `MaxLength: number` | Property | The longest text a TextBox takes, 1 to 1000 (default 200). |
| `MaxSize` | Property | The largest size in pixels (0 on an axis: no limit). |
| `MaxValue` | Property | The value of a full bar. |
| `MaxVisibleOptions` | Property | How many options the open list shows before it scrolls (1 to 50). |
| `MinSize` | Property | The smallest size in pixels (0 on an axis: no limit). |
| `MinValue` | Property | The value of an empty bar. |
| `Modal` | Property | While visible, only this element and its descendants get the pointer and keyboard focus (a dialog); the game is blocked. |
| `MultiLine` | Property | Whether the box holds several lines (Enter starts a new line; Ctrl+Enter submits) and wraps its text. |
| `Name: string` | Property | The element's name (read-only). |
| `OnClick(function() ... end)` | Function | Runs the function each time the Button is clicked (this Play session). |
| `GuiElement:OnDeselected(callback)` | Function | Runs when keyboard / controller navigation leaves the element. |
| `GuiElement:OnDrag(callback)` | Function | Runs while a Draggable element moves (dx, dy: how far since the last time). |
| `GuiElement:OnDragEnd(callback)` | Function | Runs when a drag ends (the button was released or the element was let go). |
| `GuiElement:OnDragStart(callback)` | Function | Runs when a Draggable element starts following the pointer (x, y: the pointer in GUI pixels). |
| `OnFocusLost(function(submitted) ... end)` | Function | Runs when the TextBox lets go of the keyboard (Enter, Escape, a click elsewhere). |
| `OnFocused(function() ... end)` | Function | Runs when the TextBox gets the keyboard. |
| `OnHoverEnter(function() ... end)` | Function | Runs when the pointer comes over the Button. |
| `OnHoverExit(function() ... end)` | Function | Runs when the pointer leaves the Button. |
| `OnPressed(function() ... end)` | Function | Runs when a press begins on the Button. |
| `OnReleased(function() ... end)` | Function | Runs when the press on the Button ends (released anywhere, or let go). |
| `GuiElement:OnScroll(callback)` | Function | Runs when the wheel turns over the element (delta: notches, up positive). The element must take the pointer (a control, or Active). |
| `GuiElement:OnSelected(callback)` | Function | Runs when keyboard / controller navigation moves to the element. |
| `OnSubmit(function(text) ... end)` | Function | Runs when Enter is pressed in the TextBox (next frame). |
| `GuiElement:OnValueChanged(callback)` | Function | Runs when the player changes the element: a Slider's Value (value: the number), a Toggle's Checked (value: true or false) or a Dropdown's choice (value: SelectedIndex, option: its text). Script changes do not fire it. |
| `Opacity: number` | Property | A Frame's opacity, 0 (invisible) to 1. |
| `Options` | Property | The choices, in order (at most 1000, each at most 200 characters). |
| `Orientation` | Property | Horizontal (fills left to right) or Vertical (bottom to top). |
| `PaddingBottom` | Property | Space inside the bottom edge kept free of children, in pixels. |
| `PaddingLeft` | Property | Space inside the left edge kept free of children, in pixels. |
| `PaddingRight` | Property | Space inside the right edge kept free of children, in pixels. |
| `PaddingTop` | Property | Space inside the top edge kept free of children, in pixels. |
| `Parent` | Property | The element it is inside, or UI.Root (set it to move it). |
| `Placeholder` | Property | Shown while nothing is chosen. |
| `PlaceholderText: string` | Property | Shown dimmed while a TextBox is empty ("Press / to chat"). |
| `Position` | Property | Where the element's AnchorPoint sits in its parent: Dim2 (xScale, xOffset, yScale, yOffset). The same as GetPosition / SetPosition. |
| `PressedColor` | Property | The background while it is held (fully transparent: a little darker, automatically). |
| `Release()` | Function | The TextBox lets go of the keyboard. |
| `ScaleMode` | Property | How the picture fills its box: Stretch, Fit (whole picture) or Crop (box filled). |
| `ScrollBarColor` | Property | The scroll bars' colour. |
| `ScrollBarThickness` | Property | The scroll bars' thickness in pixels (0: hidden, scrolling still works). |
| `ScrollingDirection` | Property | Which ways it scrolls: Vertical, Horizontal or Both. |
| `ScrollingEnabled` | Property | Whether the player can scroll it (scripts can always set CanvasPosition). |
| `Selectable` | Property | Whether keyboard and controller navigation (UI.SetNavigationEnabled) also stops at this element when it is not a control (controls always can). |
| `Selected (read-only)` | Property | The chosen option (nil when none). |
| `SelectedIndex` | Property | The chosen option's position in Options (1 is the first; 0: none chosen). |
| `SetAnchor(x, y)` | Function | Which point of it sits at its Position (0 to 1 each). |
| `SetParent(parent)` | Function | Moves it inside another element or UI.Root. |
| `SetPosition(xScale, xOffset, yScale, yOffset)` | Function | Moves it: a fraction of the parent plus pixels, per axis. |
| `SetSize(widthScale, widthOffset, heightScale, heightOffset)` | Function | Resizes it: a fraction of the parent plus pixels, per axis. |
| `ShadowColor` | Property | The shadow's colour and strength (its alpha). |
| `ShadowOffset` | Property | How far the shadow is moved, in pixels (down is positive). |
| `ShadowSize` | Property | A soft shadow behind the element: its blur in pixels (0: none). |
| `ShowText` | Property | Whether the percentage is written on the bar. |
| `Size` | Property | Width and height: Dim2 (xScale, xOffset, yScale, yOffset) of the parent. The same as GetSize / SetSize. |
| `Step` | Property | The value moves in steps of this size (0: smoothly). |
| `Style` | Property | Checkbox, Switch or Radio. |
| `Text: string` | Property | The label of a Text or Button; what is typed in a TextBox. |
| `TextColor: string` | Property | The text colour "#RRGGBB" (Text, Button and TextBox). |
| `TextTruncate` | Property | Whether text that does not fit ends with "...". |
| `TextWrapped` | Property | Whether long text continues on the next lines (else one line, cut at the box). |
| `Tooltip` | Property | Text shown in a small box while the pointer rests on the element (empty: none). |
| `TrackColor` | Property | The track's colour. |
| `Type: string` | Property | The element's type, one of UI.GetTypes() ("Frame", "Slider", ...; read-only). |
| `Value` | Property | How full it is, kept from MinValue to MaxValue. |
| `VerticalAlignment: string` | Property | "Top", "Middle" or "Bottom" (Text). |
| `Visible: boolean` | Property | Whether it is drawn (and, for a Button, clickable). |
| `ZOrder: number` | Property | Drawing order among its siblings (higher on top; a whole number). |

### GuiRoot

| Member | Kind | Summary |
|---|---|---|
| `FindChild(name)` | Function | The first top-level element with this name, or nil. |
| `GetChildren()` | Function | The top-level elements, in order. |

### Input

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Input.AddBinding(name, binding)` | Function | Adds one binding to an action (making the action when it has none yet). |
| `Input.BindAction(name, bindings)` | Function | Binds an action to inputs, replacing its bindings: key names ("W", "Space"), "Mouse:Left", "Gamepad:A", or a controller axis direction ("Gamepad:LeftY+", "Gamepad:LeftX-", "Gamepad:RightTrigger"). Actions belong to the Play session: every script sees them; Stop forgets them. |
| `Input.GetActionAxis(negative, positive)` | Function | positive's value minus negative's, -1 to 1: GetActionAxis("Left", "Right") for steering. |
| `Input.GetActionBindings(name)` | Function | The action's bindings in their canonical spelling (empty when it has none). |
| `Input.GetActionNames()` | Function | Every action's name, sorted. |
| `Input.GetActionValue(name)` | Function | How far the action is held, 0 to 1 (keys and buttons: 0 or 1; a stick or trigger: how far, past the dead zone). |
| `GetAxis(negativeKey, positiveKey)` | Function | -1, 0 or 1 from two held keys (GetAxis("A", "D")). |
| `Input.GetCursorVisible()` | Function | What a script set with SetCursorVisible, or nil for the game's own setting. |
| `Input.GetGamepadAxis(axis, gamepad?)` | Function | The axis, with the dead zone: sticks -1 to 1 (y up positive), triggers 0 to 1; 0 without a controller. |
| `Input.GetGamepadDeadZone()` | Function | The controller dead zone (default 0.2). |
| `Input.GetGamepadName(gamepad?)` | Function | The controller's name as the system reports it, or nil when none is connected there. |
| `Input.GetGamepadStick(stick, gamepad?)` | Function | The stick as a Vector2 (x right, y up), with a round dead zone; (0, 0) without a controller. |
| `Input.GetGamepads()` | Function | The connected controllers' slots (1 to 4), in order. |
| `Input.GetKeyLabel(key)` | Function | What the keyboard layout prints on a physical key, for showing players ("Z" for "W" on AZERTY); the key's name when the layout does not say (Space, F1...). |
| `Input.GetKeyNames()` | Function | Every key name Input understands. |
| `Input.GetKeysPressed()` | Function | The keys that went down this frame (for "press a key" rebinding screens). |
| `GetMousePosition()` | Function | Returns the cursor's x, y in window pixels. |
| `Input.GetTextInput()` | Function | The text typed this frame, as characters from the keyboard layout (AZERTY, accents...); empty while a GUI TextBox has the keyboard. |
| `Input.IsActionDown(name)` | Function | Whether any of the action's inputs is held (an axis past halfway). An action nobody bound answers false (with one warning). |
| `Input.IsActionPressed(name)` | Function | True only in the frame the action went down. |
| `Input.IsActionReleased(name)` | Function | True only in the frame the action went up. |
| `Input.IsGamepadButtonDown(button, gamepad?)` | Function | Whether the controller button is held. |
| `Input.IsGamepadButtonPressed(button, gamepad?)` | Function | True only in the frame the controller button went down. |
| `Input.IsGamepadButtonReleased(button, gamepad?)` | Function | True only in the frame the controller button went up. |
| `Input.IsGamepadConnected(gamepad?)` | Function | Whether a controller is connected in that slot (1 to 4, default 1). |
| `IsKeyDown(name)` | Function | Returns true while the named key is held. |
| `IsKeyPressed(name)` | Function | Returns true only in the frame the key went down. |
| `IsKeyReleased(name)` | Function | Returns true only in the frame the key went up. |
| `IsMouseButtonDown(name)` | Function | Returns true while the mouse button is held ("Left", "Right", "Middle"). |
| `IsMouseButtonPressed(name)` | Function | Returns true only in the frame the button went down. |
| `IsMouseButtonReleased(name)` | Function | Returns true only in the frame the button went up. |
| `IsTyping: boolean` | Property | Whether a GUI TextBox has the keyboard (scripts then see no keys; read-only). |
| `MouseLocked: boolean` | Property | Whether a script has locked the mouse (read-only). |
| `Input.RemoveAction(name)` | Function | Forgets an action and its bindings. Returns whether there was one. |
| `Input.SetCursorVisible(visible?)` | Function | Shows (true) or hides (false) the cursor over the game while the mouse is not locked; nil goes back to the game's own setting. Stop puts it back. |
| `Input.SetGamepadDeadZone(deadZone)` | Function | Sets the controller dead zone (0 to 0.95, default 0.2): stick movement smaller than this counts as none. |
| `SetMouseLocked(locked)` | Function | Locks and hides the cursor for mouse look (mouseDeltaX / Y keep moving); Stop frees it. |
| `mouseDeltaX: number` | Property | Cursor movement this frame, x. |
| `mouseDeltaY: number` | Property | Cursor movement this frame, y (down is positive). |
| `mouseX: number` | Property | Cursor x in window pixels (from the left). |
| `mouseY: number` | Property | Cursor y in window pixels (from the top). |
| `scrollDelta: number` | Property | Vertical scroll this frame. |

### Joint

| Member | Kind | Summary |
|---|---|---|
| `Active: boolean` | Property | Whether the solver holds it now (enabled, both objects still there; read-only). |
| `Angle: number` | Property | A hinge's angle in degrees from where it was made (read-only). |
| `CollideConnected: boolean` | Property | Whether the two objects still collide with each other (default false). |
| `Destroy()` | Function | Removes the joint for good (the objects move freely). |
| `Destroyed: boolean` | Property | Whether it was destroyed (read-only). |
| `Enabled: boolean` | Property | False lets the objects move freely (it keeps its frames); true holds them again. |
| `LimitsEnabled: boolean` | Property | Hinge: keep Angle within LowerAngle..UpperAngle. |
| `LowerAngle: number` | Property | Hinge limit in degrees (-180 to 180). |
| `MotorEnabled: boolean` | Property | Hinge: drive it at MotorSpeed. |
| `MotorMaxTorque: number` | Property | Hinge: the most torque the motor may use. |
| `MotorSpeed: number` | Property | Hinge: the motor's target speed in degrees per second. |
| `PartA: ScriptObject` | Property | The first object (read-only). |
| `PartB: ScriptObject` | Property | The second object, or nil for a fixed point in the world (read-only). |
| `Type: string` | Property | "Weld", "Hinge" or "BallSocket" (read-only). |
| `UpperAngle: number` | Property | Hinge limit in degrees (-180 to 180). |

### Light

| Member | Kind | Summary |
|---|---|---|
| `Angle: number` | Property | Spot cone in degrees, 1 to 179. |
| `CastShadows: boolean` | Property | Shadows from this light (Spot and Point; limited by the quality level). |
| `Color: string` | Property | "#RRGGBB". |
| `Enabled: boolean` | Property | On or off. |
| `InnerAngle: number` | Property | Full-brightness cone in degrees (at most Angle). |
| `Intensity: number` | Property | 0 to 100000 (a white surface 1 stud away gets Intensity / distance²). |
| `Range: number` | Property | Studs it reaches, 0.1 to 1000 (Point and Spot). |
| `Type: string` | Property | "Point", "Spot" or "Directional" (a new type starts from its defaults). |

### Material

| Member | Kind | Summary |
|---|---|---|
| `AlphaCutoff: number` | Property | 0 to 1 (Mask). |
| `AlphaMode: string` | Property | "Opaque", "Mask" (cut-out at AlphaCutoff) or "Blend" (see-through). |
| `ApplyPreset(name)` | Function | Applies an editor preset (keeps colour, textures and tiling). |
| `BaseColorTexture: string?` | Property | A project image path ("Assets/Textures/brick.png") or nil. |
| `CastShadows: boolean` | Property | It casts shadows. |
| `DoubleSided: boolean` | Property | Both sides of its faces drawn. |
| `EmissiveColor: string` | Property | "#RRGGBB": the colour it glows (black: no glow). |
| `EmissiveIntensity: number` | Property | Glow strength, 0 to 100 (above 1 blooms when Bloom is on). |
| `EmissiveTexture: string?` | Property | A project image path or nil. |
| `FlatShading: boolean` | Property | Faceted look. |
| `Metallic: number` | Property | 0 (plastic, stone) to 1 (metal). |
| `MetallicRoughnessTexture: string?` | Property | A project image path or nil (green: roughness, blue: metallic). |
| `NormalStrength: number` | Property | Normal map strength, 0 to 4. |
| `NormalTexture: string?` | Property | A project image path or nil (OpenGL convention: green up). |
| `OcclusionStrength: number` | Property | Occlusion map strength, 0 to 1. |
| `OcclusionTexture: string?` | Property | A project image path or nil (red: occlusion). |
| `Opacity: number` | Property | 0 to 1; see-through when AlphaMode is "Blend". |
| `Outline: boolean` | Property | A drawn outline (stylized; not the editor's selection outline). |
| `OutlineColor: string` | Property | "#RRGGBB". |
| `OutlineThickness: number` | Property | In studs, 0.005 to 2. |
| `Preset: string` | Property | The editor preset it matches ("Plastic", "Metal", "Glass", "Neon", "Toon", ...) or "Custom"; setting it applies that preset. |
| `ReceiveShadows: boolean` | Property | Shadows fall on it. |
| `Reset()` | Function | Back to the default material (a model: its imported materials). |
| `Roughness: number` | Property | 0 (mirror smooth) to 1 (matte). |
| `Shading: string` | Property | "Lit", "SimpleLit", "Unlit" or "Toon". |
| `Slot: number?` | Property | The slot this view changes (from object:GetMaterial), nil for object.Material (read-only). |
| `Tint: string` | Property | "#RRGGBB" multiplied with the object's Color (white: unchanged). |
| `ToonBands: number` | Property | Light bands of Toon shading, 2 to 8. |
| `UvMode: string` | Property | "Mesh" or "Studs" (textures tile by world size on primitives). |
| `UvOffsetX: number` | Property | Texture offset across in repeats, -10000 to 10000 (animate it to scroll a texture). |
| `UvOffsetY: number` | Property | Texture offset down in repeats, -10000 to 10000. |
| `UvScaleX: number` | Property | Texture tiling across, 0.01 to 1000. |
| `UvScaleY: number` | Property | Texture tiling down, 0.01 to 1000. |

### Materials

| Member | Kind | Summary |
|---|---|---|
| `Get(name) -> table?` | Function | A shared material's values (Name, Path and the Material keys: Shading, Tint, Metallic, Roughness, ...), or nil. |
| `Names() -> { string }` | Function | The shared materials' names, sorted. |

### Matrix4

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Matrix4.fromTRS(position, rotation, scale)` | Function | Translation * rotation * scale. |
| `Matrix4.identity()` | Function | The identity matrix. |
| `Matrix4.inverse(m)` | Function | The inverse, or nil when it has none. |
| `Matrix4.mul(a, b)` | Function | a * b. |
| `Matrix4.new(values)` | Function | A matrix from sixteen numbers, row by row. |
| `Matrix4.rotation(rotation)` | Function | A rotation from a Quaternion or Euler degrees (a Vector3, as object Rotation). |
| `Matrix4.scale(scale)` | Function | A scale. |
| `Matrix4.transformDirection(m, direction)` | Function | A direction transformed (no translation). |
| `Matrix4.transformPoint(m, point)` | Function | A point transformed (with the perspective divide). |
| `Matrix4.translation(position)` | Function | A translation. |
| `Matrix4.transpose(m)` | Function | Rows and columns swapped. |

### NavAgent

| Member | Kind | Summary |
|---|---|---|
| `Acceleration: number` | Property | How quickly it reaches its speed. |
| `Destination: Vector3` | Property | Where it is going, or nil (read-only). |
| `Destroy()` | Function | Ends the agent (it also ends with its object or script). |
| `DrawPath(color?, seconds?)` | Function | Draws its current path as debug lines. |
| `Exists: boolean` | Property | Whether the agent still exists (read-only). |
| `FailureReason: string` | Property | Why it failed, or nil (read-only). |
| `Follow(object, distance?)` | Function | Follows a moving object, stopping about distance studs from it (re-paths as it moves). |
| `GetPath()` | Function | The current path's points. |
| `Object: ScriptObject` | Property | The object it walks (read-only). |
| `OnArrived(function(agent) ... end)` | Function | Runs when it reaches its destination (from Update). |
| `OnFailed(function(reason, agent) ... end)` | Function | Runs when no path is found or it is stuck. |
| `OnWaypoint(function(index, agent) ... end)` | Function | Runs when it passes a corner of its path. |
| `Patrol(points, options?)` | Function | Walks a route of points (Loop, PingPong, Wait, StartIndex). |
| `Patrolling: boolean` | Property | Whether it walks a Patrol route (read-only). |
| `Radius: number` | Property | How much room it keeps from other agents. |
| `RemainingDistance: number` | Property | Studs left along the path (read-only). |
| `SetDestination(point)` | Function | Finds a path there now: true, or false and why. |
| `Speed: number` | Property | Top speed in studs per second. |
| `Status: string` | Property | "Idle", "Moving", "Arrived" or "Failed" (read-only). |
| `Stop()` | Function | Stops (no destination). |
| `StoppingDistance: number` | Property | How close to the destination counts as arrived. |
| `Target: ScriptObject` | Property | The object it follows, or nil (read-only). |
| `Update(dt?)` | Function | One step: moves the object (by its Move mode) and returns the status and the velocity it wants. |
| `Velocity: Vector3` | Property | The velocity it wants now (read-only). |

### Navigation

| Member | Kind | Summary |
|---|---|---|
| `Build(options?)` | Function | Bakes the walkable grid (Min, Max, CellSize, AgentRadius, AgentHeight, MaxClimb, MaxSlope, IgnoreTags, ...); returns its info. |
| `CreateAgent(object, options?)` | Function | An agent that walks the object along paths (Speed, Move "Velocity"/"Transform"/"None", FaceYawOffset, ...); call agent:Update(dt) every frame. |
| `DrawGrid(center, radius?, seconds?)` | Function | Draws the walkable cells around a point as debug lines. |
| `DrawPath(path, color?, seconds?)` | Function | Draws a path's points as debug lines. |
| `FindPath(from, to, options?)` | Function | { Points, Length, Complete } between points or objects, or nil and why (AllowPartial). |
| `GetInfo()` | Function | The grid's size, walkable cells and areas (baked with the defaults on first use). |
| `GetNearestWalkable(point, maxDistance?)` | Function | The nearest walkable point, or nil. |
| `IsReachable(from, to)` | Function | Whether a walk exists: true, or false and why. |
| `IsWalkable(point)` | Function | Whether a point is on walkable ground, and its height. |
| `Raycast(from, to)` | Function | Whether a straight walk from a to b stays on walkable ground. |
| `SetBlocked(center, size, blocked)` | Function | Marks a box not walkable (true) or walkable again (false). |
| `Update(center, size)` | Function | Bakes the cells in a box again (a door opened, something was built). |

### Noise

| Member | Kind | Summary |
|---|---|---|
| `Fractal(x, y?, z?, options?)` | Function | Octaves of Perlin noise (Octaves, Persistence, Lacunarity, Scale, Seed), about -1..1. |
| `Perlin(x, y?, z?, seed?)` | Function | Smooth noise in about -1..1; the same seed, the same field. |

### PartSound

| Member | Kind | Summary |
|---|---|---|
| `Bus: string` | Property | "Effects", "Music", "Ambient", "UI" or "Master". |
| `Clip: string` | Property | The project WAV file ("Assets/Sounds/engine.wav"). |
| `IsPlaying: boolean` | Property | Whether it plays now (read-only). |
| `Loop: boolean` | Property | Plays again when it ends. |
| `MaxDistance: number` | Property | Silent beyond this many studs. |
| `MinDistance: number` | Property | Full level within this many studs. |
| `Pause()` | Function | Pauses it where it is. |
| `Pitch: number` | Property | Speed and pitch, 0.1 to 4. |
| `Play()` | Function | Starts it (again from the beginning). |
| `PlayOnStart: boolean` | Property | Starts when Play starts. |
| `Resume()` | Function | Continues a paused sound. |
| `Spatial: boolean` | Property | Heard from the object (louder near, panned); off: the same everywhere. |
| `Stop(fadeSeconds?)` | Function | Stops it, at once or fading out. |
| `Volume: number` | Property | 0 to 4 (1 = as recorded). |

### ParticleEmitter

| Member | Kind | Summary |
|---|---|---|
| `Area: Vector3` | Property | The size of the box particles spawn in. |
| `Burst(count)` | Function | Spawns that many particles now. |
| `Clear()` | Function | Removes its particles. |
| `Color: string` | Property | "#RRGGBB". |
| `Count: number` | Property | Particles alive (read-only). |
| `Destroy()` | Function | Removes the emitter. |
| `Enabled: boolean` | Property | Whether it spawns particles. |
| `Exists: boolean` | Property | Whether it still exists (read-only). |
| `FollowCamera: boolean` | Property | Spawn around the camera (rain, snow). |
| `Gravity: number` | Property | How much the world's gravity pulls particles. |
| `Length: number` | Property | Streak length along the motion (0: square particles). |
| `Lifetime: number` | Property | Seconds a particle lives. |
| `MaxParticles: number` | Property | Most particles alive at once. |
| `Position: Vector3` | Property | Where it spawns (with FollowCamera: an offset from the camera). |
| `Rate: number` | Property | Particles per second. |
| `Size: number` | Property | Width in studs. |
| `Spread: number` | Property | Random speed in any direction, as a fraction of Velocity. |
| `Velocity: Vector3` | Property | Particles' starting velocity. |

### Particles

| Member | Kind | Summary |
|---|---|---|
| `Count: number` | Property | Particles alive in the session (read-only). |
| `CreateEmitter(options?)` | Function | A particle emitter (Position, Area, Rate, Lifetime, Velocity, Spread, Gravity, Color, Size, Length, FollowCamera, MaxParticles). |

### Path

| Member | Kind | Summary |
|---|---|---|
| `Closed: boolean` | Property | Whether it loops round (read-only). |
| `Count: number` | Property | How many points it was made from (read-only). |
| `Draw(color?, seconds?)` | Function | Draws the curve as debug lines. |
| `GetClosestDistance(point)` | Function | The distance along the path of the point nearest to a point, and that point. |
| `GetControlPoints()` | Function | The points it was made from (copies). |
| `GetPointAt(t)` | Function | The point at t (0 start, 1 end; by distance). |
| `GetPointAtDistance(distance)` | Function | The point that far along the path. |
| `GetTangentAt(t)` | Function | The direction of travel at t. |
| `GetTangentAtDistance(distance)` | Function | The direction of travel there (length 1). |
| `Length: number` | Property | Its length in studs (read-only). |
| `Reverse()` | Function | The same curve the other way. |
| `Type: string` | Property | "CatmullRom", "Linear" or "Bezier" (read-only). |

### PathFollower

| Member | Kind | Summary |
|---|---|---|
| `Direction: number` | Property | 1 forward, -1 backward (read-only). |
| `Distance: number` | Property | How far along the path it is. |
| `Finished: boolean` | Property | Whether it ended (read-only). |
| `Object: ScriptObject` | Property | The object it moves (read-only). |
| `OnFinished(function(follower) ... end)` | Function | Runs when it reaches the end (not looping). |
| `OnLooped(function(follower) ... end)` | Function | Runs each time it loops or turns round. |
| `Path: Path` | Property | The path (read-only). |
| `Pause()` | Function | Stops where it is (resume later). |
| `Paused: boolean` | Property | Whether it is paused (read-only). |
| `Resume()` | Function | Goes on. |
| `Reverse()` | Function | Turns round where it is. |
| `Speed: number` | Property | Studs per second. |
| `Stop()` | Function | Ends it for good. |

### PathLibrary

| Member | Kind | Summary |
|---|---|---|
| `Follow(object, path, options?)` | Function | Moves an object along a path every frame (Speed, Loop, PingPong, Orient, Mode). |
| `new(points, options?)` | Function | A path through points (Type "CatmullRom", "Linear" or "Bezier"; Closed). |

### Perception

| Member | Kind | Summary |
|---|---|---|
| `CanSee(observer, target, options?)` | Function | Range, view cone and line of sight together (FieldOfView, Range, EyeOffset, Filter): seen, info. |
| `CreateSensor(observer, options?)` | Function | Watches for objects coming into and out of view (OnDetected, OnLost, Memory, Debug). |
| `EmitNoise(position, options?)` | Function | A noise listeners within Radius hear next frame (Kind, Source, Loudness, Data). |
| `FindVisible(observer, options?)` | Function | The objects the observer sees now (OnlyTags, IgnoreTags narrow them). |
| `HasLineOfSight(from, to, filter?)` | Function | Whether nothing solid is between two points or objects: clear, and what is in the way. |
| `InFieldOfView(observer, target, degrees, range?)` | Function | Whether a target is within the observer's view cone (and range): inView, angle, distance. |
| `OnNoise(listener, function(noise, listener) ... end, options?)` | Function | Runs for every noise the listener hears (Hearing multiplies the radius). |

### Physics

| Member | Kind | Summary |
|---|---|---|
| `CreateBallSocket(a, b?, point)` | Function | A physical joint sharing a world point, free to turn (chains, pendulums, trailers). |
| `CreateHinge(a, b?, point, axis)` | Function | A physical hinge at a world point around an axis (doors, wheels, windmills); motor and limits optional. |
| `CreateWeld(a, b?)` | Function | A physical joint keeping a and b (or a and the world) in their current relative pose. |
| `GetCollisionGroups()` | Function | The session's collision groups by name (Default first). |
| `Gravity: Vector3` | Property | The world's gravity in studs per second squared (set a vector to change it until Stop). |
| `GroupsCollide(groupA, groupB)` | Function | Whether two collision groups touch. |
| `OverlapBox(x, y, z, sizeX, sizeY, sizeZ, rx?, ry?, rz?, filter?)` | Function | The objects inside a (turned) box, and whether it reaches the environment. |
| `OverlapSphere(x, y, z, radius, filter?)` | Function | The objects inside a sphere, and whether it reaches the environment. |
| `Raycast(x, y, z, dx, dy, dz, maxDistance, filter?)` | Function | The nearest Part or environment along a ray, or nil (vectors may replace the numbers; filter: an object to ignore, or { Ignore, IgnoreTags, OnlyTags, IgnoreTriggers, IgnoreEnvironment, CollisionGroup }). |
| `RaycastAll(x, y, z, dx, dy, dz, maxDistance, filter?)` | Function | Everything along a ray, nearest first (at most 1000 results). |
| `SetGroupsCollide(groupA, groupB, collide)` | Function | Whether objects of two collision groups touch (every group touches every group until told otherwise). |
| `SphereCast(x, y, z, dx, dy, dz, radius, maxDistance, filter?)` | Function | The first thing a moving sphere meets, or nil. |

### Quaternion

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Quaternion.angle(a, b)` | Function | Degrees between two orientations (0 to 180). |
| `Quaternion.dot(a, b)` | Function | The dot product. |
| `Quaternion.fromAxisAngle(axis, degrees)` | Function | A turn of degrees about axis. |
| `Quaternion.fromEuler(x, y?, z?)` | Function | The orientation of an object with this Rotation (degrees): three numbers or a Vector3. |
| `identity (read-only)` | Property | No rotation (0, 0, 0, 1). |
| `Quaternion.inverse(q)` | Function | The opposite rotation. |
| `Quaternion.lookRotation(direction, up?)` | Function | The rotation whose forward (0, 0, -1, as object Forward) points along direction, up as close to up (default (0, 1, 0)) as possible. |
| `Quaternion.mul(a, b)` | Function | Both rotations (b first, then a): a * b. |
| `Quaternion.new(x?, y?, z?, w?)` | Function | A quaternion from four numbers; no arguments for the identity. |
| `Quaternion.normalize(q)` | Function | Length 1. |
| `Quaternion.rotate(q, v)` | Function | v turned by q: q * v. |
| `Quaternion.slerp(a, b, t)` | Function | Spherical interpolation from a to b (the short way). |
| `Quaternion.toEuler(q)` | Function | The Rotation (degrees, each -180 to 180) that draws with this orientation. |

### Random

| Member | Kind | Summary |
|---|---|---|
| `Bool(probability?)` | Function | true with that probability (0.5). |
| `Choice(list)` | Function | One item of a list. |
| `Clone()` | Function | A generator that continues from this one's state. |
| `GetState()` | Function | The state as plain data (for GameSave). |
| `Integer(min, max)` | Function | A whole number from min to max (both included). |
| `Number(min?, max?)` | Function | A number in 0..1 (1 excluded), 0..max or min..max. |
| `PointInBox(min, max)` | Function | A point inside a box. |
| `PointInCircle(radius)` | Function | A point (x, 0, z) within radius of the origin. |
| `Seed` | Property | The seed it started from (read-only). |
| `SetState(state)` | Function | Continues from a state GetState gave. |
| `Shuffle(list)` | Function | Shuffles the list in place (and returns it). |
| `UnitVector()` | Function | A random direction of length 1. |
| `Weighted(entries)` | Function | An item by weight: { {item, weight}, ... } or { item = weight }. |

### RandomLibrary

| Member | Kind | Summary |
|---|---|---|
| `new(seed?)` | Function | A generator: a whole number or string seed gives the same sequence every time. |

### RaycastResult

| Member | Kind | Summary |
|---|---|---|
| `Distance: number` | Property | How far along the ray the hit is (read-only). |
| `IsEnvironment: boolean` | Property | Whether the ray hit the environment, e.g. the baseplate (read-only). |
| `Normal: Vector3` | Property | The surface direction where it hit (read-only x, y, z). |
| `Object: ScriptObject` | Property | The Part hit, or nil for the environment (read-only). |
| `Point: Vector3` | Property | Where the ray hit (read-only x, y, z). |

### ReflectionProbe

| Member | Kind | Summary |
|---|---|---|
| `Intensity: number` | Property | How strongly the captured scene is reflected, 0 to 2. |
| `Realtime: boolean` | Property | Captured all the time (one face per frame) instead of once. |
| `Resolution: number` | Property | Pixels per cube face: 64, 128 or 256. |

### RenderStats

| Member | Kind | Summary |
|---|---|---|
| `Available: boolean` | Property | Whether a frame has been rendered (false headless: every measurement is nil). |
| `AverageDrawCalls: number?` | Property | DrawCalls averaged over the last 60 frames. |
| `AverageFrameCpuMs: number?` | Property | FrameCpuMs averaged over the last 60 frames. |
| `AverageGpuMs: number?` | Property | GpuMs averaged over the last 60 frames. |
| `Backend: string` | Property | "OpenGL" or "Metal". |
| `CollectMs: number?` | Property | CPU ms gathering objects and lights. |
| `DrawCalls: number?` | Property | Every draw call: surfaces, shadow maps and post passes (nil on Classic). |
| `Frame: number` | Property | Frames rendered this session. |
| `FrameCpuMs: number?` | Property | CPU ms of update plus rendering (presenting excluded). |
| `GpuBytes: number?` | Property | Bytes of render targets, shadow maps and renderer textures. |
| `GpuMs: number?` | Property | GPU ms of the 3D view (OpenGL timer queries, a few frames late; nil on Metal). |
| `Lights: number?` | Property | Lights in the frame (at most 64). |
| `ManagedBytes: number?` | Property | Managed (GC) memory of the process. |
| `MaterialChanges: number?` | Property | Draws whose material differed from the draw before (OpenGL). |
| `Meshes: number?` | Property | Meshes on the GPU (models, primitives, environment). |
| `ObjectsCulled: number?` | Property | Objects left out by frustum culling. |
| `ObjectsDrawn: number?` | Property | Object draws in the main view. |
| `PostPasses: number?` | Property | Post-processing passes (bloom, composite, FXAA, depth copy). |
| `ProgramChanges: number?` | Property | Shader switches between surface draws (OpenGL). |
| `Programs: number?` | Property | Shader programs. |
| `Renderer: string` | Property | "Universal", "Classic" or "None". |
| `SceneCpuMs: number?` | Property | CPU ms submitting the 3D view. |
| `ShadowDrawCalls: number?` | Property | Draw calls into shadow maps and the depth prepass. |
| `ShadowMapsRendered: number?` | Property | Shadow maps redrawn this frame. |
| `SurfaceDrawCalls: number?` | Property | Draw calls of the main view's surfaces and sky. |
| `TextureBinds: number?` | Property | Texture binds of the surface draws (OpenGL). |
| `Textures: number?` | Property | Material textures on the GPU. |
| `Triangles: number?` | Property | Triangles drawn in the main view. |
| `UpdateCpuMs: number?` | Property | CPU ms of the update (scripts, physics, editor). |
| `VisibleObjects: number?` | Property | Objects gathered for the frame (before culling). |

### Scene

| Member | Kind | Summary |
|---|---|---|
| `Count()` | Function | How many objects the scene has. |
| `CountByTag(tag)` | Function | How many objects have this tag. |
| `CountByType(type)` | Function | How many objects of this Type the scene has. |
| `Create(type, name? | options?, anchored?, isTrigger?)` | Function | A new Part ("Block", "Cylinder", "Wedge", "Sphere", "Pyramid"); anchored by default; gone at Stop. Options: Name, Anchored, IsTrigger, Position, Rotation, Size, Color, CanCollide, GravityEnabled, Friction, Mass, Visible, RotationLocked, LinearVelocity, GravityScale, CollisionGroup, Tags, Attributes. |
| `Find(name)` | Function | The first object with this name (scene order), or nil. |
| `FindAll(name)` | Function | Every object with this name, as a list (empty when none). |
| `FindAllByTag(tag)` | Function | Every object with this tag, as a list. |
| `FindAllByType(type)` | Function | Every object of this Type, as a list. |
| `FindById(id)` | Function | The object with this Id, or nil. |
| `FindByTag(tag)` | Function | The first object with this tag, or nil. |
| `FindByType(type)` | Function | The first object of this Type ("Block", "Sphere", ..., "Model"), or nil. |
| `GetAll()` | Function | Every object in the scene, in scene order. |

### ScriptHandle

| Member | Kind | Summary |
|---|---|---|
| `Active: boolean` | Property | Whether the attached script still runs (read-only). |
| `Detach()` | Function | Stops the script (its OnDestroy runs). |
| `Path: string` | Property | The script's path in the project (read-only). |

### ScriptObject

| Member | Kind | Summary |
|---|---|---|
| `AddCanvas(width, height, options?)` | Function | Shows it as a picture width x height pixels (8 to 1024) that scripts draw on (options: Sprite settings such as Facing); returns object.Canvas. The picture lasts until Stop. |
| `AddDecal(position, normal, options?) -> boolean` | Function | Projects a picture onto its surface at a world point facing out along normal (options: Texture, Size or Width/Height, Depth, Rotation, Color, Opacity); true when it landed. |
| `AddLight([type])` | Function | Gives it a light: "Point" (default), "Spot" or "Directional"; returns object.Light. |
| `AddParticles(effect?, options?)` | Function | Gives it its own particle effect, emitting now and following it: a preset ("Fire", "Smoke", "Sparks", "Rain", "Snow", "Dust", "Magic", "Fountain", "Exhaust"), an effect asset ("Assets/Effects/Fire.particles.json") or the default; options are ParticleEmitter settings. Returns object.Particles. |
| `AddReflectionProbe(options?)` | Function | Makes its box a reflection probe area (Resolution 64/128/256, Realtime, Intensity): shiny surfaces inside reflect the scene around them. |
| `AddSound(path, options?)` | Function | Gives it a sound (options: Volume, Pitch, Loop, Spatial, MinDistance, MaxDistance, Bus, PlayOnStart); returns object.Sound. It plays on Sound:Play(). |
| `AddSprite(options?)` | Function | Shows it as a 2D picture (Texture, atlas, Fps) or text (Text) facing the camera; returns object.Sprite. |
| `AddTag(tag)` | Function | Gives the object a tag (Scene.FindAllByTag finds it; at most 32). |
| `Anchored: boolean` | Property | Anchored Parts are not moved by physics; unanchoring one makes it fall from where it is. |
| `AngularDamping: number` | Property | Drag on its spin per second (0 none). |
| `AngularVelocity: Vector3` | Property | Spin in degrees per second; on an anchored Part it turns the Part on its own (spinning machinery). |
| `ApplyAngularImpulse(x, y, z)` | Function | An instant turn around the world axes. |
| `ApplyForce(x, y, z)` | Function | Pushes an unanchored Part during this frame (apply it every frame to keep pushing). |
| `ApplyForceAtPoint(force, point)` | Function | Pushes at a world point during this frame: moves and turns it (wheels, thrusters). |
| `ApplyImpulse(x, y, z)` | Function | Pushes an unanchored Part: its velocity changes by impulse / mass. |
| `ApplyImpulseAtPoint(impulse, point)` | Function | An instant push at a world point (two vectors or six numbers): moves and turns it. |
| `ApplyTorque(x, y, z)` | Function | Turns an unanchored Part during this frame (around the world axes). |
| `AttachScript(path)` | Function | Runs a script from Assets/Scripts on the object while playing ("Spin.lua"). |
| `CanCollide: boolean` | Property | Whether the Part collides with others. |
| `CanQuery: boolean` | Property | Raycasts and overlap queries find it (off: they pass through it). |
| `CanTouch: boolean` | Property | Touches with it raise OnTouched / trigger events (off: it still collides, silently). |
| `Canvas?` | Property | The picture a canvas sprite shows, to draw on, or nil (AddCanvas makes it one). |
| `ClearDecals()` | Function | Removes every decal on it. |
| `Clone(name?)` | Function | A copy in the running scene (no scripts; gone at Stop). |
| `Collider: string` | Property | Its collision shape: "Default" (a primitive's shape; a model: none), "Box", "Sphere", "Capsule", "ConvexHull", "Mesh", "Compound" or "Auto". |
| `CollisionGroup: string` | Property | Its collision group ("Default"); Physics.SetGroupsCollide decides which groups touch. |
| `Color: string` | Property | The Part's colour "#RRGGBB" (a model's tint). |
| `ContinuousCollision: boolean` | Property | Sweeps a fast moving body between steps so it cannot pass through thin walls. |
| `CrossFadeAnimation(name, fadeTime, options?)` | Function | Blends from what shows now to a clip over fadeTime seconds. True, or false and why. |
| `DecalCount: number` | Property | Decals on it (read-only; at most 128, the oldest go first). |
| `Destroy()` | Function | Removes the object from the running scene now (Stop brings an authored one back). |
| `Exists: boolean` | Property | Whether the object is still in the scene (read-only). |
| `Forward: Vector3` | Property | Its forward direction in the world (local -Z; read-only). |
| `Friction: number` | Property | Surface friction, 0 (slippery) to 1 (grippy). |
| `GetAnimationLength(name?)` | Function | A clip's length in seconds (the current clip's without a name), or nil. |
| `GetAnimationTime()` | Function | Where the current clip is, in seconds. |
| `GetAnimations()` | Function | Its model's clips as a list of { Name, Duration (seconds), Index }. |
| `GetAttribute(name)` | Function | A stored value, or nil. |
| `GetAttributes()` | Function | Every stored value, as a table name -> value. |
| `GetBoneTransform(name)` | Function | A bone's world position and rotation in the pose shown now, or nil and why. |
| `GetBones()` | Function | A model's bone names (empty for a Part). |
| `GetBounds()` | Function | The smallest world box around its shape: min and max corners. |
| `GetChildren()` | Function | The objects that follow it (SetParent), as a list. |
| `GetCurrentAnimation()` | Function | The name of the clip playing or fading in, or nil. |
| `GetMass()` | Function | The mass physics uses now (Mass, or density x volume on Auto). |
| `GetMaterial(slot) -> Material` | Function | One material slot (a number from 1 or a material name): changes only that slot (object.Material changes all). |
| `GetMaterialNames() -> {string}` | Function | Its material slots' names in order (a primitive: {"Material 1"}). |
| `GetScript(name)` | Function | What one of its scripts returned (return M), or nil and why. |
| `GetSharedMaterial(slot?) -> string?` | Function | The shared material a material slot uses (1 = the first), or nil: its own. |
| `GetTags()` | Function | Its tags, as a list. |
| `GetVelocityAtPoint(point)` | Function | How fast a world point fixed to it moves now (velocity plus spin). |
| `GravityEnabled: boolean` | Property | Whether gravity pulls the Part while it is unanchored. |
| `GravityScale: number` | Property | How strongly gravity pulls it (1 normal, 0 floats, negative falls up); Play only. |
| `HasAnimations()` | Function | Whether it is an imported model with animation clips. |
| `HasAttribute(name)` | Function | Whether the value is stored. |
| `HasBone(name)` | Function | Whether its model has that bone. |
| `HasTag(tag)` | Function | Whether the object has the tag. |
| `Id: number` | Property | The object's Id in this Play session (read-only; still readable once destroyed). |
| `IgnoreCollisionWith(other, ignore?)` | Function | It and other pass through each other (true, default) or collide again (false). |
| `IsAnimationPlaying(name?)` | Function | Whether a clip (or that clip) is playing: not paused, not finished. |
| `IsGrounded(maxDistance?)` | Function | Whether it stands on something within maxDistance (0.15) below it; also the surface as a RaycastResult. |
| `IsSleeping: boolean` | Property | Whether physics has put the moving body to sleep (read-only). |
| `IsTrigger: boolean` | Property | A trigger detects overlaps (OnTrigger...) and never blocks anything. |
| `Light?` | Property | The light it gives, or nil (AddLight gives it one). |
| `LinearDamping: number` | Property | Drag on its movement per second (0 none; velocity keeps e^-damping each second). |
| `LinearVelocity: Vector3` | Property | Velocity in units per second; on an anchored Part it moves the Part on its own (a moving platform). |
| `LookAt(point, up?)` | Function | Turns it so its Forward points at a world point. |
| `Mass: number` | Property | The mass physics uses; set a number, or nil for Auto. |
| `Material` | Property | Its surface: shading, metallic, roughness, glow, transparency, textures (Universal renderer; until Stop). |
| `MaterialCount: number` | Property | Its material slots: a model's materials, 1 for a primitive (read-only). |
| `Name: string` | Property | The object's name (a Part's can be changed while playing; still readable once destroyed). |
| `OnAnimationFinished(function(name, object) ... end)` | Function | Runs the function (next frame) when the current clip, playing once, ends. |
| `OnAttributeChanged(name, function(value, object) ... end)` | Function | Runs the function (next frame) each time that attribute changes. |
| `OnDestroyed(function(object) ... end)` | Function | Runs the function once after the object is destroyed (next frame). |
| `OnTriggerEntered(function(other, trigger) ... end)` | Function | Runs when something starts overlapping this trigger (any script can listen). |
| `OnTriggerExited(function(other, trigger) ... end)` | Function | Runs when something stops overlapping this trigger. |
| `Parent: ScriptObject` | Property | The object it follows (SetParent), or nil; setting it keeps the current offset. |
| `ParticleEmitter?` | Property | Its own particle effect's emitter (it follows the object), or nil (AddParticles gives it one). |
| `PauseAnimation()` | Function | Freezes the animation where it is. |
| `PlayAnimation(name, options?)` | Function | Plays a clip (name or number); options Loop, Speed, FadeTime, StartTime, Restart. True, or false and why. |
| `PointToLocal(worldPoint)` | Function | A world point, in its own space. |
| `PointToWorld(localPoint)` | Function | A point in its own space, in world space. |
| `ReflectionProbe?` | Property | Its reflection probe settings, or nil. |
| `RemoveAttribute(name)` | Function | Removes a stored value. |
| `RemoveLight()` | Function | Takes its light away (object.Light becomes nil). |
| `RemoveParticles()` | Function | Removes its particle effect (its particles go at once). |
| `RemoveReflectionProbe()` | Function | No longer a reflection probe. |
| `RemoveSound()` | Function | Stops and removes its sound. |
| `RemoveSprite()` | Function | Shows its own shape again. |
| `RemoveTag(tag)` | Function | Takes a tag off. |
| `RestartAnimation()` | Function | Plays the current clip again from its start. |
| `ResumeAnimation()` | Function | Continues a paused animation. |
| `Right: Vector3` | Property | Its right direction in the world (local +X; read-only). |
| `Rotate(x, y, z, space?)` | Function | Turns it by degrees around its own axes ("Local", default) or the world's ("World"). |
| `RotateAround(pivot, axis, degrees)` | Function | Swings it around a world point and axis (its position too). |
| `RotationLocked: boolean` | Property | Physics never turns the Part (a character stays upright); scripts still can. |
| `SetAnimationLooping(loop)` | Function | Whether the current clip loops or plays once. |
| `SetAnimationSpeed(speed)` | Function | Playback speed of the current clip (1 as authored, 0 holds, negative backwards). |
| `SetAnimationTime(seconds)` | Function | Moves the current clip to a time (wrapped when looping). |
| `SetAttribute(name, value)` | Function | Stores a number, string or boolean on the object (nil removes it); every script sees it. |
| `SetParent(parent, offsetPosition?, offsetRotation?, bone?)` | Function | Follows parent (or one of a model parent's bones) every frame after physics (nil lets go); this Play session only. |
| `SetSharedMaterial(name, slot?)` | Function | Gives a material slot a shared material's values (see Materials.Names()) until Stop; nil: its own again, keeping the values. |
| `PartSound?` | Property | Its own sound (a project WAV file), or nil (AddSound gives it one). |
| `Sprite?` | Property | Shown as a 2D picture or text in the world instead of its shape, or nil (AddSprite makes it one). |
| `StopAnimation(fadeTime?)` | Function | Back to the rest pose (at once, or fading over fadeTime seconds). |
| `SurfaceVelocity: Vector3` | Property | Anchored Parts only: a conveyor surface carrying what rests on it at this velocity, while the Part stays put. |
| `Teleport(position, rotation?, options?)` | Function | Moves it at once, its physics body too (KeepVelocity, RotateVelocity); what follows it comes along. |
| `Transform` | Property | Position, rotation and scale of the object. |
| `Type: string` | Property | The shape ("Block", "Sphere", ...) or "Model" (read-only). |
| `Up: Vector3` | Property | Its up direction in the world (local +Y; read-only). |
| `VectorToLocal(worldVector)` | Function | A world direction, in its own axes. |
| `VectorToWorld(localVector)` | Function | A direction in its own axes, in world axes. |
| `Visible: boolean` | Property | Whether the Part is drawn (it still collides and is found while hidden). |
| `Wake()` | Function | Wakes a sleeping body. |

### Sensor

| Member | Kind | Summary |
|---|---|---|
| `Count: number` | Property | How many objects are detected (read-only). |
| `Debug: boolean` | Property | Draws its view cone and lines to what it sees. |
| `Destroy()` | Function | Ends the sensor. |
| `Enabled: boolean` | Property | Whether it looks (off: everything is lost). |
| `Exists: boolean` | Property | Whether the sensor still exists (read-only). |
| `FieldOfView: number` | Property | The view cone's full angle in degrees. |
| `GetDetected()` | Function | The objects detected now. |
| `IsDetected(object)` | Function | Whether this object is detected now. |
| `Observer: ScriptObject` | Property | The object that sees (read-only). |
| `OnDetected(function(object, sensor) ... end)` | Function | Runs when an object comes into view. |
| `OnLost(function(object, sensor) ... end)` | Function | Runs when an object is lost from view (after Memory seconds) or destroyed. |
| `Range: number` | Property | How far it sees. |
| `Update()` | Function | Looks now instead of at the next interval. |

### Sound

| Member | Kind | Summary |
|---|---|---|
| `Bus: string` | Property | Its bus (read-only). |
| `IsPlaying: boolean` | Property | Whether it plays now (read-only; false once it ended). |
| `Length: number` | Property | The sound's length in seconds (read-only). |
| `Loop: boolean` | Property | Plays again when it ends. |
| `Pan: number` | Property | -1 (left) to 1 (right) for a flat sound. |
| `Path: string` | Property | Its project file (read-only). |
| `Pause()` | Function | Pauses it. |
| `Pitch: number` | Property | 0.1 to 4. |
| `Position: Vector3?` | Property | Where it is heard from; nil: flat. |
| `Resume()` | Function | Continues it. |
| `Stop(fadeSeconds?)` | Function | Stops it, at once or fading out. |
| `Time: number` | Property | Seconds into the sound (set it to jump). |
| `Volume: number` | Property | 0 to 4. |

### Sprite

| Member | Kind | Summary |
|---|---|---|
| `Additive: boolean` | Property | Glows over what is behind instead of covering it. |
| `Columns: number` | Property | Atlas columns (1 to 64). |
| `Facing: string` | Property | "Billboard" (faces the camera), "Upright" (turns about its up axis) or "Fixed" (turned with the object). |
| `Fps: number` | Property | Frames per second, 0 (still) to 120. |
| `Frame: number` | Property | The frame shown (0 = top-left); the first frame when animating. |
| `LastFrame: number` | Property | Animating: the last frame (0: the atlas's last). |
| `Lit: boolean` | Property | The scene's light darkens and colours it (off: its own colours). |
| `Loop: boolean` | Property | Animating: starts over at the end. |
| `Opacity: number` | Property | 0 to 1. |
| `Rows: number` | Property | Atlas rows (1 to 64). |
| `Text: string?` | Property | Text shown instead of the image (its height is the object's Size.Y; colour: the object's Color). |
| `TextBackground: boolean` | Property | A dark panel behind the text. |
| `Texture: string?` | Property | A project image, or nil (a rectangle in its colour). |

### Time

| Member | Kind | Summary |
|---|---|---|
| `OnUpdate(function(dt) ... end)` | Function | Runs the function every frame after every script's Update (owned by this script). |
| `SetTimeScale(scale)` | Function | Slows, speeds up (up to 100) or pauses (0) scripts' dt, timers, physics and animation; from the next frame. |
| `deltaTime: number` | Property | Seconds since the last frame (same as Update's dt). |
| `elapsedTime: number` | Property | Seconds since Play began. |
| `fixedDeltaTime: number` | Property | The physics step in seconds (1/60). |
| `frameCount: number` | Property | Frames played so far (0 in Start). |
| `realTime: number` | Property | Real seconds since Play began (high resolution, never scaled). |
| `timeScale: number` | Property | How fast the simulation runs (1 normal, 0 paused; Time.SetTimeScale). |
| `unscaledDeltaTime: number` | Property | Real seconds since the last frame, whatever the time scale. |

### Timer

| Member | Kind | Summary |
|---|---|---|
| `After(seconds, function(...) ... end, ...)` | Function | Runs the function once, seconds of game time from now (0: next frame), with the extra values. |
| `Every(seconds, function(...) ... end, ...)` | Function | Runs the function every seconds of game time (at most once per frame), with the extra values. |

### TimerHandle

| Member | Kind | Summary |
|---|---|---|
| `Active: boolean` | Property | Whether the timer will still run (read-only). |
| `Cancel()` | Function | Stops the timer (doing it again does nothing). |
| `Pause()` | Function | Holds the timer where it is. |
| `Paused: boolean` | Property | Whether it is paused (read-only). |
| `Remaining: number` | Property | Seconds until it next runs (0 once it has ended; read-only). |
| `Restart()` | Function | A full delay or interval from now; false when the timer has ended. |
| `Resume()` | Function | Lets a paused timer run on. |

### Transform

| Member | Kind | Summary |
|---|---|---|
| `Position: Vector3` | Property | World position (centre of a primitive, origin of a model). |
| `Rotation: Vector3` | Property | Rotation in degrees around x, y and z. |
| `Scale: Vector3` | Property | Size of a primitive, scale of a model (minimum enforced). |

### Tween

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Tween.Create(element, info, goals)` | Function | A tween of an element's properties to the goal values (not playing yet: call Play). Goals are property names and their end values: numbers, Colors, Vector2s, Dim2s (Position, Size), e.g. { Position = Dim2.new(0.5, 0, 0.5, 0), BackgroundColor = Color.fromHex("#3478F6"), Alpha = 0 }. A tween is the creating script's: it stops when the script does. |

### TweenHandle

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `TweenHandle:Cancel()` | Function | Stops it for good where it is (OnCompleted does not fire). |
| `Element (read-only)` | Property | The element it moves. |
| `TweenHandle:OnCompleted(callback)` | Function | Runs when it reaches its end (after its repeats). |
| `TweenHandle:Pause()` | Function | Stops it where it is; Play resumes. |
| `TweenHandle:Play()` | Function | Starts (or resumes) it. Playing again after it completed starts over from the element's values now. |
| `State (read-only)` | Property | "Created", "Playing", "Paused", "Completed" or "Cancelled". |

### UI

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Create(type, name? | options?, parent?)` | Function | A new element of a type UI.GetTypes() lists ("Frame", "Text", "Button", "Image", "TextBox", "ScrollFrame", "Toggle", "Slider", "ProgressBar", "Dropdown"; gone at Stop). Options: Name, Parent, Position, Size, Anchor, Text, TextColor, Color, FontSize, Visible, ZOrder, Opacity, Image, Enabled, HorizontalAlignment, VerticalAlignment, PlaceholderText, MaxLength, ClearOnSubmit, and any other settable property of the type. |
| `Find(name)` | Function | The first GUI element with this name (tree order), or nil. |
| `FindAll(name)` | Function | Every GUI element with this name, as a list (empty when none). |
| `FindById(id)` | Function | The GUI element with this Id, or nil. |
| `FindPath(path)` | Function | The element at a path of names from the Canvas ("HUD/Menu/Play"), or nil. |
| `GetCanvasRect()` | Function | Returns the game view's x, y, width, height in window pixels (to place GUI at a Camera.WorldToScreen point). |
| `UI.GetHovered()` | Function | The topmost element that takes the pointer under it (nil when none). |
| `UI.GetNavigationEnabled()` | Function | Whether keyboard and controller navigation is on. |
| `UI.GetSelected()` | Function | The element navigation is on (nil when none). |
| `UI.GetTypes()` | Function | The element types UI.Create makes, in order. |
| `UI.IsPointerOverGui()` | Function | Whether the pointer is on the GUI this frame (over an element that takes it, holding one, or anywhere while a Modal shows): the game's mouse buttons and wheel are blocked then. |
| `MeasureText(text, fontSize?)` | Function | Returns the text's width and one line's height in pixels in the game GUI's font (for wrapping and fitting). |
| `Root` | Property | The Canvas every top-level element is inside. |
| `UI.SetNavigationEnabled(enabled)` | Function | Turns keyboard and controller navigation on or off: Tab / Shift+Tab, the arrow keys and the D-pad move between controls, Enter, Space or A presses, B steps back; Left / Right change a selected Slider. Off by default; while it is on, the keys it uses do not reach scripts that frame. |
| `UI.SetSelected(element?)` | Function | Moves navigation to an element (nil: none). False when it cannot be selected (hidden, disabled, not a control and not Selectable, outside the open Modal). |

### Vector2

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Vector2.add(a, b)` | Function | a + b. |
| `Vector2.angle(a, b)` | Function | Degrees from a to b, -180 to 180 (counter-clockwise positive). |
| `Vector2.clampMagnitude(v, maxLength)` | Function | v shortened to at most maxLength. |
| `Vector2.cross(a, b)` | Function | The z of the 3D cross product: positive when b is counter-clockwise from a. |
| `Vector2.distance(a, b)` | Function | The distance between two points. |
| `Vector2.dot(a, b)` | Function | The dot product. |
| `down (read-only)` | Property | (0, -1). |
| `Vector2.fromAngle(degrees)` | Function | The unit vector at this angle (degrees, 0 = (1, 0)). |
| `left (read-only)` | Property | (-1, 0). |
| `Vector2.lerp(a, b, t)` | Function | a + (b - a) * t (t is not clamped). |
| `Vector2.magnitude(v)` | Function | Its length. |
| `Vector2.max(a, b)` | Function | The larger of each component. |
| `Vector2.min(a, b)` | Function | The smaller of each component. |
| `Vector2.moveTowards(current, target, maxDelta)` | Function | current moved towards target by at most maxDelta. |
| `Vector2.mul(v, scale)` | Function | v times a number. |
| `Vector2.new(x?, y?)` | Function | A new vector; no arguments for (0, 0). |
| `Vector2.normalize(v)` | Function | The same direction with length 1 ((0, 0) stays (0, 0)). |
| `one (read-only)` | Property | (1, 1). |
| `Vector2.perpendicular(v)` | Function | v turned 90 degrees counter-clockwise: (-y, x). |
| `Vector2.reflect(v, normal)` | Function | v mirrored off a surface with this normal (length 1). |
| `right (read-only)` | Property | (1, 0). |
| `Vector2.rotate(v, degrees)` | Function | v turned by degrees (counter-clockwise). |
| `Vector2.sqrMagnitude(v)` | Function | Its length squared (cheaper; for comparisons). |
| `Vector2.sub(a, b)` | Function | a - b. |
| `up (read-only)` | Property | (0, 1). |
| `zero (read-only)` | Property | (0, 0), a new value each time. |

### Vector3

| Member | Kind | Summary |
|---|---|---|
| `x: number` | Property | X component (read-write). |
| `y: number` | Property | Y component (read-write). |
| `z: number` | Property | Z component (read-write). |

### Vector3Library

| Member | Kind | Summary |
|---|---|---|
| `add(a, b)` | Function | a + b. |
| `angle(a, b)` | Function | The angle between two vectors in degrees (0 to 180). |
| `clampMagnitude(v, maxLength)` | Function | The same direction, at most maxLength long (a speed limit). |
| `cross(a, b)` | Function | The cross product. |
| `distance(a, b)` | Function | The distance between two points. |
| `dot(a, b)` | Function | The dot product. |
| `lerp(a, b, t)` | Function | a + (b - a) * t. |
| `magnitude(v)` | Function | The length. |
| `moveTowards(a, b, maxDelta)` | Function | From a toward b by at most maxDelta, never past b (steady acceleration). |
| `mul(v, n)` | Function | v scaled by the number n. |
| `new(x, y, z)` | Function | A vector value (no arguments: 0, 0, 0); +, -, * and / work on vectors. |
| `normalize(v)` | Function | Length 1 in the same direction (zero stays zero). |
| `project(v, onto)` | Function | The part of v along onto. |
| `sub(a, b)` | Function | a - b. |

### Vector4

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `Vector4.distance(a, b)` | Function | The distance between two points. |
| `Vector4.dot(a, b)` | Function | The dot product. |
| `Vector4.lerp(a, b, t)` | Function | a + (b - a) * t. |
| `Vector4.magnitude(v)` | Function | Its length. |
| `Vector4.new(x?, y?, z?, w?)` | Function | A new vector; no arguments for (0, 0, 0, 0). |
| `Vector4.normalize(v)` | Function | The same direction with length 1. |
| `one (read-only)` | Property | (1, 1, 1, 1). |
| `zero (read-only)` | Property | (0, 0, 0, 0). |

### coroutine

| Member | Kind | Summary |
|---|---|---|
| `close(co)` | Function | Closes a suspended or dead coroutine. |
| `create(f)` | Function | A new coroutine running f. |
| `isyieldable(co?)` | Function | Whether the coroutine can yield. |
| `resume(co, ...)` | Function | Starts or continues co; returns true and its values, or false and an error. |
| `running()` | Function | The running coroutine, and whether it is the main one. |
| `status(co)` | Function | "suspended", "running", "normal" or "dead". |
| `wrap(f)` | Function | A function that resumes a new coroutine running f. |
| `yield(...)` | Function | Pauses the running coroutine, handing values to resume. |

### debug

| Member | Kind | Summary |
|---|---|---|
| `traceback(message?, level?)` | Function | The message followed by the call stack (e.g. for xpcall). |

### math

Also documented above, with types.

| Member | Kind | Summary |
|---|---|---|
| `abs(x)` | Function | Absolute value. |
| `acos(x)` | Function | Arc cosine (radians). |
| `math.approximately(a, b, epsilon?)` | Function | Whether a and b are equal within epsilon (relative to their size; default 1e-6). |
| `asin(x)` | Function | Arc sine (radians). |
| `atan(y, x?)` | Function | Arc tangent (radians). |
| `ceil(x)` | Function | Smallest integer >= x. |
| `clamp(x, min, max)` | Function | x kept within min..max (Wisko helper). |
| `cos(x)` | Function | Cosine of x (radians). |
| `deg(x)` | Function | Radians to degrees. |
| `math.deltaAngle(current, target)` | Function | The shortest difference between two angles in degrees (-180 to 180). |
| `exp(x)` | Function | e to the power x. |
| `floor(x)` | Function | Largest integer <= x. |
| `fmod(x, y)` | Function | Remainder of x / y (towards zero). |
| `huge` | Constant | Infinity. |
| `math.inverseLerp(a, b, value)` | Function | Where value is between a and b, as a fraction (0 at a, 1 at b; not clamped). |
| `math.isFinite(x)` | Function | Whether x is a number that is neither NaN nor infinite. |
| `math.isNaN(x)` | Function | Whether x is NaN. |
| `lerp(a, b, t)` | Function | a + (b - a) * t (Wisko helper). |
| `math.lerpAngle(a, b, t)` | Function | Interpolates angles in degrees the short way around. |
| `log(x, base?)` | Function | Logarithm (natural by default). |
| `max(x, ...)` | Function | Largest argument. |
| `maxinteger` | Constant | Largest integer. |
| `min(x, ...)` | Function | Smallest argument. |
| `mininteger` | Constant | Smallest integer. |
| `modf(x)` | Function | Integral and fractional parts. |
| `math.moveTowards(current, target, maxDelta)` | Function | current moved towards target by at most maxDelta. |
| `pi` | Constant | The value of pi. |
| `math.pingPong(t, length)` | Function | t bounced back and forth between 0 and length. |
| `rad(x)` | Function | Degrees to radians. |
| `random(m?, n?)` | Function | Random number: [0,1), [1,m] or [m,n]. |
| `randomseed(x?, y?)` | Function | Seeds math.random (one generator for every script in the game). |
| `math.remap(value, fromMin, fromMax, toMin, toMax)` | Function | value moved from the range fromMin..fromMax to toMin..toMax (not clamped). |
| `round(x)` | Function | The nearest whole number, halves away from zero (Wisko helper). |
| `sign(x)` | Function | -1, 0 or 1 (Wisko helper). |
| `sin(x)` | Function | Sine of x (radians). |
| `math.smoothDamp(current, target, velocity, smoothTime, deltaTime, maxSpeed?)` | Function | A critically damped spring towards target: the new value and velocity (keep the velocity for the next frame). |
| `math.smoothstep(edge0, edge1, x)` | Function | 0 below edge0, 1 above edge1, a smooth S-curve between. |
| `sqrt(x)` | Function | Square root. |
| `tan(x)` | Function | Tangent of x (radians). |
| `tointeger(x)` | Function | x as an integer, or nil. |
| `type(x)` | Function | "integer", "float" or nil. |
| `ult(m, n)` | Function | Unsigned integer comparison m < n. |
| `math.wrap(value, length)` | Function | value kept in 0..length by wrapping around (math.wrap(370, 360) is 10). |

### os

| Member | Kind | Summary |
|---|---|---|
| `clock()` | Function | CPU time used by the game, in seconds. |
| `date(format?, time?)` | Function | A formatted date, or a table with "*t". |
| `difftime(t2, t1)` | Function | Seconds between two times. |
| `time(t?)` | Function | The current time (or a date table's) as a number. |

### package

| Member | Kind | Summary |
|---|---|---|
| `config` | Constant | Path separators and marks (standard format). |
| `cpath` | Property | Native module path: empty (native modules are not available). |
| `loaded` | Property | Modules require has loaded, by name (this script's). |
| `path` | Property | Where require looks: "./?.lua;./?/init.lua" ("." is Assets/Scripts). |
| `preload` | Property | Loader functions for module names, tried first. |
| `searchers` | Property | The functions require uses to find a module. |
| `searchpath(name, path, sep?, rep?)` | Function | The first file for name along path, or nil and the files tried. |

### string

| Member | Kind | Summary |
|---|---|---|
| `byte(s, i?, j?)` | Function | Character codes of s[i..j]. |
| `char(...)` | Function | String from character codes. |
| `find(s, pattern, init?, plain?)` | Function | Start and end of the first match, or nil. |
| `format(fmt, ...)` | Function | Formatted string (like C printf). |
| `gmatch(s, pattern)` | Function | Iterator over all matches. |
| `gsub(s, pattern, repl, n?)` | Function | Copy with matches replaced; also returns the count. |
| `len(s)` | Function | Length in bytes. |
| `lower(s)` | Function | Lowercase copy. |
| `match(s, pattern, init?)` | Function | Captures of the first match, or nil. |
| `pack(fmt, ...)` | Function | Binary-packs values into a string. |
| `packsize(fmt)` | Function | Size of a pack format. |
| `rep(s, n, sep?)` | Function | s repeated n times. |
| `reverse(s)` | Function | Reversed copy (bytes). |
| `sub(s, i, j?)` | Function | Substring s[i..j]. |
| `unpack(fmt, s, pos?)` | Function | Values packed with string.pack. |
| `upper(s)` | Function | Uppercase copy. |

### table

| Member | Kind | Summary |
|---|---|---|
| `concat(t, sep?, i?, j?)` | Function | Joins t[i..j] into a string. |
| `insert(t, pos?, value)` | Function | Inserts a value (at the end by default). |
| `move(a1, f, e, t, a2?)` | Function | Copies a1[f..e] into a2 at t. |
| `pack(...)` | Function | Table of the arguments with field n. |
| `remove(t, pos?)` | Function | Removes and returns an element (the last by default). |
| `sort(t, comp?)` | Function | Sorts t in place. |
| `unpack(t, i?, j?)` | Function | Returns t[i..j] as values. |

### utf8

| Member | Kind | Summary |
|---|---|---|
| `char(...)` | Function | UTF-8 string from code points. |
| `charpattern` | Constant | Pattern matching one UTF-8 character. |
| `codepoint(s, i?, j?)` | Function | Code points of s[i..j]. |
| `codes(s)` | Function | Iterator over positions and code points. |
| `len(s, i?, j?)` | Function | Number of UTF-8 characters. |
| `offset(s, n, i?)` | Function | Byte position of the n-th character. |
