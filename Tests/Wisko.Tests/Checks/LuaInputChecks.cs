using Wisko.Engine.Scripting;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Input additions (Lua &amp; GUI Expansion V1): actions bound to keys, mouse buttons and controller inputs, controllers
/// (buttons, axes, sticks, dead zone), typed text, keyboard-layout key labels and the cursor. Controllers and keyboard
/// layouts are SIMULATED here (the input snapshot is filled by the test, as the window's sampler fills it); no physical
/// controller or AZERTY keyboard is involved.
/// </summary>
internal static class LuaInputChecks
{
    public static void Run(TestReport report)
    {
        var log = new List<string>();
        var camera = new StubCamera();
        using var lua = new LuaScriptRuntime(new LuaScriptRuntimeOptions { Log = m => log.Add($"{m.Kind}: {m.Text}"), Camera = camera });
        var input = new ScriptInputState();

        void Frame()
        {
            lua.SetInput(input);
            lua.UpdateApiSystems(1 / 60d, 1 / 60d);
        }

        string Prints() => string.Join(" | ", log.Where(l => l.StartsWith("Print: ", StringComparison.Ordinal)).Select(l => l[7..]));

        Frame();
        var script = lua.LoadString("""
            Input.BindAction("Jump", { "Space", "Gamepad:A" })
            Input.BindAction("Forward", { "W", "Gamepad:LeftY+" })
            Input.AddBinding("Forward", "Up")
            Input.BindAction("Fire", { "Mouse:Left", "Gamepad:RightTrigger" })
            print(table.concat(Input.GetActionBindings("Forward"), ","), table.concat(Input.GetActionNames(), ","))
            function Update()
              print(Input.IsActionDown("Jump"), Input.IsActionPressed("Jump"), Input.IsActionReleased("Jump"),
                string.format("%.2f", Input.GetActionValue("Forward")), string.format("%.2f", Input.GetActionAxis("Back", "Forward")))
            end
            """, "Actions.lua");
        report.Check("Input actions: bindings are stored in canonical spelling and listed",
            script.Fault is null && Prints() == "W,Gamepad:LeftY+,Up\tFire,Forward,Jump", Prints() + script.Fault);

        // Frame 1: Space goes down.
        log.Clear();
        input.SetKey(KeyIndex("Space"), true, true, false);
        Frame();
        lua.RunUpdate(script);
        var frame1 = Prints();
        // Frame 2: still held (no edge).
        log.Clear();
        input.SetKey(KeyIndex("Space"), true, false, false);
        Frame();
        lua.RunUpdate(script);
        var frame2 = Prints();
        // Frame 3: released.
        log.Clear();
        input.SetKey(KeyIndex("Space"), false, false, true);
        Frame();
        lua.RunUpdate(script);
        var frame3 = Prints();
        report.Check("Input actions: down / pressed / released follow the bound key across frames (pressed and released for one frame each)",
            frame1.StartsWith("true\ttrue\tfalse", StringComparison.Ordinal) && frame2.StartsWith("true\tfalse\tfalse", StringComparison.Ordinal)
            && frame3.StartsWith("false\tfalse\ttrue", StringComparison.Ordinal), $"{frame1} / {frame2} / {frame3}");

        // A simulated controller: A held, left stick pushed up 0.6 (dead zone 0.2 → 0.5), right trigger 0.9.
        var buttons = new bool[15];
        buttons[(int)Engine.Scripting.Api.Modules.GamepadButton.A] = true;
        var axes = new float[] { 0.1f, 0.6f, 0f, 0f, 0f, 0.9f };
        input.Gamepads[0].Set(true, "Simulated Pad", buttons, axes);
        log.Clear();
        Frame();
        lua.RunUpdate(script);
        var padFrame = Prints();
        report.Check("Input actions: a simulated controller drives actions (button A → Jump; stick up 0.6 past a 0.2 dead zone → Forward 0.50)",
            padFrame == "true\ttrue\tfalse\t0.50\t0.50", padFrame);

        log.Clear();
        var pad = lua.LoadString("""
            print(Input.IsGamepadConnected(), Input.IsGamepadConnected(2), Input.GetGamepadName(), Input.GetGamepadName(2), #Input.GetGamepads())
            print(Input.IsGamepadButtonDown("A"), Input.IsGamepadButtonDown("B"), string.format("%.2f %.2f", Input.GetGamepadAxis("LeftX"), Input.GetGamepadAxis("LeftY")))
            local stick = Input.GetGamepadStick("Left")
            print(string.format("%.3f %.3f", stick.x, stick.y), string.format("%.3f", Input.GetGamepadAxis("RightTrigger")))
            Input.SetGamepadDeadZone(0)
            print(string.format("%.2f", Input.GetGamepadAxis("LeftX")), Input.GetGamepadDeadZone())
            Input.SetGamepadDeadZone(0.2)
            print(pcall(Input.IsGamepadButtonDown, "Q"))
            print(pcall(Input.IsGamepadConnected, 5))
            """, "Pad.lua");
        var padText = Prints();
        report.Check("Input controllers: connection, name, buttons, axes with dead zone, round stick dead zone, trigger 0..1",
            pad.Fault is null && padText.StartsWith("true\tfalse\tSimulated Pad\tnil\t1 | true\tfalse\t0.00 0.50 | 0.084 0.503\t0.875 | 0.10\t0.0", StringComparison.Ordinal),
            padText + pad.Fault);
        report.Check("Input controllers: an unknown button name and a slot outside 1..4 are errors",
            padText.Contains("must be one of \"A\", \"B\"", StringComparison.Ordinal) && padText.Contains("from 1 to 4", StringComparison.Ordinal), padText);

        // Text and labels (the layout is simulated: W is labelled Z as on AZERTY).
        input.TextInput = "zé!";
        input.KeyLabel = name => name == "W" ? "Z" : name == "Q" ? "A" : null;
        log.Clear();
        Frame();
        var text = lua.LoadString("""
            print(Input.GetTextInput(), Input.GetKeyLabel("W"), Input.GetKeyLabel("q"), Input.GetKeyLabel("Space"))
            print(pcall(Input.GetKeyLabel, "Nope"))
            """, "Text.lua");
        var textPrints = Prints();
        report.Check("Input text: typed characters arrive as text; key labels follow the (simulated AZERTY) layout; non-printing keys give their name",
            text.Fault is null && textPrints.StartsWith("zé!\tZ\tA\tSpace | false\t", StringComparison.Ordinal) && textPrints.Contains("unknown key name", StringComparison.Ordinal), textPrints);
        input.ClearKeys();
        report.Check("Input text: while a GUI TextBox has the keyboard (ClearKeys), scripts see no typed text", input.TextInput.Length == 0);

        // Bad bindings.
        log.Clear();
        var bad = lua.LoadString("""
            print(pcall(Input.BindAction, "X", { "Nope" }))
            print(pcall(Input.BindAction, "X", { "Gamepad:LeftY" }))
            print(pcall(Input.BindAction, "X", { "Gamepad:LeftTrigger-" }))
            print(pcall(Input.BindAction, "", { "W" }))
            print(Input.IsActionDown("Unbound"), Input.IsActionDown("Unbound"))
            """, "Bad.lua");
        var badPrints = Prints();
        report.Check("Input actions: unknown bindings, a stick without a direction, a trigger backwards and an empty name are errors that say why",
            badPrints.Contains("unknown binding \"Nope\"", StringComparison.Ordinal) && badPrints.Contains("say which way", StringComparison.Ordinal)
            && badPrints.Contains("only goes one way", StringComparison.Ordinal) && badPrints.Contains("needs a name", StringComparison.Ordinal), badPrints);
        report.Check("Input actions: an action nobody bound answers false, with one warning (not one per call)",
            badPrints.EndsWith("false\tfalse", StringComparison.Ordinal) && log.Count(l => l.Contains("no action named \"Unbound\"", StringComparison.Ordinal)) == 1,
            string.Join(" | ", log));

        // The cursor.
        log.Clear();
        var cursor = lua.LoadString("""
            print(Input.GetCursorVisible())
            Input.SetCursorVisible(false)
            print(Input.GetCursorVisible())
            Input.SetCursorVisible(nil)
            print(Input.GetCursorVisible())
            Input.SetCursorVisible(true)
            """, "Cursor.lua");
        report.Check("Input cursor: SetCursorVisible reaches the view (false, nil = the game's own setting, true)",
            cursor.Fault is null && Prints() == "nil | false | nil" && camera.CursorVisible == true, Prints() + cursor.Fault);

        // The existing Input members are untouched.
        log.Clear();
        input.SetKey(KeyIndex("W"), true, true, false);
        Frame();
        var legacy = lua.LoadString("print(Input.IsKeyDown(\"W\"), Input.GetAxis(\"S\", \"W\"), type(Input.SetMouseLocked))", "Legacy.lua");
        report.Check("Input: the existing members still work beside the additions", legacy.Fault is null && Prints() == "true\t1\tfunction", Prints() + legacy.Fault);
    }

    private static int KeyIndex(string name) => ScriptInputState.TryGetKeyIndex(name, out var index) ? index : throw new ArgumentException(name);
}
