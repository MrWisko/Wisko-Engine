namespace Wisko.Engine.Scripting;

/// <summary>
/// The allow-list that defines what a Wisko script can see. The language is standard Lua (the runtime's Lua 5.4):
/// Wisko adds engine values and decides which host capabilities a script gets, it never changes the language. Scripts
/// never run with the host's global table: every script gets its own fresh environment built here, so nothing outside
/// this list exists for it.
/// <list type="bullet">
/// <item>Base: assert, error, ipairs, next, pairs, pcall, select, tonumber, tostring, type, xpcall, rawequal, rawget,
/// rawlen, rawset, getmetatable, setmetatable (refuses __gc/__close), print and warn (Wisko's Output), load (text chunks
/// only, in this script's environment unless given another), require (see below), collectgarbage ("count",
/// "isrunning", "collect", "step"), _G (the script's own environment), _VERSION.</item>
/// <item>Libraries, as per-script copies so one script cannot change another's: math (math.random draws from the Lua
/// state's one generator, so math.randomseed reseeds it for every script of the Play session), string (without dump:
/// binary chunks are never loaded), table, utf8, coroutine (the script's code runs as Lua's main thread would: yielding
/// outside a coroutine is an error), os (clock, date, difftime, time only), debug (traceback only). String methods
/// (<c>s:upper()</c>) come from the running script's own string library, as in standard Lua.</item>
/// <item>package / require: pure-Lua modules from the project's Assets/Scripts folder (package.path "./?.lua;./?/init.lua",
/// "." being that folder; package.loaded, preload, searchers, searchpath, config; cpath is empty and there is no loadlib:
/// no native modules). Each script has its own package.loaded, so a module runs once per script that requires it, in
/// that script's environment: scripts never share module state. A circular require is an error instead of a stack
/// overflow.</item>
/// <item>Engine API: Time (read-only deltaTime, elapsedTime, frameCount, fixedDeltaTime); Input (read-only:
/// IsKeyDown/IsKeyPressed/IsKeyReleased, IsMouseButtonDown/IsMouseButtonPressed/IsMouseButtonReleased by engine
/// key/button name, GetAxis, GetMousePosition, and mouseX, mouseY, mouseDeltaX, mouseDeltaY, scrollDelta; SetMouseLocked /
/// MouseLocked for mouse look); Shared (one plain table every script of the session sees); Scene (Find, FindAll,
/// FindById, GetAll, FindByType / FindAllByType, FindByTag / FindAllByTag, Count / CountByType / CountByTag: the running
/// scene's objects; Create: a new Part, positional or with an options table); UI (Find, FindAll, FindPath, FindById,
/// Root, Create, GetCanvasRect: the Play session's GUI copy); Timer (After, Every: callbacks in game time with extra
/// arguments, with handles: Active, Remaining, Paused, Cancel, Pause, Resume, Restart); Physics (Raycast, RaycastAll,
/// SphereCast, OverlapSphere, OverlapBox: each with an optional filter; Gravity, writable); Events (On, Emit: queued
/// messages between scripts, tables copied); Camera (the Play view: Position, Rotation, Forward, FieldOfView, LookAt,
/// WorldToScreen, ScreenPointToRay); Atmosphere (the session's
/// sky, sun, fog and image settings); Vector3 (vector values and math); and, for a script attached to a scene object,
/// self (the same kind of object wrapper Scene returns: Name, Id, Type, Exists, Color, Visible, Transform.Position /
/// Rotation / Scale with x, y, z, physics settings (Anchored and IsTrigger writable), IsSleeping, LinearVelocity /
/// AngularVelocity, ApplyImpulse / ApplyForce / ApplyTorque / ApplyImpulseAtPoint / ApplyAngularImpulse, Wake, tags,
/// attributes, GetBounds, Clone, AttachScript, Destroy, RotationLocked, IsGrounded, SetParent / Parent / GetChildren
/// (Play-only attachment), GetScript (another script's exports), OnDestroyed). Collision and trigger functions get the
/// contact as a second argument; LateUpdate(dt) runs after physics each frame.</item>
/// </list>
/// Objects and GUI elements are plain Lua tables with locked metatables, never .NET objects: there is no member, method
/// or type behind them for a script to reflect on. Each script gets its own wrappers (one per object or element); a
/// wrapper holds only an Id, and every read, write and method goes to the host (hostScene / hostGui), which looks the
/// Id up again, so every script sees the same live state.
/// Deliberately absent (host capabilities, not language): dofile, loadfile, io, the rest of os and debug, string.dump,
/// native modules (package.loadlib, cpath), collectgarbage's options that change the shared collector, and NLua's CLR
/// bridge (luanet, import, CLRPackage).
/// </summary>
internal static partial class LuaSandbox
{
    /// <summary>
    /// The sandbox prelude (Scripting/Lua/sandbox.lua, embedded): the trusted setup chunk, run once per runtime in the
    /// host state with the full global table. Arguments: the host
    /// log function, the print length cap, the engine's key and mouse button names (arrays), the host GUI, Scene,
    /// Timer, Physics, module and collector functions (see LuaScriptRuntime.HostGui / HostScene / HostTimer /
    /// HostPhysics / HostModule / HostGc) and the runner thread scripts run on. Returns newEnvironment(scriptName,
    /// selfId) (which returns the environment, its deliver(f, id): calls f with this script's wrapper of object id, or
    /// nil, and its string library), the host-written Time values, the host-written Input values, the strings'
    /// metatable (whose __index the host points at the running script's string library) and stopThread(thread).
    /// </summary>
    public static byte[] Prelude => PreludeSource.Value;

    private static readonly Lazy<byte[]> PreludeSource = new(() => ReadResource("Engine.Lua.sandbox.lua")
        ?? throw new InvalidOperationException("the engine's sandbox prelude (Engine.Lua.sandbox.lua) is missing"));
}
