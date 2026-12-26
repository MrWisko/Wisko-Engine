using Wisko.Engine.Gui;

namespace Wisko.Engine.Scripting.Api.Modules;

/// <summary>
/// UI additions: the element types, keyboard / controller navigation, and what the pointer
/// is on. The original UI functions (Create, Find, Root, MeasureText...) are unchanged.
/// </summary>
[LuaModule("UI", Extends = true, Summary = "The game GUI: elements, navigation and the pointer.")]
public static class UiModule
{
    [LuaFunction("The element types UI.Create makes, in order.")]
    public static IReadOnlyList<string> GetTypes() => GuiElementFactory.Names;

    [LuaFunction("Turns keyboard and controller navigation on or off: Tab / Shift+Tab, the arrow keys and the D-pad move between controls, Enter, Space or A presses, B steps back; Left / Right change a selected Slider. Off by default; while it is on, the keys it uses do not reach scripts that frame.")]
    [LuaExample("UI.SetNavigationEnabled(true)\nUI.SetSelected(UI.Find(\"PlayButton\"))")]
    public static void SetNavigationEnabled(LuaApiContext context, bool enabled) => Runtime(context).NavigationEnabled = enabled;

    [LuaFunction("Whether keyboard and controller navigation is on.")]
    public static bool GetNavigationEnabled(LuaApiContext context) => Runtime(context).NavigationEnabled;

    [LuaFunction("The element navigation is on (nil when none).")]
    public static GuiElement? GetSelected(LuaApiContext context) =>
        Runtime(context) is { NavigationFocusId: { } id } runtime ? runtime.Document.Find(id) : null;

    [LuaFunction("Moves navigation to an element (nil: none). False when it cannot be selected (hidden, disabled, not a control and not Selectable, outside the open Modal).", Returns = "true when selected")]
    public static bool SetSelected(LuaApiContext context, GuiElement? element = null) => Runtime(context).SelectElement(element?.Id);

    [LuaFunction("Whether the pointer is on the GUI this frame (over an element that takes it, holding one, or anywhere while a Modal shows): the game's mouse buttons and wheel are blocked then.")]
    public static bool IsPointerOverGui(LuaApiContext context) => Runtime(context).PointerBlocked;

    [LuaFunction("The topmost element that takes the pointer under it (nil when none).")]
    public static GuiElement? GetHovered(LuaApiContext context) =>
        Runtime(context) is { PointerElementId: { } id } runtime ? runtime.Document.Find(id) : null;

    internal static GuiRuntime Runtime(LuaApiContext context) =>
        context.Gui is { IsDisposed: false } gui ? gui : throw new LuaApiException("the game GUI is not available here (no Play GUI)");
}

/// <summary>Events and read-outs every element has.</summary>
[LuaExtends("GuiElement")]
public static class GuiElementEvents
{
    [LuaEvent(Callback = "function(value, option)")]
    [LuaFunction("Runs when the player changes the element: a Slider's Value (value: the number), a Toggle's Checked (value: true or false) or a Dropdown's choice (value: SelectedIndex, option: its text). Script changes do not fire it.")]
    [LuaExample("volume:OnValueChanged(function(value)\n  Audio.SetMasterVolume(value)\nend)")]
    public static LuaConnection OnValueChanged(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.ValueChanged, callback);

    [LuaEvent(Callback = "function(x, y)")]
    [LuaFunction("Runs when a Draggable element starts following the pointer (x, y: the pointer in GUI pixels).")]
    public static LuaConnection OnDragStart(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.DragStart, callback);

    [LuaEvent(Callback = "function(x, y, dx, dy)")]
    [LuaFunction("Runs while a Draggable element moves (dx, dy: how far since the last time).")]
    public static LuaConnection OnDrag(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.Drag, callback);

    [LuaEvent(Callback = "function(x, y)")]
    [LuaFunction("Runs when a drag ends (the button was released or the element was let go).")]
    public static LuaConnection OnDragEnd(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.DragEnd, callback);

