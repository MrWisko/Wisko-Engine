# World-space 2D and particles (Wisko 1.0.0)

Pictures, text and particles in the 3D world are drawn by the **Universal renderer** in one batch of textured quads.
- **Order:** see-through quads are drawn back to front; glowing (additive) quads are drawn after them.
- **Depth:** they are hidden behind objects in front of them, and they never hide each other's depth.
- **Classic renderer:** sprite objects show their box, and particles are plain coloured squares.

## Sprites (Sprite2D, Billboard2D, AnimatedSprite2D, Text2D)

Any object can be shown as a 2D picture or as text instead of its shape. Its Size X is the width and Size Y the
height; text keeps its proportions from Size Y. The object still collides as its shape unless **Can Collide** is off.

**Editor: ToolBench ▸ Sprite.** Select objects, then:
- **Make sprite** shows the selection as a sprite; **Show shape** shows the normal shape again.
- **Image** picks a picture. Pictures are copied into `Assets/Textures`, like material textures.
- **Text** shows text instead of the image. `\n` starts a new line; empty text shows the image again.
- **Facing** chooses how it turns (see below).
- **Columns / Rows** split the image into an atlas of frames.
- **Frames/s** animates through the frames (0 = still).
- **Opacity**, **Additive (glow)**, **Lit by the scene** and **Text background** change how it looks.

Every change is one undo step, and the settings are saved in Scene.json under `"Sprite"`.

| Facing | | Typical use |
|---|---|---|
| Billboard | always faces the camera | labels, effects, far trees |
| Upright | turns about the up axis toward the camera, stays vertical | characters, trees, signs on posts |
| Fixed | flat in the object's own X-Y plane, turned with it | posters, signs on walls, floor markings |

