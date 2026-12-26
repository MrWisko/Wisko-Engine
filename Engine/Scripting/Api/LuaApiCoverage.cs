using System.Text;

namespace Wisko.Engine.Scripting.Api;

/// <summary>How far an engine capability is reachable from Lua (WISKO-LUA-API-COVERAGE-MATRIX.md).</summary>
public enum LuaCoverageStatus
{
    /// <summary>Scripts can use it fully, through the names listed.</summary>
    Exposed,

    /// <summary>Scripts can use part of it; the notes say what is missing.</summary>
    Partial,

    /// <summary>Gameplay could use it, but scripts cannot yet; the notes say why.</summary>
    Missing,

    /// <summary>It exists for making games in the editor, not for games to use.</summary>
    EditorOnly,

    /// <summary>An implementation detail of the engine; scripts get its effects, never the thing.</summary>
    Internal,

    /// <summary>Withheld on purpose: giving it to scripts would let a project reach beyond itself.</summary>
    SecuritySensitive,

    /// <summary>Not suited to a script API at all (native code, raw memory, reflection...).</summary>
    Unsuitable
}

/// <summary>One engine capability, how scripts reach it (catalog names: "Physics.Raycast", "ScriptObject", "Start"), and why.</summary>
public sealed record LuaCoverageEntry(string Area, string Capability, LuaCoverageStatus Status, string[] Lua, string Notes);

/// <summary>
/// The coverage policy's single source: every gameplay-facing engine capability with its status. A check keeps it honest
/// (every Lua name exists in the catalog, every engine global is classified, every gap gives its reason) and
/// WISKO-LUA-API-COVERAGE-MATRIX.md is generated from it.
/// </summary>
public static class LuaApiCoverage
{
    private static LuaCoverageEntry E(string area, string capability, string[] lua, string notes = "") =>
        new(area, capability, LuaCoverageStatus.Exposed, lua, notes);

    private static LuaCoverageEntry P(string area, string capability, string[] lua, string notes) =>
        new(area, capability, LuaCoverageStatus.Partial, lua, notes);

    private static LuaCoverageEntry G(string area, string capability, LuaCoverageStatus status, string notes, params string[] lua) =>
        new(area, capability, status, lua, notes);

