namespace Wisko.Engine.Scripting.Api.Modules;

/// <summary>A controller button, in the standard (Xbox-style) layout: A is the bottom face button.</summary>
[LuaEnum("GamepadButton", Summary = "A controller button in the standard layout (A is the bottom face button, Y the top one).")]
public enum GamepadButton
{
    A,
    B,
    X,
    Y,
    LeftBumper,
    RightBumper,
    Back,
    Start,
    Guide,
    LeftStick,
    RightStick,
    DPadUp,
    DPadRight,
    DPadDown,
    DPadLeft
}

/// <summary>A controller axis: sticks -1 to 1 (y up positive), triggers 0 to 1.</summary>
[LuaEnum("GamepadAxis", Summary = "A controller axis: LeftX/LeftY/RightX/RightY from -1 to 1 (y up positive), LeftTrigger/RightTrigger from 0 to 1.")]
public enum GamepadAxis
{
    LeftX,
    LeftY,
    RightX,
    RightY,
    LeftTrigger,
    RightTrigger
}

/// <summary>One stick of a controller.</summary>
[LuaEnum("GamepadStick", Summary = "One stick of a controller.")]
public enum GamepadStick
{
    Left,
    Right
}

/// <summary>
/// Input additions: named actions any key, mouse button or controller input can trigger
/// (rebindable at run time), controllers, the text typed this frame, the keyboard layout's key labels and the cursor.
/// Key names are physical positions (US layout names): on AZERTY, "W" is the key labelled Z. Use GetTextInput for
/// characters and GetKeyLabel to show players the label of a physical key.
/// </summary>
[LuaModule("Input", Extends = true, Summary = "Keyboard, mouse and controllers; actions; typed text; the cursor.")]
public static class InputModule
{
    /// <summary>Most controllers: slots 1 to 4.</summary>
    public const int GamepadSlots = 4;

    [LuaFunction("Binds an action to inputs, replacing its bindings: key names (\"W\", \"Space\"), \"Mouse:Left\", \"Gamepad:A\", or a controller axis direction (\"Gamepad:LeftY+\", \"Gamepad:LeftX-\", \"Gamepad:RightTrigger\"). Actions belong to the Play session: every script sees them; Stop forgets them.")]
    [LuaExample("Input.BindAction(\"Jump\", { \"Space\", \"Gamepad:A\" })\nInput.BindAction(\"Forward\", { \"W\", \"Up\", \"Gamepad:LeftY+\" })\nif Input.IsActionPressed(\"Jump\") then jump() end")]
    public static void BindAction(LuaApiContext context, [LuaParam("the action's name", MaxLength = 64)] string name, IReadOnlyList<string> bindings) =>
        context.System<InputActions>().Bind(name, bindings, replace: true);

    [LuaFunction("Adds one binding to an action (making the action when it has none yet).")]
    public static void AddBinding(LuaApiContext context, [LuaParam("the action's name", MaxLength = 64)] string name, string binding) =>
        context.System<InputActions>().Bind(name, [binding], replace: false);

    [LuaFunction("Forgets an action and its bindings. Returns whether there was one.")]
    public static bool RemoveAction(LuaApiContext context, string name) => context.System<InputActions>().Remove(name);

    [LuaFunction("The action's bindings in their canonical spelling (empty when it has none).")]
    public static IReadOnlyList<string> GetActionBindings(LuaApiContext context, string name) => context.System<InputActions>().BindingsOf(name);

    [LuaFunction("Every action's name, sorted.")]
    public static IReadOnlyList<string> GetActionNames(LuaApiContext context) => context.System<InputActions>().Names;

    [LuaFunction("Whether any of the action's inputs is held (an axis past halfway). An action nobody bound answers false (with one warning).")]
    public static bool IsActionDown(LuaApiContext context, string name) => context.System<InputActions>().State(context, name).Down;

    [LuaFunction("True only in the frame the action went down.")]
    public static bool IsActionPressed(LuaApiContext context, string name) => context.System<InputActions>().State(context, name).Pressed;

    [LuaFunction("True only in the frame the action went up.")]
    public static bool IsActionReleased(LuaApiContext context, string name) => context.System<InputActions>().State(context, name).Released;

    [LuaFunction("How far the action is held, 0 to 1 (keys and buttons: 0 or 1; a stick or trigger: how far, past the dead zone).")]
    public static double GetActionValue(LuaApiContext context, string name) => context.System<InputActions>().State(context, name).Value;

