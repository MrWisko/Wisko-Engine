using KeraLua;
using Wisko.Engine.Gui;
using LuaState = KeraLua.Lua;

namespace Wisko.Engine.Scripting.Api;

/// <summary>Something the API made for a script (a tween, an input action): released when that script stops.</summary>
public interface ILuaApiResource
{
    void Release();
}

/// <summary>
/// Per-runtime state behind a module (e.g. the running tweens): made on first use through
/// <see cref="LuaApiContext.System{T}"/>, stepped once per frame, disposed with the runtime (the Play session).
/// </summary>
public interface ILuaApiSystem : IDisposable
{
    void Attach(LuaApiContext context);

    /// <summary>One frame: game seconds (scaled by Time.SetTimeScale) and real seconds.</summary>
    void Update(double deltaTime, double unscaledDeltaTime);
}

/// <summary>A connection from an event to a script's function (what <c>Connection</c> is in Lua).</summary>
public sealed class LuaConnection
{
    private readonly Action<LuaConnection>? _removed;
    private bool _disconnected;

    internal LuaConnection(long id, LuaCallback callback, Action<LuaConnection>? removed)
    {
        Id = id;
        Callback = callback;
        _removed = removed;
    }

    public long Id { get; }

    public LuaCallback Callback { get; }

    /// <summary>False once disconnected, or once its script stopped.</summary>
    public bool Connected => !_disconnected && Callback.Alive;

    public void Disconnect()
    {
        if (_disconnected)
        {
            return;
        }

        _disconnected = true;
        Callback.Release();
        _removed?.Invoke(this);
    }
}

/// <summary>An event scripts connect to (e.g. a tween's OnCompleted): its connections, and Fire to call them all.</summary>
public sealed class LuaEventSource
{
    private readonly List<LuaConnection> _connections = [];

    public int Count => _connections.Count;

    public LuaConnection Connect(LuaApiContext context, LuaCallback callback)
    {
        var connection = context.CreateConnection(callback, removed => _connections.Remove(removed));
        _connections.Add(connection);
        return connection;
    }

    /// <summary>Queues every connected function with these arguments (they run at the next safe point of the frame).</summary>
    public void Fire(LuaApiContext context, params object?[] arguments)
    {
        if (_connections.Count == 0)
        {
            return;
        }

        foreach (var connection in _connections.ToArray())
        {
            if (connection.Connected)
            {
                context.Queue(connection.Callback, arguments);
            }
            else
            {
                _connections.Remove(connection);
            }
        }
    }

    public void DisconnectAll()
    {
        foreach (var connection in _connections.ToArray())
        {
            connection.Disconnect();
        }

        _connections.Clear();
    }
}

/// <summary>
/// What bound API code can reach of the runtime that called it: the running script, the Play session's GUI, time,
/// per-runtime systems, and the ownership rules (what a script makes or connects is let go when it stops). One per
/// runtime; never shared between Play sessions.
/// </summary>
public sealed class LuaApiContext
{
    /// <summary>Most functions one script may hand to the API at once (connections, tween callbacks...).</summary>
    public const int MaxCallbacksPerScript = 10_000;

    /// <summary>Most API resources (tweens, actions...) one script may own at once.</summary>
    public const int MaxResourcesPerScript = 10_000;

    /// <summary>Most callbacks waiting to run; past it new ones are dropped (and reported once).</summary>
    public const int MaxQueuedCallbacks = 100_000;

    private readonly LuaScriptRuntime _runtime;
    private readonly Dictionary<Type, ILuaApiSystem> _systems = [];
    private readonly List<ILuaApiSystem> _systemList = [];
    private readonly Dictionary<LuaScriptInstance, List<LuaCallback>> _callbacks = [];
    private readonly Dictionary<LuaScriptInstance, List<ILuaApiResource>> _resources = [];
    private readonly Dictionary<long, LuaConnection> _connections = [];
    private List<(LuaCallback Callback, object?[] Arguments)> _queue = [];
    private List<(LuaCallback Callback, object?[] Arguments)> _running = [];
    private long _nextConnection;
    private bool _queueOverflowReported;
    private bool _disposed;

