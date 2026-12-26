# Wisko Lua API coverage matrix

Generated from `Engine/Scripting/Api/LuaApiCoverage.cs` by `Wisko.Tests --generate-lua-api-docs docs`; a check fails when this file is out of date, when a Lua name below does not exist, when an engine global is missing from the matrix, or when a gap has no reason. The [reference](WISKO-LUA-API-REFERENCE.md) documents every name.

| Status | Meaning | Count |
|---|---|---|
| exposed | Scripts can use it, through the names listed. | 62 |
| partial | Scripts can use part of it; the notes say what is missing. | 4 |
| missing | Gameplay could use it, but scripts cannot yet; the notes say why. | 5 |
| editor-only | For making games in the editor, not for games. | 2 |
| internal | An engine detail; scripts get its effects. | 2 |
| security-sensitive | Withheld on purpose: it would let a project reach beyond itself. | 7 |
| unsuitable | Not suited to a script API (native code, raw memory, reflection). | 2 |

## Objects

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Find and query scene objects (name, id, tag, type) | exposed | `Scene.Find`, `Scene.FindAll`, `Scene.FindById`, `Scene.FindAllByTag`, `Scene.FindAllByType`, `Scene.GetAll`, `Scene.Count` |  |
| Create, clone and destroy primitives at run time | exposed | `Scene.Create`, `ScriptObject.Clone`, `ScriptObject.Destroy`, `ScriptObject.OnDestroyed` | At most 10,000 created Parts. |
| Spawn imported models at run time | partial | `ScriptObject.Clone` | Scene.Create refuses "Model": clone a model placed in the editor. Creating one from a model file would also need the export to package it. |
| Object properties (name, visibility, colour, type, existence) | exposed | `ScriptObject.Name`, `ScriptObject.Visible`, `ScriptObject.Color`, `ScriptObject.Type`, `ScriptObject.Exists`, `ScriptObject.Id` |  |
| Transforms and directions | exposed | `ScriptObject.Transform`, `Transform`, `ScriptObject.Forward`, `ScriptObject.LookAt`, `ScriptObject.Rotate`, `ScriptObject.RotateAround`, `ScriptObject.PointToWorld`, `ScriptObject.VectorToLocal`, `ScriptObject.Teleport` |  |
| Parenting and hierarchy (including attaching to bones) | exposed | `ScriptObject.SetParent`, `ScriptObject.Parent`, `ScriptObject.GetChildren` |  |
| Tags and attributes (with change events) | exposed | `ScriptObject.AddTag`, `ScriptObject.HasTag`, `ScriptObject.GetTags`, `ScriptObject.SetAttribute`, `ScriptObject.GetAttribute`, `ScriptObject.OnAttributeChanged` |  |
| Scripts on objects and talking to them | exposed | `ScriptObject.AttachScript`, `ScriptObject.GetScript`, `ScriptHandle`, `self`, `Shared` |  |
| Editor groups (the outliner's folders) | editor-only | — | Groups organise the editor's outliner; games use parenting (SetParent) for structure. |

## Math

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Vectors, quaternions, matrices | exposed | `Vector2`, `Vector3`, `Vector3Library`, `Vector4`, `Quaternion`, `Matrix4` |  |
| Colours and GUI dimensions | exposed | `Color`, `Dim2` |  |
| Extra math (clamp, lerp, round...) | exposed | `math` |  |
| Seeded random numbers and noise | exposed | `Random`, `RandomLibrary`, `Noise` |  |
| Easing curves and paths | exposed | `Easing`, `Path`, `PathLibrary`, `PathFollower` |  |

## Input

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Keyboard keys (physical positions, US names; AZERTY Z is "W") | exposed | `Input.IsKeyDown`, `Input.IsKeyPressed`, `Input.IsKeyReleased`, `Input.GetAxis`, `Input.GetKeysPressed`, `Input.GetKeyNames` | Physical keys keep WASD-style controls in the same place on every layout; GetKeyLabel shows players what their layout prints. |
| Typed text and key labels (keyboard layout, accents) | exposed | `Input.GetTextInput`, `Input.GetKeyLabel`, `Input.IsTyping` |  |
| Mouse buttons, position, movement and wheel | exposed | `Input.IsMouseButtonDown`, `Input.GetMousePosition`, `Input.mouseDeltaX`, `Input.scrollDelta` |  |
| Cursor visibility and mouse lock | exposed | `Input.SetCursorVisible`, `Input.GetCursorVisible`, `Input.SetMouseLocked`, `Input.MouseLocked` |  |
| Controllers (buttons, sticks, triggers, dead zone) | exposed | `Input.IsGamepadButtonDown`, `Input.GetGamepadStick`, `Input.GetGamepadAxis`, `Input.GetGamepads`, `Input.SetGamepadDeadZone`, `GamepadButton`, `GamepadStick`, `GamepadAxis` |  |
| Named actions with rebinding | exposed | `Input.BindAction`, `Input.AddBinding`, `Input.RemoveAction`, `Input.IsActionPressed`, `Input.GetActionValue`, `Input.GetActionAxis` |  |
| GUI takes the input it uses (blocking the game underneath) | exposed | `UI.IsPointerOverGui` | Pointer over an active element or a modal, and the keyboard while a TextBox has focus, are not given to gameplay input. |
| Controller rumble | missing | — | GLFW (the windowing library) has no rumble API; it would need a new native dependency (owner approval). |
| Custom cursor images | missing | — | Not implemented; the cursor can be shown, hidden or locked. |
| Touch screens | missing | — | Wisko targets desktop computers; touch arrives as the mouse where the system does that. |

## Camera

| Capability | Status | Lua | Notes |
|---|---|---|---|
| The game camera (position, rotation, field of view) | exposed | `Camera`, `Camera.Position`, `Camera.FieldOfView`, `Camera.LookAt` |  |
| Screen and world conversion | exposed | `Camera.WorldToScreen`, `Camera.ScreenPointToRay`, `Camera.ViewportWidth` |  |
| Extra cameras: follow, camera paths, live feeds into the GUI | exposed | `Cameras`, `GameCamera`, `GameCamera.Follow`, `GameCamera.PlayPath`, `GameCamera.CreateFeed`, `CameraPlayback` |  |

## Physics

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Rigid bodies (mass, velocity, damping, gravity, sleeping) | exposed | `ScriptObject.Anchored`, `ScriptObject.Mass`, `ScriptObject.LinearVelocity`, `ScriptObject.AngularVelocity`, `ScriptObject.GravityScale`, `ScriptObject.IsSleeping`, `ScriptObject.Wake` |  |
| Forces, impulses and torque | exposed | `ScriptObject.ApplyForce`, `ScriptObject.ApplyImpulse`, `ScriptObject.ApplyTorque`, `ScriptObject.ApplyForceAtPoint` |  |
| Collision and trigger events | exposed | `OnCollisionEnter`, `OnCollisionStay`, `OnCollisionExit`, `Contact`, `ScriptObject.OnTriggerEntered`, `ScriptObject.OnTriggerExited` |  |
| Queries (raycasts, sphere casts, overlaps) | exposed | `Physics.Raycast`, `Physics.RaycastAll`, `Physics.SphereCast`, `Physics.OverlapBox`, `Physics.OverlapSphere`, `RaycastResult` | At most 1,000 results per query. |
| Collision groups and per-pair ignores | exposed | `Physics.SetGroupsCollide`, `Physics.GroupsCollide`, `ScriptObject.CollisionGroup`, `ScriptObject.IgnoreCollisionWith` |  |
| Joints (weld, hinge with motor and limits, ball socket) | exposed | `Physics.CreateWeld`, `Physics.CreateHinge`, `Physics.CreateBallSocket`, `Joint` |  |
| World gravity | exposed | `Physics.Gravity` |  |
| Solver settings (time step, iterations) | internal | — | Fixed by the engine for stable, identical physics in the editor and exported games. |

## Rendering

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Graphics settings (quality, shadows, bloom, ambient occlusion, tone mapping) | exposed | `Graphics`, `Graphics.Quality`, `Graphics.Shadows`, `Graphics.Bloom` |  |
| Atmosphere (sky, sun, fog, exposure) | exposed | `Atmosphere`, `Atmosphere.SunElevation`, `Atmosphere.FogEnabled` |  |
| Lights | exposed | `ScriptObject.AddLight`, `ScriptObject.Light`, `Light` |  |
| Reflection probes | exposed | `ScriptObject.AddReflectionProbe`, `ReflectionProbe` |  |
| Render statistics | exposed | `Graphics.Stats`, `RenderStats` |  |
| Debug drawing | exposed | `DebugDraw`, `DebugDraw.Line`, `DebugDraw.Box` |  |
| Custom shaders and render passes | unsuitable | — | Shader code runs on the GPU driver outside the sandbox and differs per backend (OpenGL, Metal); materials and presets cover looks. |

## Materials

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Per-object materials (colour, PBR, textures, toon, outline, UVs) | exposed | `ScriptObject.GetMaterial`, `Material`, `Material.Roughness`, `Material.BaseColorTexture`, `Material.ApplyPreset` |  |
| Shared materials | exposed | `Materials`, `Materials.Get`, `ScriptObject.SetSharedMaterial`, `ScriptObject.GetSharedMaterial` |  |

## Animation

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Model animations (play, cross-fade, speed, time, loop, events) | exposed | `ScriptObject.PlayAnimation`, `ScriptObject.CrossFadeAnimation`, `ScriptObject.SetAnimationSpeed`, `ScriptObject.OnAnimationFinished`, `ScriptObject.GetAnimations` |  |
| Bones | partial | `ScriptObject.GetBones`, `ScriptObject.GetBoneTransform`, `ScriptObject.HasBone` | Bones can be read and objects attached to them (SetParent with a bone); writing bone poses (inverse kinematics) is not exposed. |
| GUI tweens | exposed | `Tween`, `TweenHandle`, `TweenInfo` |  |

## Audio

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Sounds (WAV, OGG, MP3, FLAC): play, stop, pitch, pan, loops, fades | exposed | `Audio.Play`, `Audio.PlayAt`, `Sound`, `Audio.Preload`, `Audio.StopAll` |  |
| Buses, volumes and effects | exposed | `Audio.CreateBus`, `Audio.SetBusVolume`, `Audio.SetBusEffect`, `Audio.SetBusMuted` |  |
| Sounds on objects (spatial) | exposed | `ScriptObject.AddSound`, `PartSound` |  |
| Microphone input | security-sensitive | — | Recording the player is a privacy matter; not offered. |

## Effects

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Particles | exposed | `Particles`, `Particles.CreateEmitter`, `ScriptObject.AddParticles`, `ParticleEmitter` |  |
| Decals | exposed | `Decals.Spawn`, `ScriptObject.AddDecal`, `ScriptObject.ClearDecals` |  |
| World-space sprites and text | exposed | `ScriptObject.AddSprite`, `Sprite`, `Sprite.Text` |  |
| Drawing canvases on objects | exposed | `ScriptObject.AddCanvas`, `Canvas`, `Canvas.DrawText` |  |

## GUI

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Retained-mode GUI elements (10 types), properties, layout, styling | exposed | `UI`, `UI.Create`, `GuiElement`, `GuiRoot`, `LayoutMode`, `AutoSize` |  |
| GUI events (click, value, drag, scroll, selection, hover) | exposed | `GuiElement.OnClick`, `GuiElement.OnValueChanged`, `GuiElement.OnDrag`, `GuiElement.OnScroll`, `GuiElement.OnSelected` |  |
| Keyboard and controller navigation | exposed | `UI.SetNavigationEnabled`, `UI.GetSelected`, `UI.SetSelected` |  |
| Ready-made widgets (themes, dialogs, tabs, lists, toasts) | exposed | `require` | require("Wisko.UI"), a built-in Lua module. |
| Fonts | partial | `GuiElement.FontWeight`, `GuiElement.FontSize`, `FontWeight` | Three built-in faces (Regular, SemiBold, Monospace); a project's own .ttf/.otf files cannot be used by the GUI yet. |

## Assets

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Project files by path (images, sounds, materials, textures) | partial | `Audio.GetSounds`, `Audio.Preload`, `Materials.Names`, `GuiElement.Image`, `Sprite.Texture`, `Material.BaseColorTexture` | Paths are checked to stay inside Assets. There is no general asset listing: an exported game set to Content: Referenced holds only the files the project names, so a listing would differ from the editor. |

## Lifecycle

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Lifecycle functions | exposed | `Start`, `Update`, `LateUpdate` |  |
| Time, time scale and frame updates | exposed | `Time`, `Time.deltaTime`, `Time.SetTimeScale`, `Time.OnUpdate` |  |
| Timers | exposed | `Timer`, `Timer.After`, `Timer.Every`, `TimerHandle` | At most 10,000 per script. |
| Events between scripts | exposed | `Events`, `Events.On`, `Events.Emit`, `Connection` |  |
| In-game day and night clock | exposed | `GameTime`, `GameTime.At`, `GameTime.OnHourChanged` |  |

## Scenes

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Loading other scenes | missing | — | A project has one scene (project.json names it); several scenes need a project format change (owner approval). |

## Game

| Capability | Status | Lua | Notes |
|---|---|---|---|
| The game itself (name, version, exported or not, quit, fullscreen) | exposed | `Game`, `Game.Quit`, `Game.Fullscreen`, `Game.IsExported` |  |
| Display resolution and vsync | missing | — | The exported game's display settings file holds them; scripts can switch fullscreen only. |
| Saves, kept per project (and per player in exported games) | exposed | `GameSave`, `GameSave.Save`, `GameSave.Load`, `GameSave.List` | Slot names cannot hold paths; 16 MB a save, 1,000 slots. |

## AI

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Navigation (walkable grid, paths, agents) | exposed | `Navigation`, `Navigation.FindPath`, `Navigation.CreateAgent`, `NavAgent` |  |
| Perception (sight, noise, sensors) | exposed | `Perception`, `Perception.CanSee`, `Perception.CreateSensor`, `Sensor` |  |

## Chat

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Text chat (channels, history, filters, rate limits) | exposed | `Chat`, `ChatChannel`, `ChatMessage`, `ChatSender` | The transport is local or simulated; see the networking row. |

## Lua

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Standard library (restricted) | exposed | `string`, `table`, `utf8`, `coroutine`, `math`, `os`, `debug`, `package` | os has only clock, date, difftime and time; debug only traceback; no io, loadfile, dofile, string.dump or binary chunks. |
| Modules | exposed | `require`, `package` | Only project scripts (Assets) and built-in modules; at most 16 MB a file. |

## System

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Files and folders | security-sensitive | — | No io library: scripts reach project files only through the engine (paths checked) and keep data with GameSave. |
| Other projects and the player's files | security-sensitive | — | Every path is resolved inside the running project; saves are per project. |
| Processes, environment variables, exiting the editor | security-sensitive | — | os.execute, os.getenv, os.exit, os.remove, os.rename and io.popen are removed; Game.Quit closes an exported game, and in the editor only leaves Play. |
| Native libraries | security-sensitive | — | package.loadlib and C module searchers are removed (package.cpath is empty). |
| Networking | security-sensitive | — | No sockets or HTTP: a project could send the player's data anywhere. Chat's transport is the engine's. |
| Clipboard | security-sensitive | — | Not offered to games (a game could read what the player copied elsewhere); GUI TextBoxes paste as the player asks. |

## Engine

| Capability | Status | Lua | Notes |
|---|---|---|---|
| Editor internals (selection, undo, tools, project management, export) | editor-only | — | Games run the same in the editor and exported; nothing in the API depends on the editor. |
| Reflection, raw memory, native pointers, engine objects | unsuitable | — | Scripts see only values and handles the API defines; handles are checked on every use (destroyed things fail cleanly). |
| The garbage collector's controls | internal | — | collectgarbage("count") reads the heap; stop, step and the modes are refused because the collector is shared by every script. |
