namespace Wisko.Engine.Scripting;

/// <summary>
/// One controller as scripts see it for one frame, in the standard gamepad layout (an Xbox-style pad: A at the bottom of
/// the four face buttons). Wisko reads controllers through GLFW's gamepad mappings, so a controller GLFW does not know
/// as a gamepad is not reported. Sticks: x right positive, y UP positive; triggers 0 (released) to 1.
/// </summary>
public sealed class ScriptGamepadState
{
    /// <summary>The buttons, in GLFW's gamepad order (the index of each is its GLFW button).</summary>
    public static IReadOnlyList<string> ButtonNames { get; } =
    [
        "A", "B", "X", "Y", "LeftBumper", "RightBumper", "Back", "Start", "Guide", "LeftStick", "RightStick",
        "DPadUp", "DPadRight", "DPadDown", "DPadLeft"
    ];

    /// <summary>The axes, in GLFW's gamepad order.</summary>
    public static IReadOnlyList<string> AxisNames { get; } = ["LeftX", "LeftY", "RightX", "RightY", "LeftTrigger", "RightTrigger"];

    private readonly bool[] _down = new bool[15];
    private readonly bool[] _pressed = new bool[15];
    private readonly bool[] _released = new bool[15];
    private readonly float[] _axes = new float[6];

    public bool Connected { get; private set; }

    /// <summary>The controller's name as the system reports it (empty when not connected).</summary>
    public string Name { get; private set; } = string.Empty;

    public bool IsDown(int button) => _down[button];

    public bool IsPressed(int button) => _pressed[button];

    public bool IsReleased(int button) => _released[button];

    /// <summary>The raw axis (no dead zone): sticks -1 to 1 (y up positive), triggers 0 to 1.</summary>
    public float Axis(int axis) => _axes[axis];

    /// <summary>
    /// One frame of this controller: the held buttons (edges come from the previous frame) and the axes. Not connected:
    /// everything released (a button held while it was unplugged is released once).
    /// </summary>
    public void Set(bool connected, string name, ReadOnlySpan<bool> buttons, ReadOnlySpan<float> axes)
    {
        Connected = connected;
        Name = connected ? name : string.Empty;
        for (var i = 0; i < _down.Length; i++)
        {
            var down = connected && i < buttons.Length && buttons[i];
            _pressed[i] = down && !_down[i];
            _released[i] = !down && _down[i];
            _down[i] = down;
        }

        for (var i = 0; i < _axes.Length; i++)
        {
            var value = connected && i < axes.Length && float.IsFinite(axes[i]) ? axes[i] : 0f;
            _axes[i] = i >= 4 ? System.Math.Clamp(value, 0f, 1f) : System.Math.Clamp(value, -1f, 1f);
        }
    }

    internal void ClearEdges()
    {
        Array.Clear(_pressed);
        Array.Clear(_released);
    }

    internal void Clear()
    {
        Connected = false;
        Name = string.Empty;
        Array.Clear(_down);
        Array.Clear(_pressed);
        Array.Clear(_released);
        Array.Clear(_axes);
    }

    internal void CopyFrom(ScriptGamepadState other)
    {
        Connected = other.Connected;
        Name = other.Name;
        other._down.CopyTo(_down, 0);
        other._pressed.CopyTo(_pressed, 0);
        other._released.CopyTo(_released, 0);
        other._axes.CopyTo(_axes, 0);
    }
}
