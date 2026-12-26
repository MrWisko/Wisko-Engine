using Wisko.Engine.Scripting;
using OpenTK.Windowing.GraphicsLibraryFramework;
using GlfwMouseButton = OpenTK.Windowing.GraphicsLibraryFramework.MouseButton;

namespace Wisko.Engine.Input;

/// <summary>
/// Fills a <see cref="ScriptInputState"/> from the window's keyboard and mouse state for one frame. The platform key
/// codes stay here; scripts only ever see the engine's key and button names.
/// </summary>
internal static class ScriptInputSampler
{
    // Indexed like ScriptInputState.KeyNames / MouseButtonNames.
    private static readonly Keys[] KeyCodes = ScriptInputState.KeyNames.Select(ToKey).ToArray();
    private static readonly GlfwMouseButton[] MouseButtonCodes = ScriptInputState.MouseButtonNames.Select(ToMouseButton).ToArray();

    private static readonly Func<string, string?> KeyLabelOf = LabelOf;

    // Scratch for one controller's state (the main thread samples; one frame at a time).
    private static readonly bool[] Buttons = new bool[15];
    private static readonly float[] Axes = new float[6];

    public static void Sample(KeyboardState keyboard, MouseState mouse, ScriptInputState state, IReadOnlyList<char> text)
    {
        state.TextInput = text.Count == 0 ? string.Empty : new string(text.ToArray());
        state.KeyLabel = KeyLabelOf;
        SampleGamepads(state);

        for (var i = 0; i < KeyCodes.Length; i++)
        {
            var key = KeyCodes[i];
            state.SetKey(i, keyboard.IsKeyDown(key), keyboard.IsKeyPressed(key), keyboard.IsKeyReleased(key));
        }

        for (var i = 0; i < MouseButtonCodes.Length; i++)
        {
            var button = MouseButtonCodes[i];
            state.SetMouseButton(i, mouse.IsButtonDown(button), mouse.IsButtonPressed(button), mouse.IsButtonReleased(button));
        }

        state.MouseX = mouse.X;
        state.MouseY = mouse.Y;
        state.MouseDeltaX = mouse.Delta.X;
        state.MouseDeltaY = mouse.Delta.Y;
        state.ScrollDelta = mouse.ScrollDelta.Y;
    }

    // Controllers GLFW knows as gamepads (its mapping database), in joystick order: the first four fill the four slots.
    private static unsafe void SampleGamepads(ScriptInputState state)
    {
        var slot = 0;
        for (var joystick = 0; joystick <= 15 && slot < state.Gamepads.Count; joystick++)
        {
            if (!GLFW.JoystickPresent(joystick) || !GLFW.JoystickIsGamepad(joystick) || !GLFW.GetGamepadState(joystick, out var pad))
            {
                continue;
            }

            for (var i = 0; i < Buttons.Length; i++)
            {
                Buttons[i] = pad.Buttons[i] != 0;
            }

            // GLFW: stick y down positive, triggers -1 (released) to 1. Scripts: y up positive, triggers 0 to 1.
            Axes[0] = pad.Axes[0];
            Axes[1] = -pad.Axes[1];
            Axes[2] = pad.Axes[2];
            Axes[3] = -pad.Axes[3];
            Axes[4] = (pad.Axes[4] + 1f) * 0.5f;
            Axes[5] = (pad.Axes[5] + 1f) * 0.5f;
            state.Gamepads[slot].Set(true, GLFW.GetGamepadName(joystick) ?? "Gamepad", Buttons, Axes);
            slot++;
        }

        for (; slot < state.Gamepads.Count; slot++)
        {
            state.Gamepads[slot].Set(false, string.Empty, [], []);
        }
    }

    // The layout's label for a physical key ("W" → "Z" on AZERTY); null for keys GLFW gives no name (Space, F1...).
    private static string? LabelOf(string keyName)
    {
        if (!ScriptInputState.TryGetKeyIndex(keyName, out var index))
        {
            return null;
        }

        var label = GLFW.GetKeyName(KeyCodes[index], 0);
        return string.IsNullOrEmpty(label) ? null : label.ToUpperInvariant();
    }

    // "A".."Z" and named keys match OpenTK's names; digits are D0..D9 there.
    private static Keys ToKey(string name) =>
        Enum.Parse<Keys>(name.Length == 1 && char.IsAsciiDigit(name[0]) ? "D" + name : name);

    private static GlfwMouseButton ToMouseButton(string name) => Enum.Parse<GlfwMouseButton>(name);
}