    public static IReadOnlyList<LuaCoverageEntry> Entries { get; } =
    [
        // Objects
        E("Objects", "Find and query scene objects (name, id, tag, type)", ["Scene.Find", "Scene.FindAll", "Scene.FindById", "Scene.FindAllByTag", "Scene.FindAllByType", "Scene.GetAll", "Scene.Count"]),
        E("Objects", "Create, clone and destroy primitives at run time", ["Scene.Create", "ScriptObject.Clone", "ScriptObject.Destroy", "ScriptObject.OnDestroyed"],
            "At most 10,000 created Parts."),
        P("Objects", "Spawn imported models at run time", ["ScriptObject.Clone"],
            "Scene.Create refuses \"Model\": clone a model placed in the editor. Creating one from a model file would also need the export to package it."),
        E("Objects", "Object properties (name, visibility, colour, type, existence)", ["ScriptObject.Name", "ScriptObject.Visible", "ScriptObject.Color", "ScriptObject.Type", "ScriptObject.Exists", "ScriptObject.Id"]),
        E("Objects", "Transforms and directions", ["ScriptObject.Transform", "Transform", "ScriptObject.Forward", "ScriptObject.LookAt", "ScriptObject.Rotate", "ScriptObject.RotateAround", "ScriptObject.PointToWorld", "ScriptObject.VectorToLocal", "ScriptObject.Teleport"]),
        E("Objects", "Parenting and hierarchy (including attaching to bones)", ["ScriptObject.SetParent", "ScriptObject.Parent", "ScriptObject.GetChildren"]),
        E("Objects", "Tags and attributes (with change events)", ["ScriptObject.AddTag", "ScriptObject.HasTag", "ScriptObject.GetTags", "ScriptObject.SetAttribute", "ScriptObject.GetAttribute", "ScriptObject.OnAttributeChanged"]),
        E("Objects", "Scripts on objects and talking to them", ["ScriptObject.AttachScript", "ScriptObject.GetScript", "ScriptHandle", "self", "Shared"]),
        G("Objects", "Editor groups (the outliner's folders)", LuaCoverageStatus.EditorOnly, "Groups organise the editor's outliner; games use parenting (SetParent) for structure."),

        // Math
        E("Math", "Vectors, quaternions, matrices", ["Vector2", "Vector3", "Vector3Library", "Vector4", "Quaternion", "Matrix4"]),
        E("Math", "Colours and GUI dimensions", ["Color", "Dim2"]),
        E("Math", "Extra math (clamp, lerp, round...)", ["math"]),
        E("Math", "Seeded random numbers and noise", ["Random", "RandomLibrary", "Noise"]),
        E("Math", "Easing curves and paths", ["Easing", "Path", "PathLibrary", "PathFollower"]),

        // Input
        E("Input", "Keyboard keys (physical positions, US names; AZERTY Z is \"W\")", ["Input.IsKeyDown", "Input.IsKeyPressed", "Input.IsKeyReleased", "Input.GetAxis", "Input.GetKeysPressed", "Input.GetKeyNames"],
            "Physical keys keep WASD-style controls in the same place on every layout; GetKeyLabel shows players what their layout prints."),
        E("Input", "Typed text and key labels (keyboard layout, accents)", ["Input.GetTextInput", "Input.GetKeyLabel", "Input.IsTyping"]),
        E("Input", "Mouse buttons, position, movement and wheel", ["Input.IsMouseButtonDown", "Input.GetMousePosition", "Input.mouseDeltaX", "Input.scrollDelta"]),
        E("Input", "Cursor visibility and mouse lock", ["Input.SetCursorVisible", "Input.GetCursorVisible", "Input.SetMouseLocked", "Input.MouseLocked"]),
        E("Input", "Controllers (buttons, sticks, triggers, dead zone)", ["Input.IsGamepadButtonDown", "Input.GetGamepadStick", "Input.GetGamepadAxis", "Input.GetGamepads", "Input.SetGamepadDeadZone", "GamepadButton", "GamepadStick", "GamepadAxis"]),
        E("Input", "Named actions with rebinding", ["Input.BindAction", "Input.AddBinding", "Input.RemoveAction", "Input.IsActionPressed", "Input.GetActionValue", "Input.GetActionAxis"]),
        E("Input", "GUI takes the input it uses (blocking the game underneath)", ["UI.IsPointerOverGui"],
            "Pointer over an active element or a modal, and the keyboard while a TextBox has focus, are not given to gameplay input."),
        G("Input", "Controller rumble", LuaCoverageStatus.Missing, "GLFW (the windowing library) has no rumble API; it would need a new native dependency (owner approval)."),
        G("Input", "Custom cursor images", LuaCoverageStatus.Missing, "Not implemented; the cursor can be shown, hidden or locked."),
        G("Input", "Touch screens", LuaCoverageStatus.Missing, "Wisko targets desktop computers; touch arrives as the mouse where the system does that."),

        // Camera
        E("Camera", "The game camera (position, rotation, field of view)", ["Camera", "Camera.Position", "Camera.FieldOfView", "Camera.LookAt"]),
        E("Camera", "Screen and world conversion", ["Camera.WorldToScreen", "Camera.ScreenPointToRay", "Camera.ViewportWidth"]),
        E("Camera", "Extra cameras: follow, camera paths, live feeds into the GUI", ["Cameras", "GameCamera", "GameCamera.Follow", "GameCamera.PlayPath", "GameCamera.CreateFeed", "CameraPlayback"]),

        // Physics
        E("Physics", "Rigid bodies (mass, velocity, damping, gravity, sleeping)", ["ScriptObject.Anchored", "ScriptObject.Mass", "ScriptObject.LinearVelocity", "ScriptObject.AngularVelocity", "ScriptObject.GravityScale", "ScriptObject.IsSleeping", "ScriptObject.Wake"]),
        E("Physics", "Forces, impulses and torque", ["ScriptObject.ApplyForce", "ScriptObject.ApplyImpulse", "ScriptObject.ApplyTorque", "ScriptObject.ApplyForceAtPoint"]),
        E("Physics", "Collision and trigger events", ["OnCollisionEnter", "OnCollisionStay", "OnCollisionExit", "Contact", "ScriptObject.OnTriggerEntered", "ScriptObject.OnTriggerExited"]),
        E("Physics", "Queries (raycasts, sphere casts, overlaps)", ["Physics.Raycast", "Physics.RaycastAll", "Physics.SphereCast", "Physics.OverlapBox", "Physics.OverlapSphere", "RaycastResult"],
            "At most 1,000 results per query."),
        E("Physics", "Collision groups and per-pair ignores", ["Physics.SetGroupsCollide", "Physics.GroupsCollide", "ScriptObject.CollisionGroup", "ScriptObject.IgnoreCollisionWith"]),
        E("Physics", "Joints (weld, hinge with motor and limits, ball socket)", ["Physics.CreateWeld", "Physics.CreateHinge", "Physics.CreateBallSocket", "Joint"]),
        E("Physics", "World gravity", ["Physics.Gravity"]),
        G("Physics", "Solver settings (time step, iterations)", LuaCoverageStatus.Internal, "Fixed by the engine for stable, identical physics in the editor and exported games."),

        // Rendering
        E("Rendering", "Graphics settings (quality, shadows, bloom, ambient occlusion, tone mapping)", ["Graphics", "Graphics.Quality", "Graphics.Shadows", "Graphics.Bloom"]),
        E("Rendering", "Atmosphere (sky, sun, fog, exposure)", ["Atmosphere", "Atmosphere.SunElevation", "Atmosphere.FogEnabled"]),
        E("Rendering", "Lights", ["ScriptObject.AddLight", "ScriptObject.Light", "Light"]),
        E("Rendering", "Reflection probes", ["ScriptObject.AddReflectionProbe", "ReflectionProbe"]),
        E("Rendering", "Render statistics", ["Graphics.Stats", "RenderStats"]),
        E("Rendering", "Debug drawing", ["DebugDraw", "DebugDraw.Line", "DebugDraw.Box"]),
        G("Rendering", "Custom shaders and render passes", LuaCoverageStatus.Unsuitable, "Shader code runs on the GPU driver outside the sandbox and differs per backend (OpenGL, Metal); materials and presets cover looks."),

        // Materials
        E("Materials", "Per-object materials (colour, PBR, textures, toon, outline, UVs)", ["ScriptObject.GetMaterial", "Material", "Material.Roughness", "Material.BaseColorTexture", "Material.ApplyPreset"]),
        E("Materials", "Shared materials", ["Materials", "Materials.Get", "ScriptObject.SetSharedMaterial", "ScriptObject.GetSharedMaterial"]),

        // Animation
        E("Animation", "Model animations (play, cross-fade, speed, time, loop, events)", ["ScriptObject.PlayAnimation", "ScriptObject.CrossFadeAnimation", "ScriptObject.SetAnimationSpeed", "ScriptObject.OnAnimationFinished", "ScriptObject.GetAnimations"]),
        P("Animation", "Bones", ["ScriptObject.GetBones", "ScriptObject.GetBoneTransform", "ScriptObject.HasBone"],
            "Bones can be read and objects attached to them (SetParent with a bone); writing bone poses (inverse kinematics) is not exposed."),
        E("Animation", "GUI tweens", ["Tween", "TweenHandle", "TweenInfo"]),

        // Audio
        E("Audio", "Sounds (WAV, OGG, MP3, FLAC): play, stop, pitch, pan, loops, fades", ["Audio.Play", "Audio.PlayAt", "Sound", "Audio.Preload", "Audio.StopAll"]),
        E("Audio", "Buses, volumes and effects", ["Audio.CreateBus", "Audio.SetBusVolume", "Audio.SetBusEffect", "Audio.SetBusMuted"]),
        E("Audio", "Sounds on objects (spatial)", ["ScriptObject.AddSound", "PartSound"]),
        G("Audio", "Microphone input", LuaCoverageStatus.SecuritySensitive, "Recording the player is a privacy matter; not offered."),

        // Effects and 2D in the world
        E("Effects", "Particles", ["Particles", "Particles.CreateEmitter", "ScriptObject.AddParticles", "ParticleEmitter"]),
        E("Effects", "Decals", ["Decals.Spawn", "ScriptObject.AddDecal", "ScriptObject.ClearDecals"]),
        E("Effects", "World-space sprites and text", ["ScriptObject.AddSprite", "Sprite", "Sprite.Text"]),
        E("Effects", "Drawing canvases on objects", ["ScriptObject.AddCanvas", "Canvas", "Canvas.DrawText"]),

        // GUI
        E("GUI", "Retained-mode GUI elements (10 types), properties, layout, styling", ["UI", "UI.Create", "GuiElement", "GuiRoot", "LayoutMode", "AutoSize"]),
        E("GUI", "GUI events (click, value, drag, scroll, selection, hover)", ["GuiElement.OnClick", "GuiElement.OnValueChanged", "GuiElement.OnDrag", "GuiElement.OnScroll", "GuiElement.OnSelected"]),
        E("GUI", "Keyboard and controller navigation", ["UI.SetNavigationEnabled", "UI.GetSelected", "UI.SetSelected"]),
        E("GUI", "Ready-made widgets (themes, dialogs, tabs, lists, toasts)", ["require"],
            "require(\"Wisko.UI\"), a built-in Lua module."),
        P("GUI", "Fonts", ["GuiElement.FontWeight", "GuiElement.FontSize", "FontWeight"],
            "Three built-in faces (Regular, SemiBold, Monospace); a project's own .ttf/.otf files cannot be used by the GUI yet."),

        // Assets
        P("Assets", "Project files by path (images, sounds, materials, textures)", ["Audio.GetSounds", "Audio.Preload", "Materials.Names", "GuiElement.Image", "Sprite.Texture", "Material.BaseColorTexture"],
            "Paths are checked to stay inside Assets. There is no general asset listing: an exported game set to Content: Referenced holds only the files the project names, so a listing would differ from the editor."),

        // Scenes and lifecycle
        E("Lifecycle", "Lifecycle functions", ["Start", "Update", "LateUpdate"]),
        E("Lifecycle", "Time, time scale and frame updates", ["Time", "Time.deltaTime", "Time.SetTimeScale", "Time.OnUpdate"]),
        E("Lifecycle", "Timers", ["Timer", "Timer.After", "Timer.Every", "TimerHandle"],
            "At most 10,000 per script."),
        E("Lifecycle", "Events between scripts", ["Events", "Events.On", "Events.Emit", "Connection"]),
        E("Lifecycle", "In-game day and night clock", ["GameTime", "GameTime.At", "GameTime.OnHourChanged"]),
        G("Scenes", "Loading other scenes", LuaCoverageStatus.Missing, "A project has one scene (project.json names it); several scenes need a project format change (owner approval)."),

        // Game and persistence
        E("Game", "The game itself (name, version, exported or not, quit, fullscreen)", ["Game", "Game.Quit", "Game.Fullscreen", "Game.IsExported"]),
        G("Game", "Display resolution and vsync", LuaCoverageStatus.Missing, "The exported game's display settings file holds them; scripts can switch fullscreen only."),
        E("Game", "Saves, kept per project (and per player in exported games)", ["GameSave", "GameSave.Save", "GameSave.Load", "GameSave.List"],
            "Slot names cannot hold paths; 16 MB a save, 1,000 slots."),

        // AI
        E("AI", "Navigation (walkable grid, paths, agents)", ["Navigation", "Navigation.FindPath", "Navigation.CreateAgent", "NavAgent"]),
        E("AI", "Perception (sight, noise, sensors)", ["Perception", "Perception.CanSee", "Perception.CreateSensor", "Sensor"]),

        // Chat
        E("Chat", "Text chat (channels, history, filters, rate limits)", ["Chat", "ChatChannel", "ChatMessage", "ChatSender"],
            "The transport is local or simulated; see the networking row."),

        // Standard library
        E("Lua", "Standard library (restricted)", ["string", "table", "utf8", "coroutine", "math", "os", "debug", "package"],
            "os has only clock, date, difftime and time; debug only traceback; no io, loadfile, dofile, string.dump or binary chunks."),
        E("Lua", "Modules", ["require", "package"], "Only project scripts (Assets) and built-in modules; at most 16 MB a file."),

        // Withheld
        G("System", "Files and folders", LuaCoverageStatus.SecuritySensitive, "No io library: scripts reach project files only through the engine (paths checked) and keep data with GameSave."),
        G("System", "Other projects and the player's files", LuaCoverageStatus.SecuritySensitive, "Every path is resolved inside the running project; saves are per project."),
        G("System", "Processes, environment variables, exiting the editor", LuaCoverageStatus.SecuritySensitive, "os.execute, os.getenv, os.exit, os.remove, os.rename and io.popen are removed; Game.Quit closes an exported game, and in the editor only leaves Play."),
        G("System", "Native libraries", LuaCoverageStatus.SecuritySensitive, "package.loadlib and C module searchers are removed (package.cpath is empty)."),
        G("System", "Networking", LuaCoverageStatus.SecuritySensitive, "No sockets or HTTP: a project could send the player's data anywhere. Chat's transport is the engine's."),
        G("System", "Clipboard", LuaCoverageStatus.SecuritySensitive, "Not offered to games (a game could read what the player copied elsewhere); GUI TextBoxes paste as the player asks."),
        G("Engine", "Editor internals (selection, undo, tools, project management, export)", LuaCoverageStatus.EditorOnly, "Games run the same in the editor and exported; nothing in the API depends on the editor."),
        G("Engine", "Reflection, raw memory, native pointers, engine objects", LuaCoverageStatus.Unsuitable, "Scripts see only values and handles the API defines; handles are checked on every use (destroyed things fail cleanly)."),
        G("Engine", "The garbage collector's controls", LuaCoverageStatus.Internal, "collectgarbage(\"count\") reads the heap; stop, step and the modes are refused because the collector is shared by every script."),
    ];