    internal LuaApiContext(LuaScriptRuntime runtime)
    {
        _runtime = runtime;
    }

    internal LuaScriptRuntime Runtime => _runtime;

    /// <summary>The Play session's GUI (null when the runtime has none, e.g. some tests).</summary>
    public GuiRuntime? Gui => _runtime.GuiForApi;

    /// <summary>Game time: seconds since Play started (Time.elapsedTime).</summary>
    public double ElapsedTime => _runtime.ElapsedTime;

    /// <summary>This frame's keyboard, mouse, text and controllers (null before the first frame: nothing pressed).</summary>
    public ScriptInputState? Input => _runtime.InputForApi;

    /// <summary>The Play view (camera, cursor), or null without one (headless runs).</summary>
    public IScriptCameraHost? Camera => _runtime.CameraForApi;

    /// <summary>The script whose code is running now (null outside script code).</summary>
    public string? ScriptName => _runtime.RunningForApi?.Name;

    internal LuaScriptInstance? Running => _runtime.RunningForApi;

    /// <summary>Callbacks waiting to run (diagnostics).</summary>
    public int QueuedCallbacks => _queue.Count;

    /// <summary>Connections made through the API and still connected (diagnostics).</summary>
    public int ConnectionCount => _connections.Count;

    /// <summary>
    /// A warning in the running script's log, once per script and text (at most 32 per script): for answers that are
    /// not errors but probably mistakes (an action nobody bound).
    /// </summary>
    public void WarnOnce(string text)
    {
        var running = Running;
        var key = (running?.Name ?? string.Empty) + "\0" + text;
        if (_warned.Contains(key) || _warned.Count >= 4096)
        {
            return;
        }

        var perScript = 0;
        foreach (var warned in _warned)
        {
            if (warned.StartsWith((running?.Name ?? string.Empty) + "\0", StringComparison.Ordinal))
            {
                perScript++;
            }
        }

        if (perScript >= 32)
        {
            return;
        }

        _warned.Add(key);
        _runtime.WarnForApi(text);
    }

    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);

    /// <summary>The runtime's one instance of a system, made (and attached) on first use.</summary>
    public T System<T>()
        where T : class, ILuaApiSystem, new()
    {
        if (_systems.TryGetValue(typeof(T), out var existing))
        {
            return (T)existing;
        }

        ObjectDisposedException.ThrowIf(_disposed, this);
        var system = new T();
        _systems.Add(typeof(T), system);
        _systemList.Add(system);
        system.Attach(this);
        return system;
    }

    /// <summary>The system if it was made already (null otherwise; nothing is made).</summary>
    public T? ExistingSystem<T>()
        where T : class, ILuaApiSystem => _systems.TryGetValue(typeof(T), out var system) ? (T)system : null;

    /// <summary>The running script owns this: <see cref="ILuaApiResource.Release"/> runs when the script stops.</summary>
    public void Own(ILuaApiResource resource)
    {
        if (Running is not { } owner)
        {
            return;
        }

        if (!_resources.TryGetValue(owner, out var list))
        {
            _resources[owner] = list = [];
        }

        if (list.Count >= MaxResourcesPerScript)
        {
            list.RemoveAll(IsFinished);
            if (list.Count >= MaxResourcesPerScript)
            {
                throw new LuaApiException($"this script already owns {MaxResourcesPerScript:N0} API objects (tweens, actions...): let go of the ones it no longer needs");
            }
        }

        list.Add(resource);
    }

    /// <summary>The script no longer needs to own it (it finished on its own).</summary>
    public void Disown(ILuaApiResource resource)
    {
        foreach (var list in _resources.Values)
        {
            if (list.Remove(resource))
            {
                return;
            }
        }
    }

    private static bool IsFinished(ILuaApiResource resource) => resource is ILuaApiFinishable { Finished: true };

    /// <summary>A connection for an event (see <see cref="LuaEventSource"/>).</summary>
    public LuaConnection CreateConnection(LuaCallback callback, Action<LuaConnection>? removed = null)
    {
        var connection = new LuaConnection(++_nextConnection, callback, removed + (c => _connections.Remove(c.Id)));
        _connections.Add(connection.Id, connection);
        return connection;
    }

    internal LuaConnection? FindConnection(long id) => _connections.GetValueOrDefault(id);

    /// <summary>Runs the function at the frame's next safe point (never inside another script's code), as its script.</summary>
    public void Queue(LuaCallback callback, params object?[] arguments)
    {
        if (!callback.Alive)
        {
            return;
        }

        if (_queue.Count >= MaxQueuedCallbacks)
        {
            if (!_queueOverflowReported)
            {
                _queueOverflowReported = true;
                Console.WriteLine($"[Lua] More than {MaxQueuedCallbacks:N0} API callbacks waited in one frame; later ones were dropped");
            }

            return;
        }

        _queue.Add((callback, arguments));
    }

    internal GuiElement? ResolveElement(long id) => _runtime.ResolveGuiElementForApi(id);

    internal IScriptObject? ResolveObject(long id) => _runtime.ResolveObjectForApi(id);

    internal int IdOfObject(IScriptObject target) => _runtime.IdOfObject(target);

    // Keeps the function at the index (registry reference) for the running script.
    internal LuaCallback? Keep(LuaState lua, int index)
    {
        if (Running is not { } owner || _disposed)
        {
            return null;
        }

        if (!_callbacks.TryGetValue(owner, out var list))
        {
            _callbacks[owner] = list = [];
        }

        if (list.Count >= MaxCallbacksPerScript)
        {
            list.RemoveAll(callback => !callback.Alive);
            if (list.Count >= MaxCallbacksPerScript)
            {
                throw new LuaApiException($"this script already gave the API {MaxCallbacksPerScript:N0} functions: disconnect the ones it no longer needs");
            }
        }

        lua.PushCopy(index);
        var callback = new LuaCallback(this, owner, lua.Ref(LuaRegistry.Index));
        list.Add(callback);
        return callback;
    }

    internal bool IsUsable(LuaScriptInstance owner) =>
        !_disposed && !owner.Destroyed && owner.State is ScriptInstanceState.Loaded or ScriptInstanceState.Started;

    internal void Unref(int reference)
    {
        if (!_disposed)
        {
            _runtime.UnrefForApi(reference);
        }
    }

    // A script stopped (faulted, destroyed, released): its functions and resources go.
    internal void ReleaseOwned(LuaScriptInstance instance)
    {
        if (_callbacks.Remove(instance, out var callbacks))
        {
            foreach (var callback in callbacks)
            {
                callback.Release();
            }
        }

        if (_resources.Remove(instance, out var resources))
        {
            foreach (var resource in resources)
            {
                try
                {
                    resource.Release();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[Lua] Releasing {resource.GetType().Name} of {instance.Name} failed: {ex.Message}");
                }
            }
        }
    }

    // One frame of the systems (tweens...), outside any script code.
    internal void UpdateSystems(double deltaTime, double unscaledDeltaTime)
    {
        for (var i = 0; i < _systemList.Count; i++)
        {
            try
            {
                _systemList[i].Update(deltaTime, unscaledDeltaTime);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Lua] {_systemList[i].GetType().Name} failed this frame: {ex.Message}");
            }
        }
    }

    // Runs what was queued (what those callbacks queue runs at the next call, not in this one: no endless chains).
    internal void RunQueued()
    {
        if (_queue.Count == 0)
        {
            return;
        }

        (_queue, _running) = (_running, _queue);
        _queueOverflowReported = false;
        try
        {
            foreach (var (callback, arguments) in _running)
            {
                if (callback.Alive)
                {
                    _runtime.RunApiCallback(callback, arguments);
                }
            }
        }
        finally
        {
            _running.Clear();
        }
    }

    internal void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        foreach (var system in _systemList)
        {
            try
            {
                system.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Lua] Disposing {system.GetType().Name} failed: {ex.Message}");
            }
        }

        _disposed = true;
        _systems.Clear();
        _systemList.Clear();
        _callbacks.Clear();
        _resources.Clear();
        _connections.Clear();
        _queue.Clear();
    }
}

/// <summary>A resource that can end on its own (a completed tween): finished ones are dropped when a script's list is full.</summary>
public interface ILuaApiFinishable
{
    bool Finished { get; }
}