    [LuaEvent(Callback = "function(delta)")]
    [LuaFunction("Runs when the wheel turns over the element (delta: notches, up positive). The element must take the pointer (a control, or Active).")]
    public static LuaConnection OnScroll(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.Scroll, callback);

    [LuaEvent(Callback = "function()")]
    [LuaFunction("Runs when keyboard / controller navigation moves to the element.")]
    public static LuaConnection OnSelected(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.SelectionGained, callback);

    [LuaEvent(Callback = "function()")]
    [LuaFunction("Runs when keyboard / controller navigation leaves the element.")]
    public static LuaConnection OnDeselected(GuiElement element, LuaApiContext context, LuaCallback callback) =>
        context.System<GuiEventHub>().Connect(element, GuiElementEventKind.SelectionLost, callback);

    [LuaFunction("Where the element is on screen now: its top-left in GUI pixels, as last laid out (0, 0 when it was not laid out yet).")]
    public static LuaVector2 GetAbsolutePosition(GuiElement element, LuaApiContext context) =>
        context.Gui is { } gui && gui.Layout.TryGet(element.Id, out var entry) ? new LuaVector2(entry.Rect.X, entry.Rect.Y) : default;

    [LuaFunction("The element's size on screen now in GUI pixels, as last laid out.")]
    public static LuaVector2 GetAbsoluteSize(GuiElement element, LuaApiContext context) =>
        context.Gui is { } gui && gui.Layout.TryGet(element.Id, out var entry) ? new LuaVector2(entry.Rect.Width, entry.Rect.Height) : default;

    [LuaFunction("Whether the pointer is over this element now (it is the topmost element taking the pointer there).")]
    public static bool IsHovered(GuiElement element, LuaApiContext context) => context.Gui?.PointerElementId == element.Id;

    // Position, Size and AnchorPoint as properties (GetPosition / SetPosition and the others stay, unchanged): the same
    // values UI.Create's options and tween goals already take, so element.Position = Dim2.new(...) works as expected.
    [LuaGetter("Position", Summary = "Where the element's AnchorPoint sits in its parent: Dim2 (xScale, xOffset, yScale, yOffset). The same as GetPosition / SetPosition.", Category = "Size", Tweenable = true)]
    public static GuiDim2 GetPositionValue(GuiElement element) => element.Position;

    [LuaSetter("Position")]
    public static void SetPositionValue(GuiElement element, GuiDim2 value) => element.Position = value;

    [LuaGetter("Size", Summary = "Width and height: Dim2 (xScale, xOffset, yScale, yOffset) of the parent. The same as GetSize / SetSize.", Category = "Size", Tweenable = true)]
    public static GuiDim2 GetSizeValue(GuiElement element) => element.Size;

    [LuaSetter("Size")]
    public static void SetSizeValue(GuiElement element, GuiDim2 value) => element.Size = value;

    [LuaGetter("AnchorPoint", Summary = "Which point of the element sits at Position: Vector2, 0 to 1 on each axis ((0.5, 0.5): its centre). The same as GetAnchor / SetAnchor.", Category = "Size", Min = 0, Max = 1)]
    public static LuaVector2 GetAnchorPointValue(GuiElement element) => new(element.AnchorPoint.X, element.AnchorPoint.Y);

    [LuaSetter("AnchorPoint")]
    public static void SetAnchorPointValue(GuiElement element, LuaVector2 value) => element.AnchorPoint = new GuiPoint((float)value.X, (float)value.Y);
}

/// <summary>The Play session's element event connections, and the GUI's events delivered to them.</summary>
public sealed class GuiEventHub : ILuaApiSystem
{
    /// <summary>Most event connections on one element.</summary>
    public const int MaxConnectionsPerElement = 256;

    private readonly Dictionary<(int Id, GuiElementEventKind Kind), LuaEventSource> _sources = [];
    private LuaApiContext _context = null!;
    private int _frames;

    public void Attach(LuaApiContext context) => _context = context;

    public int Count => _sources.Values.Sum(source => source.Count);