    /// <summary>WISKO-LUA-API-COVERAGE-MATRIX.md: the entries grouped by area, with the counts per status.</summary>
    public static string Markdown()
    {
        var text = new StringBuilder();
        text.Append("# Wisko Lua API coverage matrix\n\n");
        text.Append("Generated from `Engine/Scripting/Api/LuaApiCoverage.cs` by `Wisko.Tests --generate-lua-api-docs docs`; a check fails when this ");
        text.Append("file is out of date, when a Lua name below does not exist, when an engine global is missing from the matrix, or when a ");
        text.Append("gap has no reason. The [reference](WISKO-LUA-API-REFERENCE.md) documents every name.\n\n");
        text.Append("| Status | Meaning | Count |\n|---|---|---|\n");
        foreach (var status in Enum.GetValues<LuaCoverageStatus>())
        {
            text.Append("| ").Append(Label(status)).Append(" | ").Append(Meaning(status)).Append(" | ")
                .Append(Entries.Count(entry => entry.Status == status)).Append(" |\n");
        }

        foreach (var area in Entries.Select(entry => entry.Area).Distinct())
        {
            text.Append("\n## ").Append(area).Append("\n\n| Capability | Status | Lua | Notes |\n|---|---|---|---|\n");
            foreach (var entry in Entries.Where(entry => entry.Area == area))
            {
                text.Append("| ").Append(Cell(entry.Capability)).Append(" | ").Append(Label(entry.Status)).Append(" | ")
                    .Append(entry.Lua.Length == 0 ? "—" : string.Join(", ", entry.Lua.Select(name => "`" + name + "`"))).Append(" | ")
                    .Append(entry.Notes.Length == 0 ? "" : Cell(entry.Notes)).Append(" |\n");
            }
        }

        return text.ToString();
    }

    public static string Label(LuaCoverageStatus status) => status switch
    {
        LuaCoverageStatus.EditorOnly => "editor-only",
        LuaCoverageStatus.SecuritySensitive => "security-sensitive",
        _ => status.ToString().ToLowerInvariant()
    };

    private static string Meaning(LuaCoverageStatus status) => status switch
    {
        LuaCoverageStatus.Exposed => "Scripts can use it, through the names listed.",
        LuaCoverageStatus.Partial => "Scripts can use part of it; the notes say what is missing.",
        LuaCoverageStatus.Missing => "Gameplay could use it, but scripts cannot yet; the notes say why.",
        LuaCoverageStatus.EditorOnly => "For making games in the editor, not for games.",
        LuaCoverageStatus.Internal => "An engine detail; scripts get its effects.",
        LuaCoverageStatus.SecuritySensitive => "Withheld on purpose: it would let a project reach beyond itself.",
        _ => "Not suited to a script API (native code, raw memory, reflection)."
    };

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal);
}