    [LuaFunction("positive's value minus negative's, -1 to 1: GetActionAxis(\"Left\", \"Right\") for steering.")]
    public static double GetActionAxis(LuaApiContext context, string negative, string positive)
    {
        var actions = context.System<InputActions>();
        return actions.State(context, positive).Value - actions.State(context, negative).Value;
    }

    [LuaFunction("Sets the controller dead zone (0 to 0.95, default 0.2): stick movement smaller than this counts as none.")]
    public static void SetGamepadDeadZone(LuaApiContext context, [LuaParam("0 to 0.95", Min = 0, Max = 0.95)] double deadZone) =>
        context.System<InputActions>().DeadZone = deadZone;

    [LuaFunction("The controller dead zone (default 0.2).")]
    public static double GetGamepadDeadZone(LuaApiContext context) => context.System<InputActions>().DeadZone;

    [LuaFunction("The connected controllers' slots (1 to 4), in order.")]
    public static IReadOnlyList<int> GetGamepads(LuaApiContext context)
    {
        var list = new List<int>();
        if (context.Input is { } input)
        {
            for (var i = 0; i < input.Gamepads.Count; i++)
            {
                if (input.Gamepads[i].Connected)
                {
                    list.Add(i + 1);
                }
            }
        }

        return list;
    }

    [LuaFunction("Whether a controller is connected in that slot (1 to 4, default 1).")]
    public static bool IsGamepadConnected(LuaApiContext context, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1) =>
        Pad(context, gamepad)?.Connected == true;

    [LuaFunction("The controller's name as the system reports it, or nil when none is connected there.")]
    public static string? GetGamepadName(LuaApiContext context, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1) =>
        Pad(context, gamepad) is { Connected: true } pad ? pad.Name : null;

    [LuaFunction("Whether the controller button is held.")]
    public static bool IsGamepadButtonDown(LuaApiContext context, GamepadButton button, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1) =>
        Pad(context, gamepad)?.IsDown((int)button) == true;

    [LuaFunction("True only in the frame the controller button went down.")]
    public static bool IsGamepadButtonPressed(LuaApiContext context, GamepadButton button, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1) =>
        Pad(context, gamepad)?.IsPressed((int)button) == true;

    [LuaFunction("True only in the frame the controller button went up.")]
    public static bool IsGamepadButtonReleased(LuaApiContext context, GamepadButton button, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1) =>
        Pad(context, gamepad)?.IsReleased((int)button) == true;

    [LuaFunction("The axis, with the dead zone: sticks -1 to 1 (y up positive), triggers 0 to 1; 0 without a controller.")]
    public static double GetGamepadAxis(LuaApiContext context, GamepadAxis axis, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1)
    {
        var raw = Pad(context, gamepad) is { Connected: true } pad ? pad.Axis((int)axis) : 0f;
        return InputActions.ApplyDeadZone(raw, context.System<InputActions>().DeadZone);
    }

    [LuaFunction("The stick as a Vector2 (x right, y up), with a round dead zone; (0, 0) without a controller.")]
    public static LuaVector2 GetGamepadStick(LuaApiContext context, GamepadStick stick, [LuaParam("slot 1 to 4", Min = 1, Max = GamepadSlots)] int gamepad = 1)
    {
        if (Pad(context, gamepad) is not { Connected: true } pad)
        {
            return default;
        }

        var x = (double)pad.Axis(stick == GamepadStick.Left ? 0 : 2);
        var y = (double)pad.Axis(stick == GamepadStick.Left ? 1 : 3);
        var length = System.Math.Sqrt(x * x + y * y);
        var deadZone = context.System<InputActions>().DeadZone;
        if (length <= deadZone || length == 0)
        {
            return default;
        }

        var scaled = System.Math.Min(1d, (length - deadZone) / (1d - deadZone)) / length;
        return new LuaVector2(x * scaled, y * scaled);
    }

    [LuaFunction("The text typed this frame, as characters from the keyboard layout (AZERTY, accents...); empty while a GUI TextBox has the keyboard.")]
    public static string GetTextInput(LuaApiContext context) => context.Input?.TextInput ?? string.Empty;