    public LuaConnection Connect(GuiElement element, GuiElementEventKind kind, LuaCallback callback)
    {
        if (!_sources.TryGetValue((element.Id, kind), out var source))
        {
            _sources[(element.Id, kind)] = source = new LuaEventSource();
        }

        if (source.Count >= MaxConnectionsPerElement)
        {
            throw new LuaApiException($"this element already has {MaxConnectionsPerElement} connections to that event: disconnect the ones you no longer need");
        }

        return source.Connect(_context, callback);
    }

    /// <summary>One event from the GUI: the element's connected functions run at the frame's next safe point.</summary>
    public void Deliver(GuiElementEvent e)
    {
        if (!_sources.TryGetValue((e.Id, e.Kind), out var source) || source.Count == 0)
        {
            return;
        }

        var element = _context.Gui?.Document.Find(e.Id);
        if (element is null)
        {
            source.DisconnectAll();
            _sources.Remove((e.Id, e.Kind));
            return;
        }

        switch (e.Kind)
        {
            case GuiElementEventKind.ValueChanged:
                switch (element)
                {
                    case GuiSlider slider:
                        source.Fire(_context, slider.Value);
                        break;
                    case GuiToggle toggle:
                        source.Fire(_context, toggle.Checked);
                        break;
                    case GuiDropdown dropdown:
                        source.Fire(_context, (long)dropdown.SelectedIndex, dropdown.Selected);
                        break;
                    default:
                        source.Fire(_context);
                        break;
                }

                break;
            case GuiElementEventKind.DragStart or GuiElementEventKind.DragEnd:
                source.Fire(_context, (double)e.X, (double)e.Y);
                break;
            case GuiElementEventKind.Drag:
                source.Fire(_context, (double)e.X, (double)e.Y, (double)e.DeltaX, (double)e.DeltaY);
                break;
            case GuiElementEventKind.Scroll:
                source.Fire(_context, (double)e.DeltaY);
                break;
            default:
                source.Fire(_context);
                break;
        }
    }

    public void Update(double deltaTime, double unscaledDeltaTime)
    {
        // Now and then: forget elements that are gone and events nobody listens to any more.
        if (++_frames % 300 != 0 || _sources.Count == 0)
        {
            return;
        }

        var document = _context.Gui?.Document;
        foreach (var key in _sources.Keys.ToList())
        {
            var source = _sources[key];
            if (document?.Find(key.Id) is null || source.Count == 0)
            {
                source.DisconnectAll();
                _sources.Remove(key);
            }
        }
    }

    public void Dispose()
    {
        foreach (var source in _sources.Values)
        {
            source.DisconnectAll();
        }

        _sources.Clear();
    }
}

/// <summary>How a tween moves: its length, curve, delay and repeats.</summary>
[LuaStruct("TweenInfo", Summary = "How a tween moves. Every field is optional.")]
public sealed class TweenInfo
{
    [LuaField("Seconds from start to end (default 1; 0: at once).", Min = 0, Max = 3600)]
    public double Time { get; set; } = 1d;

    [LuaField("The curve: an Easing name such as \"QuadOut\" (default), \"Linear\", \"BackOut\" (see Easing.names()).")]
    public string Easing { get; set; } = "QuadOut";

    [LuaField("Seconds to wait before starting (default 0).", Min = 0, Max = 3600)]
    public double Delay { get; set; }

    [LuaField("Extra times it plays after the first (default 0; -1: forever).", Min = -1, Max = 1000000)]
    public int RepeatCount { get; set; }

    [LuaField("Whether each play goes back to the start afterwards (default false).")]
    public bool Reverses { get; set; }

    [LuaField("Whether it uses real time, ignoring Time.SetTimeScale (default false).")]
    public bool Unscaled { get; set; }
}

/// <summary>Tweens: properties of GUI elements moved smoothly over time.</summary>
[LuaModule("Tween", Summary = "Moves GUI element properties smoothly over time.")]
public static class TweenModule
{
    /// <summary>Most tweens playing at once in a Play session.</summary>
    public const int MaxTweens = 10_000;