**Atlas animation.** Frames are numbered from 0 at the top-left, row by row. With Frames/s above 0 the sprite plays
from `Frame` to `LastFrame` (0 = the atlas's last frame) and loops unless Loop is off.

```lua
local tree = Scene.Find("Tree")
tree:AddSprite({ Texture = "Assets/Textures/tree.png", Facing = "Upright" })

local coin = Scene.Find("Coin")
local s = coin:AddSprite({ Texture = "Assets/Textures/coin_spin.png", Columns = 8, Rows = 1, Fps = 12, Additive = true })
s.Opacity = 0.8

local sign = Scene.Find("ShopSign")
sign:AddSprite({ Text = "OPEN", TextBackground = true })
sign.Color = "#FFE070"        -- text colour (the object's colour)
sign.Sprite.Text = "CLOSED"
sign:RemoveSprite()           -- its shape again
```

## Particles

`Particles.CreateEmitter` (see lua-gameplay-systems.md) gained these members in 1.0.0. They are drawn by the Universal
renderer.

| Member | |
|---|---|
| `Texture` | a project image (nil: plain colour) |
| `Columns`, `Rows` | atlas frames |
| `FrameMode` | `"OverLife"` (flipbook from first to last frame), `"Random"` (one each) or `"Fixed"` (`Frame`) |
| `Additive` | added to what is behind it (fire, sparks, magic) instead of blended over it (smoke, dust) |
| `Lit` | the scene's light darkens and colours it (default on); off: it glows at its own colour |
| `ColorOverLife` | `{ { 0, "#FFE080" }, { 1, "#401008" } }`: up to 8 keys, time 0 (born) to 1 (gone) |
| `AlphaOverLife` | `{ { 0, 0 }, { 0.2, 1 }, { 1, 0 } }`: fade in and out |
| `SizeOverLife` | `{ { 0, 0.5 }, { 1, 2 } }`: multiplies Size |
| `Spin`, `RandomRotation` | turning speed in °/s (each particle up to it, either way); a random start angle |
| `TrailFade` | for streaks (`Length` above 0): the tail's opacity, 0 fades the trail out to nothing |

```lua
Particles.CreateEmitter({
  Position = torch.Transform.Position, Rate = 120, Lifetime = 1.2, Velocity = Vector3.new(0, 3, 0), Spread = 0.3, Size = 0.8,
  Texture = "Assets/Textures/flame.png", Columns = 4, Rows = 4, FrameMode = "OverLife",
  Additive = true, Lit = false, Spin = 60, RandomRotation = true,
  ColorOverLife = { { 0, "#FFE080" }, { 0.5, "#FF6020" }, { 1, "#401008" } },
  AlphaOverLife = { { 0, 0 }, { 0.15, 1 }, { 1, 0 } },
  SizeOverLife = { { 0, 0.6 }, { 1, 1.6 } },
})
```

### Particles on an object: the Particles panel

**ToolBench ▸ Particles** opens the Environment & Graphics panel on its **Particles** tab. It works on the selected
objects (several at once).

**Adding and choosing an effect:**
- **Add:** Default, or a preset: Fire, Smoke, Sparks, Rain, Snow, Dust, Magic, Fountain or Exhaust.
- **Preset:** switches the whole effect to another preset. It shows "Custom" once edited.
- **Effect asset:** uses a saved effect (below). **Save as Effect Asset** makes one from this object's effect.

**Settings:**
- **Play on Start:** emit from the first frame of Play. Off: a script turns it on (`object.Particles.Enabled = true`).
- **Emission:** Rate, Lifetime, Max Particles, the area particles start in (Area X / Y / Z).
- **Motion:** Velocity X / Y / Z (world axes), Spread, Gravity (a multiple of the world's), Spin, Random Rotation.
- **Look:**
  - Start and End Color, Size and End Size, Fade In and Fade Out (shares of a particle's life);
  - Streak Length (with Streak Fade), Additive (glow), Lit by the scene;
  - a Texture with atlas Columns and Rows.
- **Preview:** **Burst** spawns a handful at once; **Remove Particles**.

**Editing and preview:**
- Every edit is one undo step; a whole slider drag is one step.
- **Selected objects preview their particles live in Edit Mode** (Universal renderer).
- In Play each object with particles gets its own emitter. It follows the object.
- In Play the tab is read-only.

**Saving:** an object's effect is saved in Scene.json (`"Particles"`: the settings, the asset and Play on Start). The
panel's simple keys (end colour, fades, end size) write the same over-life keys as `ColorOverLife`, `AlphaOverLife` and
`SizeOverLife`. Editing them replaces any custom keys a script set.

**Effect assets** (`Assets/Effects/<name>.particles.json`) are shared:
- Objects using one show its settings.
- **An edit on any of them changes the asset and every object using it** (one undo step for all).
- **Unlink** keeps the values as the object's own.
- Effect assets are written by **Save Project**. Don't Save leaves the files as they were. A new asset that nothing uses
  is not written.

**From Lua:**

```lua
local fire = torch:AddParticles("Fire", { Rate = 80 })          -- a preset (or an asset path, or nothing), emitting now
torch.Particles.Enabled = false                                 -- object.Particles is the object's ParticleEmitter
chimney:AddParticles("Assets/Effects/Chimney Smoke.particles.json")
torch:RemoveParticles()
```

- `AddParticles` takes ParticleEmitter settings as options. It refuses `Position` and `FollowCamera`: the emitter follows
  its object.
- Unknown presets, missing assets and paths outside the project are refused with a message.

## Canvas2D: a picture scripts draw on

`object:AddCanvas(width, height, options?)` shows the object as a sprite whose picture scripts draw on.
- The size is 8 to 1024 pixels each way.
- `options` takes Sprite settings, such as `{ Facing = "Fixed" }`.
- `object.Canvas` is the picture, or nil.

```lua
local board = Scene.Find("Scoreboard")
local c = board:AddCanvas(256, 128, { Facing = "Fixed" })
c:Clear("#101820")
c:FillRect(8, 8, 240, 30, "#FF8800")
c:DrawText("SCORE " .. score, 14, 48, 32, "#FFFFFF")
c:DrawLine(0, 120, 255, 120, "#FFFFFF80", 2)
c:FillCircle(220, 90, 16, "#30D158")
c:DrawImage("Assets/Textures/logo.png", 8, 80, 40, 40)
print(c:GetPixel(10, 10))   -- "#FF8800FF"
```

**Drawing:**
- Methods: `Clear`, `SetPixel`, `GetPixel`, `FillRect`, `DrawRect`, `DrawLine`, `FillCircle`, `DrawCircle`, `DrawText` and
  `DrawImage`.
- Coordinates are pixels from the top left.
- Colours are `"#RRGGBB"` or `"#RRGGBBAA"`; half-transparent colours blend.
- Lines and circles have soft edges.
- The picture is uploaded again only in a frame where it changed.

**Lifetime:**
- **A canvas is a Play-time picture.**
- Scene.json keeps only the canvas size (`"CanvasWidth"`, `"CanvasHeight"` in the Sprite).
- In Edit Mode a canvas shows a faint checkerboard.
- Stop clears what was drawn.

Errors name the problem:
- a key out of time order;
- a time outside 0..1;
- more than 8 keys;
- a colour that is not `"#RRGGBB"`;
- a texture path outside the project;
- an image format the engine does not read;
- an unknown FrameMode.

## Limits and platforms

**Limits:**
- Up to 80,000 quads per frame: sprites and particles together.
- Particles keep their 1.0 limits: 64 emitters, 20,000 each, 60,000 in all.
- Text is drawn with the editor's font (Inter SemiBold), up to 500 characters.

**Behaviour to know:**
- **Camera feeds** show billboards turned toward the main view's camera.
- **Sprite animation** runs on the editor's clock in Edit Mode and Play alike. Time.SetTimeScale does not slow it.
- **Particle preview** runs for the selected objects only (up to 16).

**Platforms:**
- **Windows / OpenGL:** drawn and tested.
- **macOS / Metal:** the data, editor and Lua are the same. The Metal Universal backend does not draw the quads yet; see
  `docs/wisko-1.0.0/metal-pending/M2-M9-sprites.md`.