    [LuaFunction("What the keyboard layout prints on a physical key, for showing players (\"Z\" for \"W\" on AZERTY); the key's name when the layout does not say (Space, F1...).")]
    public static string GetKeyLabel(LuaApiContext context, string key)
    {
        if (!ScriptInputState.TryGetKeyIndex(key, out var index))
        {
            throw new LuaApiException($"unknown key name \"{Trim(key)}\"");
        }

        var name = ScriptInputState.KeyNames[index];
        return context.Input?.KeyLabel?.Invoke(name) ?? name;
    }

    [LuaFunction("The keys that went down this frame (for \"press a key\" rebinding screens).")]
    public static IReadOnlyList<string> GetKeysPressed(LuaApiContext context) => context.Input?.KeysPressed.ToList() ?? [];

    [LuaFunction("Every key name Input understands.")]
    public static IReadOnlyList<string> GetKeyNames() => ScriptInputState.KeyNames;

    [LuaFunction("Shows (true) or hides (false) the cursor over the game while the mouse is not locked; nil goes back to the game's own setting. Stop puts it back.")]
    public static void SetCursorVisible(LuaApiContext context, bool? visible)
    {
        if (context.Camera is { } camera)
        {
            camera.CursorVisible = visible;
        }
    }

    [LuaFunction("What a script set with SetCursorVisible, or nil for the game's own setting.")]
    public static bool? GetCursorVisible(LuaApiContext context) => context.Camera?.CursorVisible;

    private static ScriptGamepadState? Pad(LuaApiContext context, int gamepad) =>
        context.Input is { } input && gamepad >= 1 && gamepad <= input.Gamepads.Count ? input.Gamepads[gamepad - 1] : null;

    internal static string Trim(string text) => text.Length > 40 ? text[..40] + "..." : text;
}

/// <summary>The Play session's input actions: bindings, and each action's state, computed once per frame.</summary>
public sealed class InputActions : ILuaApiSystem
{
    public const int MaxActions = 256;
    public const int MaxBindings = 16;

    private readonly Dictionary<string, Action> _actions = new(StringComparer.Ordinal);
    private LuaApiContext _context = null!;
    private double _deadZone = 0.2;

    public double DeadZone
    {
        get => _deadZone;
        set => _deadZone = System.Math.Clamp(value, 0d, 0.95d);
    }

    public IReadOnlyList<string> Names => _actions.Keys.Order(StringComparer.Ordinal).ToList();

    public void Attach(LuaApiContext context) => _context = context;