    [LuaFunction("A tween of an element's properties to the goal values (not playing yet: call Play). Goals are property names and their end values: numbers, Colors, Vector2s, Dim2s (Position, Size), e.g. { Position = Dim2.new(0.5, 0, 0.5, 0), BackgroundColor = Color.fromHex(\"#3478F6\"), Alpha = 0 }. A tween is the creating script's: it stops when the script does.")]
    [LuaExample("local tween = Tween.Create(panel, { Time = 0.3, Easing = \"BackOut\" }, { Position = Dim2.new(0.5, 0, 0.5, 0) })\ntween:OnCompleted(function() print(\"shown\") end)\ntween:Play()")]
    [LuaErrors("an unknown or read-only property; a goal of the wrong kind; an unknown easing")]
    public static GuiTween Create(LuaApiContext context, GuiElement element, TweenInfo info, LuaNamedValues goals)
    {
        var system = context.System<TweenSystem>();
        if (system.Count >= MaxTweens)
        {
            throw new LuaApiException($"there are already {MaxTweens:N0} tweens: cancel the ones you no longer need");
        }

        var curve = GuiEasing.Find(info.Easing) ?? throw new LuaApiException($"unknown easing \"{info.Easing}\" (see Easing.names())");
        var tracks = new List<GuiTween.Track>();
        foreach (var key in goals.Keys)
        {
            var accessor = GuiTweenAccess.Find(element, key)
                ?? throw new LuaApiException($"{element.Type} has no property {key} that can be tweened");
            tracks.Add(new GuiTween.Track(accessor, goals.Read(key, accessor.Type)));
        }

        if (tracks.Count == 0)
        {
            throw new LuaApiException("Tween.Create needs at least one goal");
        }

        var tween = new GuiTween(context, system, element, info, curve, tracks);
        context.Own(tween);
        return tween;
    }
}

/// <summary>A tween of one element's properties.</summary>
[LuaType("TweenHandle", Summary = "A tween made by Tween.Create: properties of a GUI element moving to goal values over time.")]
public sealed class GuiTween : ILuaApiResource, ILuaApiFinishable
{
    private readonly LuaApiContext _context;
    private readonly TweenSystem _system;
    private readonly GuiElement _element;
    private readonly TweenInfo _info;
    private readonly Func<double, double> _curve;
    private readonly List<Track> _tracks;
    private readonly LuaEventSource _completed = new();
    private double _elapsed;
    private int _played;
    private bool _backwards;

    internal GuiTween(LuaApiContext context, TweenSystem system, GuiElement element, TweenInfo info, Func<double, double> curve, List<Track> tracks)
    {
        _context = context;
        _system = system;
        _element = element;
        _info = info;
        _curve = curve;
        _tracks = tracks;
    }

    [LuaProperty("\"Created\", \"Playing\", \"Paused\", \"Completed\" or \"Cancelled\".", ReadOnly = true)]
    public string State { get; private set; } = "Created";

    [LuaProperty("The element it moves.", ReadOnly = true)]
    public GuiElement Element => _element;

    public bool Finished => State is "Completed" or "Cancelled";

    [LuaFunction("Starts (or resumes) it. Playing again after it completed starts over from the element's values now.")]
    public void Play()
    {
        if (State == "Cancelled")
        {
            throw new LuaApiException("this tween was cancelled: make a new one");
        }

        if (State is "Created" or "Completed")
        {
            foreach (var track in _tracks)
            {
                track.Start = track.Access.Get(_element);
            }

            _elapsed = -_info.Delay;
            _played = 0;
            _backwards = false;
        }

        State = "Playing";
        _system.Add(this);
    }

    [LuaFunction("Stops it where it is; Play resumes.")]
    public void Pause()
    {
        if (State == "Playing")
        {
            State = "Paused";
        }
    }

    [LuaFunction("Stops it for good where it is (OnCompleted does not fire).")]
    public void Cancel()
    {
        if (State is not ("Completed" or "Cancelled"))
        {
            State = "Cancelled";
        }
    }

    [LuaEvent(Callback = "function()")]
    [LuaFunction("Runs when it reaches its end (after its repeats).")]
    public LuaConnection OnCompleted(LuaCallback callback) => _completed.Connect(_context, callback);

