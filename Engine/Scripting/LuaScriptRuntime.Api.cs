using KeraLua;
using Wisko.Engine.Gui;
using Wisko.Engine.Scripting.Api;
using LuaState = KeraLua.Lua;

namespace Wisko.Engine.Scripting;

/// <summary>
/// The generated Lua API (Scripting/Api) inside one runtime: its binder (hostApi), its context
/// (what bound code may reach: the running script, the Play GUI, per-runtime systems, ownership), and the frame hooks that
/// step the systems and run the callbacks they queued.
/// </summary>
public sealed partial class LuaScriptRuntime
{
    private LuaApiContext _apiContext = null!;
    private LuaApiBinder _api = null!;
    private LuaFunction _hostApi = null!;
    private ScriptInputState? _apiInput;

    /// <summary>The binder (diagnostics and tests).</summary>
    internal LuaApiBinder Api => _api;

    /// <summary>The context bound code sees (tests and engine systems that fire API events).</summary>
    internal LuaApiContext ApiContext => _apiContext;

    internal GuiRuntime? GuiForApi => _options.Gui;

    /// <summary>The frame's input as last published (null before the first frame).</summary>
    internal ScriptInputState? InputForApi => _apiInput;

    internal IScriptCameraHost? CameraForApi => _options.Camera;

    internal LuaScriptInstance? RunningForApi => _executing ? _running : null;

    internal GuiElement? ResolveGuiElementForApi(long id) => _gui.Resolve(id);

    internal IScriptObject? ResolveObjectForApi(long id)
    {
        var target = id > 0 && id <= _objects.Count ? _objects[(int)id - 1] : null;
        return target is { Exists: true } ? target : null;
    }

    internal void UnrefForApi(int reference) => Unref(reference);

    /// <summary>A warning in the running script's log (the API's "this answers false" notes).</summary>
    internal void WarnForApi(string text)
    {
        var name = (_executing ? _running : null)?.Name ?? "Lua";
        Emit(new ScriptLogMessage(ScriptLogKind.Warning, name, text));
    }

    private void CreateApi()
    {
        _apiContext = new LuaApiContext(this);
        _api = new LuaApiBinder(_options.ApiModel ?? LuaApiModel.Current, _apiContext);
        _hostApi = Guarded(HostApi);
    }

    // Pushes the API chunk's arguments for the prelude: hostApi, the chunk, its spec and the FAIL marker.
    private void PushApiPreludeArguments()
    {
        _main.PushCFunction(_hostApi);
        if (_main.LoadBuffer(LuaSandbox.ApiPrelude, "=wisko.api", "t") != LuaStatus.OK)
        {
            throw new InvalidOperationException($"Lua API setup failed to compile: {_main.ToString(-1, false)}");
        }

        _api.PushSpec(_main);
        _main.PushLightUserData(LuaApiBinder.FailMarker);
    }

    private int HostApi(IntPtr state)
    {
        var lua = ThreadOf(state);
        return lua is null ? 0 : _api.Dispatch(lua);
    }

    /// <summary>
    /// One frame of the API systems (tweens and the like), before the frame's script callbacks: game seconds (scaled)
    /// and real seconds.
    /// </summary>
    internal void UpdateApiSystems(double deltaTime, double unscaledDeltaTime)
    {
        if (!_disposed && !_executing)
        {
            _apiContext.UpdateSystems(deltaTime, unscaledDeltaTime);
        }
    }

    /// <summary>Runs the API callbacks queued so far (each as its script), then lets go of handles nothing refers to.</summary>
    internal void RunApiCallbacks()
    {
        if (_disposed || _executing)
        {
            return;
        }

        _apiContext.RunQueued();
        _api.SweepHandles(_main);
    }

    // A queued API callback: f(arguments...) through the script's deliverEvent, so GUI elements and scene objects arrive
    // as that script's own wrappers. A failure stops the script like any failing callback.
    internal void RunApiCallback(LuaCallback callback, object?[] arguments)
    {
        var owner = callback.Owner;
        if (_executing || !IsLive(owner) || owner.DeliverEventReference == LuaScriptInstance.NoReference)
        {
            return;
        }

        if (!_runner.CheckStack(arguments.Length * 3 + 8))
        {
            return;
        }

        _runner.RawGetInteger(LuaRegistry.Index, owner.DeliverEventReference);
        _runner.RawGetInteger(LuaRegistry.Index, callback.Reference);
        var tags = new char[arguments.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            tags[i] = arguments[i] switch
            {
                GuiElement { Document: not null } => 'g',
                IScriptObject target when IdOfObject(target) != 0 => 'o',
                _ => 'v'
            };
        }

        _runner.PushString(new string(tags));
        var count = 3;
        for (var i = 0; i < arguments.Length; i++)
        {
            switch (tags[i])
            {
                case 'g':
                    var element = (GuiElement)arguments[i]!;
                    _runner.PushInteger(element.Id);
                    _runner.PushString(element.Type.ToString());
                    _runner.PushString(element.Name);
                    count += 3;
                    break;
                case 'o':
                    _runner.PushInteger(IdOfObject((IScriptObject)arguments[i]!));
                    count++;
                    break;
                default:
                    PushApiValue(_runner, arguments[i]);
                    count++;
                    break;
            }
        }

        Finish(owner, ScriptPhase.ApiCallback, count - 1);
    }

    // A callback argument: what the binder converts as a result (numbers, strings, vectors, colours...), nil for the rest.
    private void PushApiValue(LuaState lua, object? value)
    {
        switch (value)
        {
            case LuaVector2 or Math.Vector3 or LuaVector4 or LuaQuaternion or LuaColor or GuiColor or GuiDim2:
                var call = new LuaApiCall(_api);
                call.Begin(lua);
                switch (value)
                {
                    case LuaVector2 v2:
                        call.Push(v2);
                        break;
                    case Math.Vector3 v3:
                        call.Push(v3);
                        break;
                    case LuaVector4 v4:
                        call.Push(v4);
                        break;
                    case LuaQuaternion q:
                        call.Push(q);
                        break;
                    case LuaColor c:
                        call.Push(c);
                        break;
                    case GuiColor g:
                        call.Push(g);
                        break;
                    case GuiDim2 d:
                        call.Push(d);
                        break;
                }

                break;
            case Enum e:
                lua.PushString(e.ToString());
                break;
            case int i:
                lua.PushInteger(i);
                break;
            case float f:
                lua.PushNumber(f);
                break;
            default:
                PushValue(lua, value);
                break;
        }
    }

    /// <summary>A GUI element event (a Slider moved, a drag, the wheel...): the connected functions run at the frame's next safe point.</summary>
    internal void DeliverGuiElementEvent(Gui.GuiElementEvent e) => _apiContext?.ExistingSystem<Api.Modules.GuiEventHub>()?.Deliver(e);
}
