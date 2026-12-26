# Decals (Wisko 1.0.0)

A decal is a picture projected onto an object's surface: scratches, dirt, tyre marks, logos, bullet holes, posters.
- It is fitted to the surface's real triangles, on primitives and imported models alike.
- It is stored on that object, so it **moves, turns and scales with it**.
- It is lit and shadowed like the surface it lies on.
- Drawn by the Universal renderer.

## Editor

Open **ToolBench ▸ Sprite ▸ Decals**.
- **Image** picks a picture (copied into `Assets/Textures`); none gives a plain patch.
- **Size** sets the decal's size in studs, from 0.1 to 20.
- **Place: click surfaces** makes clicks in the 3D view put a decal where the mouse points, on the nearest visible
  object, instead of selecting.
- **Clear** removes the selected objects' decals.

Every placement and every clear is one undo step. Decals are saved in Scene.json under `"Decals"`.

## Lua

```lua
-- On this object, at a point on its surface, facing out along the surface normal
local hit = Physics.Raycast(origin, direction, 100)
if hit and hit.Object then
  hit.Object:AddDecal(hit.Point, hit.Normal, { Texture = "Assets/Textures/scratch.png", Size = 0.6, Rotation = math.random(0, 360) })
end

-- Wherever there is a surface under a point (the car's door, a wall, the road)
local car = Decals.Spawn(contactPoint, contactNormal, { Width = 1.2, Height = 0.15, Depth = 0.3, Color = "#2A2A2A", Opacity = 0.8 })

print(car and car.DecalCount)
car:ClearDecals()
```

| Option | |
|---|---|
| `Texture` | a project image (nil: a plain patch) |
| `Size`, or `Width` and `Height` | studs (default 1) |
| `Depth` | how deep it projects into the surface, in studs (default 0.5); Decals.Spawn also searches this far |
| `Rotation` | degrees about the normal |
| `Color` | `"#RRGGBB"` tint |
| `Opacity` | 0..1 |
| `Roughness` | 0 (shiny) to 1 (matte), default 0.8 |
| `Metallic` | 0 to 1, default 0: a scratch down to bare metal reflects like metal and stays bright on glossy paint |

**What a decal lands on:**
- `AddDecal` returns false when the decal would land on nothing.
- `Decals.Spawn` returns the object it landed on, or nil.
- Only surfaces facing the decal receive it, so it does not smear down the sides of a box.

**Many decals on one object** (a city tile, a long wall):
- Consecutive decals with the same look (picture, colour, opacity, roughness, metallic) are drawn as one mesh: one draw
  for the run instead of one per decal.
- To give different symbols the same look, put them in one atlas picture. A decal saved in Scene.json can show part of
  its picture: `"Uv": [u0, v0, u1, v1]` (0..1, from the top left; default the whole picture).
- On a large mesh (4,096 triangles or more) a decal clips only the triangles near it, so placing many costs little.
- `Decals.Spawn` tries every visible object in the scene. In a big scene, prefer `object:AddDecal` on the object you
  know.

**Limits:**
- An object keeps at most 128 decals; the oldest go first.
- Decals made in Play go at Stop, like every Play change.

## Platforms

- **Windows / OpenGL:** drawn with a depth bias, so decals never flicker against their surface.
- **macOS / Metal:** decals are drawn, but without the depth bias, so they can flicker. See
  `docs/wisko-1.0.0/metal-pending/M3-decal-depth-bias.md`.
- **Classic renderer:** draws no decals.
- **Animated models:** decals stay in the bind pose (they do not follow bones).