    // One frame: false once it no longer plays.
    internal bool Step(double deltaTime, double unscaledDeltaTime)
    {
        if (State != "Playing")
        {
            return false;
        }

        if (_element.Document is null)
        {
            State = "Cancelled"; // the element was destroyed
            return false;
        }

        _elapsed += _info.Unscaled ? unscaledDeltaTime : deltaTime;
        if (_elapsed < 0d)
        {
            return true;
        }

        var length = _info.Time;
        var t = length <= 0d ? 1d : global::System.Math.Min(1d, _elapsed / length);
        Apply(_backwards ? 1d - t : t);
        if (t < 1d)
        {
            return true;
        }

        if (_info.Reverses && !_backwards)
        {
            _backwards = true;
            _elapsed = 0d;
            return true;
        }

        _played++;
        if (_info.RepeatCount < 0 || _played <= _info.RepeatCount)
        {
            _backwards = false;
            _elapsed = 0d;
            return true;
        }

        State = "Completed";
        _completed.Fire(_context);
        return false;
    }

    private void Apply(double t)
    {
        var eased = _curve(global::System.Math.Clamp(t, 0d, 1d));
        foreach (var track in _tracks)
        {
            track.Access.Set(_element, GuiTweenAccess.Interpolate(track.Start, track.Goal, eased));
        }
    }

    public void Release()
    {
        Cancel();
        _completed.DisconnectAll();
    }

    internal sealed class Track(GuiTweenAccess access, object goal)
    {
        public GuiTweenAccess Access { get; } = access;

        public object Goal { get; } = goal;

        public object Start { get; set; } = goal;
    }
}

/// <summary>The Play session's playing tweens, stepped once per frame.</summary>
public sealed class TweenSystem : ILuaApiSystem
{
    private readonly List<GuiTween> _playing = [];
    private readonly HashSet<GuiTween> _set = [];

    public int Count => _playing.Count;

    public void Attach(LuaApiContext context)
    {
    }

    internal void Add(GuiTween tween)
    {
        if (_set.Add(tween))
        {
            _playing.Add(tween);
        }
    }

    public void Update(double deltaTime, double unscaledDeltaTime)
    {
        for (var i = 0; i < _playing.Count; i++)
        {
            if (!_playing[i].Step(deltaTime, unscaledDeltaTime) && _playing[i].State != "Paused")
            {
                _set.Remove(_playing[i]);
                _playing.RemoveAt(i--);
            }
        }
    }

    public void Dispose()
    {
        _playing.Clear();
        _set.Clear();
    }
}

/// <summary>A tweenable property of an element: the original ones by their Lua names, and every Tweenable [LuaProperty].</summary>
public sealed class GuiTweenAccess(string name, Type type, Func<GuiElement, object> get, Action<GuiElement, object> set)
{
    public string Name { get; } = name;

    public Type Type { get; } = type;

    public Func<GuiElement, object> Get { get; } = get;

    public Action<GuiElement, object> Set { get; } = set;

