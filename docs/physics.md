# Physics

Wisko simulates physics with [BepuPhysics](https://github.com/bepu/bepuphysics2) while you Play. Stop restores every
object to where it was.

## Anchored and simulated objects

- **Anchored** objects (the anchor button in Main Tools) stay where you put them: floors, walls, platforms.
- **Unanchored** objects are simulated: gravity pulls them, they collide, bounce and roll.
- Imported models use the **Default** collider, which is not simulated. Choose a collider in the **Physics** panel
  (ToolBench menu) or from Lua: Box, Sphere, Capsule, Convex Hull, Mesh, Compound or Auto.

## What you can control

| Topic | Editor | Lua |
|---|---|---|
| Collider shape, touch and query settings | Physics panel | [Colliders](lua-api.md#colliders-touch-and-query-settings-wisko-100) |
| Pass-through objects, triggers, collision groups | Physics panel | [Collision control](lua-api.md#collision-control) |
| Gravity scale, damping, moving and spinning parts, conveyors | | [Motion](lua-api.md#motion-gravity-scale-damping-moving-and-spinning-parts-conveyors) |
| Forces, impulses, mass | | [Forces](lua-api.md#forces-at-a-point-mass-local-space) |
| Welds, hinges, ball sockets and other joints | | [Joints](lua-api.md#joints) |
| Raycasts, overlap queries, world gravity | | [Physics queries](lua-api.md#physics-queries-and-gravity) |

The **Physics Playground** template is a working starting point.

## Good to know

- Very fast or thin moving objects can pass through thin walls; set `ContinuousCollision = true` on them.
- Physics runs only in Play. In the editor, objects stay exactly where you place them.