    public void Bind(string name, IReadOnlyList<string> bindings, bool replace)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new LuaApiException("an action needs a name");
        }

        var parsed = bindings.Select(Parse).ToList();
        if (!_actions.TryGetValue(name, out var action))
        {
            if (_actions.Count >= MaxActions)
            {
                throw new LuaApiException($"at most {MaxActions} actions");
            }

            action = new Action();
            _actions[name] = action;
            action.Sample(_context.Input, _deadZone);
            action.ClearEdges();
        }

        if (replace)
        {
            action.Bindings.Clear();
        }

        foreach (var binding in parsed)
        {
            if (!action.Bindings.Contains(binding))
            {
                if (action.Bindings.Count >= MaxBindings)
                {
                    throw new LuaApiException($"at most {MaxBindings} bindings per action");
                }

                action.Bindings.Add(binding);
            }
        }
    }

    public bool Remove(string name) => _actions.Remove(name);

    public IReadOnlyList<string> BindingsOf(string name) =>
        _actions.TryGetValue(name, out var action) ? action.Bindings.Select(b => b.Text).ToList() : [];

    public ActionState State(LuaApiContext context, string name)
    {
        if (_actions.TryGetValue(name, out var action))
        {
            return action.Current;
        }

        context.WarnOnce($"Input: no action named \"{InputModule.Trim(name)}\" (Input.BindAction first); it answers false");
        return default;
    }

    public void Update(double deltaTime, double unscaledDeltaTime)
    {
        var input = _context.Input;
        foreach (var action in _actions.Values)
        {
            action.Sample(input, _deadZone);
        }
    }

    public void Dispose() => _actions.Clear();

    /// <summary>A stick or trigger past the dead zone, rescaled so the dead zone's edge is 0 and the end is 1.</summary>
    public static double ApplyDeadZone(double value, double deadZone)
    {
        var magnitude = System.Math.Abs(value);
        if (magnitude <= deadZone)
        {
            return 0d;
        }

        return System.Math.Sign(value) * System.Math.Min(1d, (magnitude - deadZone) / (1d - deadZone));
    }

    // "W" / "Key:W", "Mouse:Left", "Gamepad:A", "Gamepad:LeftY+", "Gamepad:RightTrigger".
    private static Binding Parse(string text)
    {
        var colon = text.IndexOf(':');
        var device = colon < 0 ? "Key" : text[..colon];
        var rest = colon < 0 ? text : text[(colon + 1)..];
        if (device.Equals("Key", StringComparison.OrdinalIgnoreCase) && ScriptInputState.TryGetKeyIndex(rest, out var key))
        {
            return new Binding(BindingKind.Key, key, 0, ScriptInputState.KeyNames[key]);
        }

        if (device.Equals("Mouse", StringComparison.OrdinalIgnoreCase) && ScriptInputState.TryGetMouseButtonIndex(rest, out var button))
        {
            return new Binding(BindingKind.Mouse, button, 0, "Mouse:" + ScriptInputState.MouseButtonNames[button]);
        }

        if (device.Equals("Gamepad", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<GamepadButton>(rest, ignoreCase: true, out var padButton) && Enum.IsDefined(padButton) && !rest.All(char.IsAsciiDigit))
            {
                return new Binding(BindingKind.GamepadButton, (int)padButton, 0, "Gamepad:" + padButton);
            }

            var sign = rest.EndsWith('+') ? 1 : rest.EndsWith('-') ? -1 : 0;
            var axisName = sign == 0 ? rest : rest[..^1];
            if (Enum.TryParse<GamepadAxis>(axisName, ignoreCase: true, out var axis) && Enum.IsDefined(axis) && !axisName.All(char.IsAsciiDigit))
            {
                var trigger = axis is GamepadAxis.LeftTrigger or GamepadAxis.RightTrigger;
                if (sign == 0 && !trigger)
                {
                    throw new LuaApiException($"\"{InputModule.Trim(text)}\": say which way the stick goes (\"Gamepad:{axis}+\" or \"Gamepad:{axis}-\")");
                }

                if (trigger && sign == -1)
                {
                    throw new LuaApiException($"\"{InputModule.Trim(text)}\": a trigger only goes one way (\"Gamepad:{axis}\")");
                }

                var direction = trigger ? 1 : sign;
                return new Binding(BindingKind.GamepadAxis, (int)axis, direction,
                    "Gamepad:" + axis + (trigger ? string.Empty : direction > 0 ? "+" : "-"));
            }
        }

        throw new LuaApiException($"unknown binding \"{InputModule.Trim(text)}\" (a key name like \"W\", \"Mouse:Left\", \"Gamepad:A\" or \"Gamepad:LeftY+\")");
    }

    private enum BindingKind
    {
        Key,
        Mouse,
        GamepadButton,
        GamepadAxis
    }

    private sealed record Binding(BindingKind Kind, int Index, int Direction, string Text);

    /// <summary>An action this frame.</summary>
    public readonly record struct ActionState(bool Down, bool Pressed, bool Released, double Value);

    private sealed class Action
    {
        public List<Binding> Bindings { get; } = [];

        public ActionState Current { get; private set; }

        public void ClearEdges() => Current = Current with { Pressed = false, Released = false };

        public void Sample(ScriptInputState? input, double deadZone)
        {
            var value = 0d;
            if (input is not null)
            {
                foreach (var binding in Bindings)
                {
                    value = System.Math.Max(value, ValueOf(binding, input, deadZone));
                }
            }

            var down = value >= 0.5;
            Current = new ActionState(down, down && !Current.Down, !down && Current.Down, value);
        }

        private static double ValueOf(Binding binding, ScriptInputState input, double deadZone)
        {
            switch (binding.Kind)
            {
                case BindingKind.Key:
                    return input.IsKeyDown(ScriptInputState.KeyNames[binding.Index]) ? 1d : 0d;
                case BindingKind.Mouse:
                    return input.IsMouseButtonDown(ScriptInputState.MouseButtonNames[binding.Index]) ? 1d : 0d;
                case BindingKind.GamepadButton:
                    return input.Gamepads.Any(pad => pad.Connected && pad.IsDown(binding.Index)) ? 1d : 0d;
                default:
                    var best = 0d;
                    foreach (var pad in input.Gamepads)
                    {
                        if (pad.Connected)
                        {
                            var raw = pad.Axis(binding.Index) * binding.Direction;
                            best = System.Math.Max(best, ApplyDeadZone(System.Math.Max(0d, raw), deadZone));
                        }
                    }

                    return best;
            }
        }
    }
}