    /// <summary>The element's tweenable property of that (Lua) name, or null.</summary>
    public static GuiTweenAccess? Find(GuiElement element, string name)
    {
        switch (name)
        {
            case "Position":
                return new GuiTweenAccess(name, typeof(GuiDim2), e => e.Position, (e, v) => e.Position = (GuiDim2)v);
            case "Size":
                return new GuiTweenAccess(name, typeof(GuiDim2), e => e.Size, (e, v) => e.Size = (GuiDim2)v);
            case "AnchorPoint":
                return new GuiTweenAccess(name, typeof(GuiVector2), e => new GuiVector2(e.AnchorPoint.X, e.AnchorPoint.Y),
                    (e, v) => e.AnchorPoint = new GuiPoint(((GuiVector2)v).X, ((GuiVector2)v).Y));
            case "Color" or "BackgroundColor" when element is GuiFrame:
                return new GuiTweenAccess(name, typeof(GuiRgba), e => ((GuiFrame)e).BackgroundColor.Rgba(), (e, v) => ((GuiFrame)e).BackgroundColor = ((GuiRgba)v).Rgb);
            case "Color" or "BackgroundColor" when element is GuiButton:
                return new GuiTweenAccess(name, typeof(GuiRgba), e => ((GuiButton)e).BackgroundColor.Rgba(), (e, v) => ((GuiButton)e).BackgroundColor = ((GuiRgba)v).Rgb);
            case "Color" or "BackgroundColor" when element is GuiTextBox:
                return new GuiTweenAccess(name, typeof(GuiRgba), e => ((GuiTextBox)e).BackgroundColor.Rgba(), (e, v) => ((GuiTextBox)e).BackgroundColor = ((GuiRgba)v).Rgb);
            case "Opacity" when element is GuiFrame:
                return new GuiTweenAccess(name, typeof(double), e => (double)((GuiFrame)e).Opacity, (e, v) => ((GuiFrame)e).Opacity = (float)(double)v);
            case "TextColor" when element is GuiText:
                return new GuiTweenAccess(name, typeof(GuiRgba), e => ((GuiText)e).TextColor.Rgba(), (e, v) => ((GuiText)e).TextColor = ((GuiRgba)v).Rgb);
            case "TextColor" when element is GuiButton:
                return new GuiTweenAccess(name, typeof(GuiRgba), e => ((GuiButton)e).TextColor.Rgba(), (e, v) => ((GuiButton)e).TextColor = ((GuiRgba)v).Rgb);
            case "TextColor" when element is GuiTextBox:
                return new GuiTweenAccess(name, typeof(GuiRgba), e => ((GuiTextBox)e).TextColor.Rgba(), (e, v) => ((GuiTextBox)e).TextColor = ((GuiRgba)v).Rgb);
            case "FontSize" when element is GuiText or GuiButton or GuiTextBox:
                return new GuiTweenAccess(name, typeof(double), e => (double)FontSizeOf(e), (e, v) => SetFontSize(e, (int)global::System.Math.Round((double)v)));
        }

        if (GuiPropertyRegistry.Find(element.Type, name) is { Tweenable: true, Set: { } setter } property)
        {
            var type = property.ValueType;
            if (type == typeof(float) || type == typeof(int))
            {
                return new GuiTweenAccess(name, typeof(double), e => Convert.ToDouble(property.Get(e)),
                    (e, v) => setter(e, type == typeof(float) ? (object)(float)(double)v : (int)global::System.Math.Round((double)v)));
            }

            return new GuiTweenAccess(name, type, e => property.Get(e)!, (e, v) => setter(e, v));
        }

        return null;
    }

    private static int FontSizeOf(GuiElement element) => element switch
    {
        GuiText text => text.FontSize,
        GuiButton button => button.FontSize,
        GuiTextBox box => box.FontSize,
        _ => 0
    };

    private static void SetFontSize(GuiElement element, int size)
    {
        switch (element)
        {
            case GuiText text:
                text.FontSize = size;
                break;
            case GuiButton button:
                button.FontSize = size;
                break;
            case GuiTextBox box:
                box.FontSize = size;
                break;
        }
    }

    /// <summary>a → b at t (colours per channel, Dim2 per component; t may overshoot for Back / Elastic curves).</summary>
    public static object Interpolate(object a, object b, double t)
    {
        static float L(float x, float y, double t) => (float)(x + (y - x) * t);
        return (a, b) switch
        {
            (double x, double y) => x + (y - x) * t,
            (GuiRgba x, GuiRgba y) => new GuiRgba(Channel(x.R, y.R, t), Channel(x.G, y.G, t), Channel(x.B, y.B, t), Channel(x.A, y.A, t)),
            (GuiVector2 x, GuiVector2 y) => new GuiVector2(L(x.X, y.X, t), L(x.Y, y.Y, t)),
            (GuiDim2 x, GuiDim2 y) => new GuiDim2(L(x.X.Scale, y.X.Scale, t), L(x.X.Offset, y.X.Offset, t), L(x.Y.Scale, y.Y.Scale, t), L(x.Y.Offset, y.Y.Offset, t)),
            _ => t >= 1d ? b : a
        };
    }

    private static byte Channel(byte a, byte b, double t) => (byte)global::System.Math.Clamp(global::System.Math.Round(a + (b - a) * t), 0d, 255d);
}

/// <summary>The easing curves, by the names Lua's Easing module uses (the same formulas).</summary>
public static class GuiEasing
{
    private static readonly Dictionary<string, Func<double, double>> Curves = new(StringComparer.Ordinal)
    {
        ["Linear"] = t => t,
        ["QuadIn"] = t => t * t,
        ["QuadOut"] = t => 1 - (1 - t) * (1 - t),
        ["QuadInOut"] = t => t < 0.5 ? 2 * t * t : 1 - global::System.Math.Pow(-2 * t + 2, 2) / 2,
        ["CubicIn"] = t => t * t * t,
        ["CubicOut"] = t => 1 - global::System.Math.Pow(1 - t, 3),
        ["CubicInOut"] = t => t < 0.5 ? 4 * t * t * t : 1 - global::System.Math.Pow(-2 * t + 2, 3) / 2,
        ["QuartIn"] = t => global::System.Math.Pow(t, 4),
        ["QuartOut"] = t => 1 - global::System.Math.Pow(1 - t, 4),
        ["QuartInOut"] = t => t < 0.5 ? 8 * global::System.Math.Pow(t, 4) : 1 - global::System.Math.Pow(-2 * t + 2, 4) / 2,
        ["SineIn"] = t => 1 - global::System.Math.Cos(t * global::System.Math.PI / 2),
        ["SineOut"] = t => global::System.Math.Sin(t * global::System.Math.PI / 2),
        ["SineInOut"] = t => -(global::System.Math.Cos(global::System.Math.PI * t) - 1) / 2,
        ["ExpoIn"] = t => t == 0 ? 0 : global::System.Math.Pow(2, 10 * t - 10),
        ["ExpoOut"] = t => t == 1 ? 1 : 1 - global::System.Math.Pow(2, -10 * t),
        ["ExpoInOut"] = t => t is 0 or 1 ? t : t < 0.5 ? global::System.Math.Pow(2, 20 * t - 10) / 2 : (2 - global::System.Math.Pow(2, -20 * t + 10)) / 2,
        ["BackIn"] = t => 2.70158 * t * t * t - 1.70158 * t * t,
        ["BackOut"] = t => 1 + 2.70158 * global::System.Math.Pow(t - 1, 3) + 1.70158 * global::System.Math.Pow(t - 1, 2),
        ["BackInOut"] = t =>
        {
            const double c = 1.70158 * 1.525;
            return t < 0.5
                ? global::System.Math.Pow(2 * t, 2) * ((c + 1) * 2 * t - c) / 2
                : (global::System.Math.Pow(2 * t - 2, 2) * ((c + 1) * (t * 2 - 2) + c) + 2) / 2;
        },
        ["ElasticOut"] = t => t is 0 or 1 ? t : global::System.Math.Pow(2, -10 * t) * global::System.Math.Sin((t * 10 - 0.75) * (2 * global::System.Math.PI / 3)) + 1,
        ["ElasticIn"] = t => t is 0 or 1 ? t : -global::System.Math.Pow(2, 10 * t - 10) * global::System.Math.Sin((t * 10 - 10.75) * (2 * global::System.Math.PI / 3)),
        ["BounceOut"] = BounceOut,
        ["BounceIn"] = t => 1 - BounceOut(1 - t)
    };

    public static IReadOnlyCollection<string> Names => Curves.Keys;

    public static Func<double, double>? Find(string? name) => name is not null && Curves.TryGetValue(name, out var curve) ? curve : null;

    private static double BounceOut(double t)
    {
        if (t < 1 / 2.75)
        {
            return 7.5625 * t * t;
        }

        if (t < 2 / 2.75)
        {
            t -= 1.5 / 2.75;
            return 7.5625 * t * t + 0.75;
        }

        if (t < 2.5 / 2.75)
        {
            t -= 2.25 / 2.75;
            return 7.5625 * t * t + 0.9375;
        }

        t -= 2.625 / 2.75;
        return 7.5625 * t * t + 0.984375;
    }
}
