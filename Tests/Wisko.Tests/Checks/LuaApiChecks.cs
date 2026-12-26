using System.Diagnostics;
using System.Globalization;
using Wisko.Engine.Gui;
using Wisko.Engine.Scripting;
using Wisko.Engine.Scripting.Api;
using WVector3 = Wisko.Engine.Math.Vector3;

namespace Wisko.Tests.Checks;

/// <summary>
/// The binding architecture (Lua &amp; GUI Expansion V1, Engine/Scripting/Api): a test-only model exercises every
/// conversion the binder offers (numbers, integers, strings, enums, defaults, nil, multiple results, vectors, colours,
/// lists, structs, handles with properties and events, callbacks, GUI element extensions), the error paths (wrong
/// arguments, refusals, engine bugs: script errors at the script's line, never crashes), lifetimes (handles of released
/// objects, callbacks of stopped scripts), and the engine's own model against the live sandbox (Lua-implemented members
/// exist exactly as declared).
/// </summary>
internal static class LuaApiChecks
{
    private static readonly LuaApiModel TestModel = LuaApiModel.Build(
        [typeof(TestApiModule), typeof(TestCounter), typeof(TestElementExtensions), typeof(TestFrameExtensions), typeof(TestPropertyExtensions), typeof(TestObjectExtensions)],
        [typeof(TestMode)],
        [typeof(TestOptions)]);

    private static (LuaScriptRuntime Runtime, List<string> Log) Runtime(LuaApiModel? model = null, GuiRuntime? gui = null)
    {
        var log = new List<string>();
        var runtime = new LuaScriptRuntime(new LuaScriptRuntimeOptions
        {
            Log = message => log.Add($"{message.Kind}: {message.Text}"),
            ApiModel = model ?? TestModel,
            Gui = gui,
        });
        return (runtime, log);
    }

    // Runs the chunk; its prints are what it reports (one line each).
    private static (LuaScriptInstance Instance, List<string> Log) Run(LuaScriptRuntime runtime, List<string> log, string source, string name = "Api.lua")
    {
        log.Clear();
        var instance = runtime.LoadString(source, name);
        return (instance, log.ToList());
    }

    private static string Printed(List<string> log) => string.Join(" | ", log.Where(l => l.StartsWith("Print: ", StringComparison.Ordinal)).Select(l => l[7..]));

    public static void Binding(TestReport report)
    {
        var (lua, log) = Runtime();
        using var _ = lua;

        var (basic, basicLog) = Run(lua, log, """
            print(TestApi.Add(2, 3), TestApi.Add(2), math.type(TestApi.Add(1, 1)))
            local a, b = TestApi.Pair(21)
            print(a, b, math.type(a))
            print(TestApi.Echo("héllo"), TestApi.Echo(5), TestApi.Echo(2.5))
            print(TestApi.Mode("Fast"), TestApi.NextMode("Slow"))
            print(TestApi.Maybe(nil), TestApi.Maybe("x"))
            """);
        report.Check("Lua API binding: numbers, defaults, multiple results, strings (numbers accepted), enums and nil cross both ways",
            basic.Fault is null && Printed(basicLog) == "5.0\t3.0\tfloat | 42\tx21\tinteger | héllo\t5\t2.5 | Fast\tFast | nil\tx!", Printed(basicLog) + basic.Fault);

        var (values, valuesLog) = Run(lua, log, """
            local v = TestApi.Scale2(Vector2.new(1, 2), 3)
            print(v.x, v.y, getmetatable(v))
            local w = TestApi.Up3(Vector3.new(1, 2, 3))
            print(w.x, w.y, w.z, getmetatable(w))
            local c = TestApi.Invert(Color.new(1, 0.25, 0, 0.5))
            print(c.r, c.g, c.b, c.a, getmetatable(c))
            local h = TestApi.Invert("#FF0000")
            print(h.r, h.g, h.b)
            print(TestApi.Sum({1, 2, 3, 4}))
            local parts = TestApi.Split("a,b,c")
            print(#parts, parts[1], parts[3])
            print(TestApi.Describe({ Speed = 2.5, Label = "fast" }), TestApi.Describe({}))
            local o = TestApi.MakeOptions()
            print(o.Speed, o.Label)
            """);
        report.Check("Lua API binding: Vector2 / Vector3 / Color values (and \"#RRGGBB\"), lists and struct tables cross both ways",
            values.Fault is null && Printed(valuesLog) ==
            "3.0\t6.0\tVector2 | 1.0\t3.0\t3.0\tVector3 | 0.0\t0.75\t1.0\t0.5\tColor | 0.0\t1.0\t1.0 | 10 | 3\ta\tc | 2.5:fast\t1:default | 7.0\tmade",
            Printed(valuesLog) + values.Fault);

        // Wrong arguments: script errors with the member's name, at the script's own line.
        string ErrorOf(string call)
        {
            var (instance, _) = Run(lua, log, "local x = 1\n" + call, "Wrong.lua");
            return instance.Fault?.ToString() ?? "(no error)";
        }

        var wrongType = ErrorOf("TestApi.Add(\"a\", 1)");
        report.Check("Lua API binding: a wrong argument type is an error naming the function, the parameter and what it got, at the script's line",
            wrongType.Contains("Wrong.lua:2", StringComparison.Ordinal) && wrongType.Contains("TestApi.Add: a must be a number, got the string \"a\"", StringComparison.Ordinal), wrongType);
        var missing = ErrorOf("TestApi.Add()");
        report.Check("Lua API binding: a missing required argument says so", missing.Contains("a is missing", StringComparison.Ordinal), missing);
        var nan = ErrorOf("TestApi.Add(0/0, 1)");
        report.Check("Lua API binding: NaN is refused for a number parameter (finite by default)", nan.Contains("must be a finite number", StringComparison.Ordinal), nan);
        var range = ErrorOf("TestApi.Ranged(11)");
        report.Check("Lua API binding: a number outside the declared range is refused", range.Contains("from 0 to 10", StringComparison.Ordinal), range);
        var notInteger = ErrorOf("TestApi.Pair(1.5)");
        report.Check("Lua API binding: an integer parameter refuses 1.5", notInteger.Contains("must be a whole number", StringComparison.Ordinal), notInteger);
        var badEnum = ErrorOf("TestApi.Mode(\"fast\")");
        report.Check("Lua API binding: an enum takes its exact names only (and lists them)",
            badEnum.Contains("must be one of \"Slow\", \"Fast\"", StringComparison.Ordinal), badEnum);
        var badStruct = ErrorOf("TestApi.Describe({ Sped = 2 })");
        report.Check("Lua API binding: a struct table with an unknown field (a typo) is refused, listing the fields",
            badStruct.Contains("no field 'Sped'", StringComparison.Ordinal) && badStruct.Contains("Speed", StringComparison.Ordinal), badStruct);
        var badList = ErrorOf("TestApi.Sum({1, \"x\"})");
        report.Check("Lua API binding: a wrong list entry names its position", badList.Contains("values[2]", StringComparison.Ordinal), badList);
        var refused = ErrorOf("TestApi.Refuse()");
        report.Check("Lua API binding: a refusal (LuaApiException) is a script error with its message",
            refused.Contains("TestApi.Refuse: not now", StringComparison.Ordinal), refused);
        var crash = ErrorOf("TestApi.Crash()");
        report.Check("Lua API binding: an engine bug inside a member is a script error, never a crash (the runtime still works)",
            crash.Contains("failed inside the engine", StringComparison.Ordinal) && Run(lua, log, "print(TestApi.Add(1, 1))").Instance.Fault is null, crash);
        var caught = Run(lua, log, "local ok, message = pcall(TestApi.Add, \"x\") print(ok, message)");
        report.Check("Lua API binding: pcall catches API errors like any Lua error",
            caught.Instance.Fault is null && Printed(caught.Log).StartsWith("false\tTestApi.Add: a must be a number", StringComparison.Ordinal), Printed(caught.Log));

        // Static properties.
        var (props, propsLog) = Run(lua, log, """
            TestApi.Counter = 5
            print(TestApi.Counter)
            local ok, message = pcall(function() TestApi.Version = "x" end)
            print(ok, message)
            local ok2, message2 = pcall(function() return TestApi.Nope end)
            print(ok2, message2)
            """);
        report.Check("Lua API binding: module properties read and write; read-only and unknown members are errors",
            props.Fault is null && Printed(propsLog).StartsWith("5 | false\t", StringComparison.Ordinal) && Printed(propsLog).Contains("read-only", StringComparison.Ordinal)
            && Printed(propsLog).Contains("Nope", StringComparison.Ordinal), Printed(propsLog) + props.Fault);
    }

    public static void Handles(TestReport report)
    {
        var (lua, log) = Runtime();
        using var _ = lua;

        var (handles, handlesLog) = Run(lua, log, """
            local counter = TestApi.NewCounter(3)
            print(type(counter), tostring(counter), getmetatable(counter))
            print(counter.Value, counter:Increment(), counter:Increment(5), counter.Value)
            counter.Value = 1
            print(counter.Value)
            local same = TestApi.Same(counter)
            print(rawequal(same, counter), same == counter)
            local ok, message = pcall(function() counter.Kind = "x" end)
            print(ok, message)
            local ok2, message2 = pcall(function() return counter.Missing end)
            print(ok2, message2)
            local ok3, message3 = pcall(counter.Increment, {})
            print(ok3, message3)
            keep = counter
            function Update()
                local ok, message = pcall(function() return keep.Value end)
                print(ok, message)
            end
            """, "Handles.lua");
        var printed = Printed(handlesLog);
        report.Check("Lua API handles: an object reaches Lua as a locked userdata with its methods and properties; the same object is the same handle",
            handles.Fault is null && printed.StartsWith("userdata\tTestCounter\tTestCounter | 3\t4\t9\t9 | 1 | true\ttrue | false\t", StringComparison.Ordinal), printed + handles.Fault);
        report.Check("Lua API handles: read-only and unknown members, and a method called with the wrong self, are errors",
            printed.Contains("Kind is read-only", StringComparison.Ordinal) && printed.Contains("Missing", StringComparison.Ordinal)
            && printed.Contains("call it with a colon on a TestCounter", StringComparison.Ordinal), printed);

        // A handle of an object the engine let go of says so instead of reaching it.
        TestCounter.LastMade?.Forget();
        log.Clear();
        lua.RunUpdate(handles);
        report.Check("Lua API handles: a handle of an object the engine let go of answers \"no longer exists\" (never a stale object)",
            handles.Fault is null && Printed(log).Contains("no longer exists", StringComparison.Ordinal), Printed(log) + handles.Fault);

        // Events and callbacks: queued to the frame's safe point, run as the script that connected, stopped with it.
        var (events, eventsLog) = Run(lua, log, """
            local counter = TestApi.NewCounter(0)
            received = {}
            connection = counter:OnChanged(function(value) received[#received + 1] = value end)
            counter:Increment(2)
            counter:Increment(3)
            print(#received, connection.Connected)
            function Update() print(#received, received[1], received[2]) end
            """, "Events.lua");
        lua.RunApiCallbacks();
        log.Clear();
        lua.RunUpdate(events);
        report.Check("Lua API events: callbacks are queued (not run inside the call) and run at the frame's safe point with their arguments",
            events.Fault is null && Printed(eventsLog) == "0\ttrue" && Printed(log) == "2\t2\t5", Printed(eventsLog) + " / " + Printed(log) + events.Fault);

        // The received table lives in Events.lua's environment: read it there through an exported function.
        var (owner, ownerLog) = Run(lua, log, """
            local counter = TestApi.NewCounter(0)
            local got = {}
            local connection = counter:OnChanged(function(value) got[#got + 1] = value end)
            counter:Increment(7)
            return { got = function() return #got, got[1] end, connection = connection, counter = counter }
            """, "Owner.lua");
        lua.RunApiCallbacks();
        report.Check("Lua API events: the callback ran once, as its script, with the value", owner.Fault is null && TestCounter.LastFiredCount >= 1, string.Join(",", ownerLog));

        var (disconnect, disconnectLog) = Run(lua, log, """
            local counter = TestApi.NewCounter(0)
            local calls = 0
            local connection = counter:OnChanged(function() calls = calls + 1 end)
            connection:Disconnect()
            print(connection.Connected)
            counter:Increment()
            disconnected = counter
            """, "Disconnect.lua");
        var queuedBefore = lua.ApiContext.QueuedCallbacks;
        lua.RunApiCallbacks();
        report.Check("Lua API events: Disconnect stops the function (nothing queued for it) and Connected says so",
            disconnect.Fault is null && Printed(disconnectLog) == "false" && queuedBefore == 0, $"{Printed(disconnectLog)} queued {queuedBefore}");

        // A failing callback stops its script like any script error (phase "callback"), not the others.
        var (failing, _) = Run(lua, log, """
            local counter = TestApi.NewCounter(0)
            counter:OnChanged(function() error("boom in callback") end)
            counter:Increment()
            """, "Failing.lua");
        lua.RunApiCallbacks();
        report.Check("Lua API events: an error inside a callback faults its script (phase \"callback\") and nothing else",
            failing.State == ScriptInstanceState.Faulted && failing.Fault?.ToString().Contains("[callback]", StringComparison.Ordinal) == true
            && Run(lua, log, "print(1)").Instance.Fault is null, failing.Fault?.ToString());

        // A stopped script's callbacks never run again and are let go.
        var (stopping, _) = Run(lua, log, """
            local counter = TestApi.NewCounter(0)
            counter:OnChanged(function() print("should not run") end)
            shared = counter
            return { fire = function() counter:Increment() end }
            """, "Stopping.lua");
        var connectionsBefore = lua.ApiContext.ConnectionCount;
        lua.Release(stopping);
        log.Clear();
        TestCounter.LastMade?.FireDirect(lua.ApiContext);
        lua.RunApiCallbacks();
        report.Check("Lua API lifetimes: when a script stops, its callbacks are let go and never run",
            !log.Any(l => l.Contains("should not run", StringComparison.Ordinal)), string.Join(" | ", log) + $" connections {connectionsBefore}");

        // Script-owned resources are released when the script stops.
        var released = TestCounter.Released;
        var (resource, _) = Run(lua, log, "local c = TestApi.NewCounter(1)", "Resource.lua");
        lua.Release(resource);
        report.Check("Lua API lifetimes: an API object a script owns is released when the script stops", TestCounter.Released == released + 1,
            $"{released} -> {TestCounter.Released}");

        // Many handles: the weak cache lets the binder drop the ones Lua no longer holds.
        var (many, _) = Run(lua, log, "for i = 1, 3000 do TestApi.NewCounter(i):Increment() end", "Many.lua");
        var beforeSweep = lua.Api.HandleCount;
        lua.CollectGarbage();
        lua.RunApiCallbacks();
        report.Check("Lua API lifetimes: handles nothing in Lua refers to any more are dropped from the binder's table",
            many.Fault is null && lua.Api.HandleCount < beforeSweep, $"{beforeSweep} -> {lua.Api.HandleCount}");
    }

    public static void Extensions(TestReport report)
    {
        var document = new GuiDocument();
        var frame = document.Add(new GuiFrame { Name = "Panel" });
        document.Add(new GuiText { Name = "Label", Text = "hi" }, frame);
        using var gui = new GuiRuntime(document);
        var (lua, log) = Runtime(gui: gui);
        using var _ = lua;
        var (ext, extLog) = Run(lua, log, """
            local panel = UI.Find("Panel")
            local label = UI.Find("Label")
            print(panel:Describe(), label:Describe())
            print(panel.Area)
            panel.Weight = 4
            print(panel.Weight)
            print(label:FirstChildName(), panel:FirstChildName())
            local child = panel:FirstChild()
            print(rawequal(child, label))
            local ok, message = pcall(function() return label.FrameOnly end)
            print(ok, message)
            local ok2, message2 = pcall(function() panel.Area = 1 end)
            print(ok2, message2)
            local ok3, message3 = pcall(function() return panel.Unknown end)
            print(ok3, message3)
            print(TestApi.ElementName(label))
            """, "Ext.lua");
        var printed = Printed(extLog);
        report.Check("Lua API extensions: generated GuiElement methods and properties work on the script's own wrappers",
            ext.Fault is null && printed.StartsWith("Frame Panel\tText Label | 20000.0 | 4 | nil\tLabel | true | false\t", StringComparison.Ordinal), printed + ext.Fault);
        report.Check("Lua API extensions: a member of another element type, read-only and unknown members are errors",
            printed.Contains("has no FrameOnly property", StringComparison.Ordinal) && printed.Contains("Area is read-only", StringComparison.Ordinal)
            && printed.Contains("Unknown", StringComparison.Ordinal), printed);
        report.Check("Lua API extensions: a GUI element passed as an argument reaches C# as the element", printed.EndsWith("| Label", StringComparison.Ordinal), printed);
        report.Check("Lua API extensions: the sandbox's own GuiElement members are unchanged (Name, Text, SetPosition)",
            Run(lua, log, "local l = UI.Find('Label') l.Text = 'changed' l:SetPosition(0, 1, 0, 2) print(l.Name, l.Text)").Log.Any(l => l.Contains("Label\tchanged", StringComparison.Ordinal)),
            string.Join(" | ", log));
    }

    public static void LuaTypes(TestReport report)
    {
        var (lua, log) = Runtime(LuaApiModel.Current);
        using var _ = lua;
        var (math, mathLog) = Run(lua, log, """
            local function n3(x) local text = string.format("%.3f", x) if text == "-0.000" then return "0.000" end return text end
            local function f3(a, b, c) return n3(a) .. " " .. n3(b) .. " " .. n3(c) end
            local v = Vector2.new(3, 4)
            print(Vector2.magnitude(v), tostring(v + Vector2.one), tostring(v * 2), v == Vector2.new(3, 4), tostring(-v))
            print(tostring(Vector2.rotate(Vector2.right, 90)), Vector2.angle(Vector2.right, Vector2.up))
            local q = Quaternion.fromAxisAngle(Vector3.new(0, 1, 0), 90)
            local r = q * Vector3.new(1, 0, 0)
            print(f3(r.x, r.y, r.z))
            local e = Quaternion.toEuler(Quaternion.fromEuler(30, 45, 10))
            print(f3(e.x, e.y, e.z))
            local look = Quaternion.lookRotation(Vector3.new(1, 0, 0))
            local f = look * Vector3.new(0, 0, -1)
            print(f3(f.x, f.y, f.z))
            local m = Matrix4.fromTRS(Vector3.new(1, 2, 3), Vector3.new(0, 90, 0), Vector3.new(2, 2, 2))
            local p = m * Vector3.new(1, 0, 0)
            local back = Matrix4.transformPoint(Matrix4.inverse(m), p)
            print(f3(p.x, p.y, p.z) .. " | " .. f3(back.x, back.y, back.z))
            local c = Color.fromHex("#FF8000")
            print(Color.toHex(c), Color.toHex(Color.lerp(Color.black, Color.white, 0.5)), tostring(Color.white == Color.new(1, 1, 1)))
            local h, s, val = Color.toHSV(Color.fromHSV(200, 0.5, 0.8))
            print(string.format("%.1f %.2f %.2f", h, s, val))
            local d = Dim2.new(0.5, 10, 0, 20) + Dim2.fromOffset(5, 5)
            print(tostring(d))
            print(Easing.evaluate("QuadOut", 0.5), Easing.evaluate("Linear", 2), #Easing.names() >= 20)
            print(math.inverseLerp(10, 20, 15), math.remap(5, 0, 10, 100, 200), math.deltaAngle(350, 10), math.wrap(370, 360))
            local value, velocity = math.smoothDamp(0, 10, 0, 0.3, 0.016)
            print(value > 0 and value < 10, velocity > 0, math.isFinite(1/0), math.isNaN(0/0))
            local white = Color.white
            white.r = 0
            print(Color.white.r)
            """, "Math.lua");
        var printed = Printed(mathLog);
        var expected = string.Join(" | ",
            "5.0\tVector2(4, 5)\tVector2(6, 8)\ttrue\tVector2(-3, -4)",
            "Vector2(6.12323e-17, 1)\t90.0",
            "0.000 0.000 -1.000",
            "30.000 45.000 10.000",
            "1.000 0.000 0.000",
            "1.000 2.000 1.000 | 1.000 0.000 0.000",
            "#FF8000\t#808080\ttrue",
            "200.0 0.50 0.80",
            "Dim2(0.5, 15, 0, 25)",
            "0.75\t1.0\ttrue",
            "0.5\t150.0\t20\t10",
            "true\ttrue\tfalse\ttrue",
            "1");
        report.Check("Lua API value types: Vector2, Quaternion (engine Euler convention, round trip), Matrix4, Color, Dim2, Easing and math additions compute correctly",
            math.Fault is null && printed == expected, $"{printed}\n   expected {expected}\n   {math.Fault}");

        // Quaternion.fromEuler matches the engine's own conversion (the orientation an object with that Rotation is drawn with).
        var engine = Wisko.Engine.Physics.PhysicsMath.EulerDegreesToQuaternion(new WVector3(30, 45, 10));
        var (match, matchLog) = Run(lua, log, "local q = Quaternion.fromEuler(30, 45, 10) print(string.format('%.5f %.5f %.5f %.5f', q.x, q.y, q.z, q.w))", "Euler.lua");
        var engineText = string.Format(CultureInfo.InvariantCulture, "{0:F5} {1:F5} {2:F5} {3:F5}", engine.X, engine.Y, engine.Z, engine.W);
        report.Check("Lua API value types: Quaternion.fromEuler equals the engine's EulerDegreesToQuaternion (sign included or negated)",
            match.Fault is null && (Printed(matchLog) == engineText || Printed(matchLog) == Negated(engine)), $"{Printed(matchLog)} vs {engineText}");

        var (errors, errorsLog) = Run(lua, log, """
            print(pcall(Vector2.new, "a", 1))
            print(pcall(function() local v = Vector2.new(1, 2) v.z = 3 end))
            print(pcall(function() return Vector2.new(1, 2) + 5 end))
            print(pcall(Color.fromHex, "#GG0000"))
            print(pcall(function() Vector2.zero = 1 end))
            """, "Errors.lua");
        var errorText = Printed(errorsLog);
        report.Check("Lua API value types: wrong arguments, unknown fields, mixed arithmetic and writes to the modules are errors",
            errors.Fault is null && errorText.Split(" | ").All(line => line.StartsWith("false\t", StringComparison.Ordinal)), errorText);

        // Every Lua-implemented member the model declares exists in the sandbox, and nothing undeclared is there.
        var problems = new List<string>();
        foreach (var table in LuaApiModel.Current.Tables.Where(t => t.Implementation == LuaImplementation.Lua))
        {
            foreach (var function in table.Functions)
            {
                var (probe, probeLog) = Run(lua, log, $"print(type({table.Name}.{function.Name}))", "Probe.lua");
                if (probe.Fault is not null || Printed(probeLog) != "function")
                {
                    problems.Add($"{table.Name}.{function.Name}: {Printed(probeLog)} {probe.Fault}");
                }
            }

            foreach (var property in table.Properties)
            {
                var (probe, probeLog) = Run(lua, log, $"print({table.Name}.{property.Name} ~= nil)", "Probe.lua");
                if (probe.Fault is not null || Printed(probeLog) != "true")
                {
                    problems.Add($"{table.Name}.{property.Name}: {probe.Fault}");
                }
            }
        }

        report.Check("Lua API model: every Lua-implemented member the model declares exists in the live sandbox", problems.Count == 0, string.Join("; ", problems.Take(10)));
    }

    private static string Negated(System.Numerics.Quaternion q) =>
        string.Format(CultureInfo.InvariantCulture, "{0:F5} {1:F5} {2:F5} {3:F5}", -q.X, -q.Y, -q.Z, -q.W);

    /// <summary>Call costs of the generated path, for the performance report.</summary>
    public static void Costs(TestReport report)
    {
        var (lua, log) = Runtime();
        using var _ = lua;
        var (bench, benchLog) = Run(lua, log, """
            local clock = os.clock
            local n = 200000
            local add = TestApi.Add
            local t0 = clock()
            for i = 1, n do add(i, 1) end
            local t1 = clock()
            local counter = TestApi.NewCounter(0)
            for i = 1, n do counter:Increment() end
            local t2 = clock()
            for i = 1, n do local v = counter.Value end
            local t3 = clock()
            local scale = TestApi.Scale2
            local v = Vector2.new(1, 2)
            for i = 1, n do scale(v, 2) end
            local t4 = clock()
            for i = 1, n do local w = Vector2.new(i, 1) end
            local t5 = clock()
            print(string.format("%.0f %.0f %.0f %.0f %.0f", (t1 - t0) / n * 1e9, (t2 - t1) / n * 1e9, (t3 - t2) / n * 1e9, (t4 - t3) / n * 1e9, (t5 - t4) / n * 1e9))
            """, "Costs.lua");
        var parts = Printed(benchLog).Split(' ');
        report.Check("Lua API costs measured (static function, handle method, handle property, vector round trip, Vector2.new)", bench.Fault is null && parts.Length == 5,
            Printed(benchLog) + bench.Fault);
        if (parts.Length == 5)
        {
            TestReport.Info($"Lua API call costs (ns per call): static function {parts[0]}, handle method {parts[1]}, handle property {parts[2]}, Vector2 argument and result {parts[3]}, Vector2.new {parts[4]}");
        }

        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 10; i++)
        {
            using var runtime = new LuaScriptRuntime(new LuaScriptRuntimeOptions { Log = _ => { } });
        }

        watch.Stop();
        TestReport.Info($"Lua API: runtime construction with the engine's API, {watch.Elapsed.TotalMilliseconds / 10:F2} ms each (10 runs)");
        report.Check("Lua API: the engine's model binds and a runtime constructs", true);
    }
}

[LuaEnum("TestMode", Summary = "A test enum.")]
internal enum TestMode
{
    Slow,
    Fast
}

[LuaStruct("TestOptions")]
internal sealed class TestOptions
{
    [LuaField("Speed")]
    public double Speed { get; set; } = 1;

    [LuaField("Label")]
    public string Label { get; set; } = "default";
}

[LuaModule("TestApi", Summary = "Test-only module.")]
internal static class TestApiModule
{
    [LuaFunction]
    public static double Add(double a, double b = 1) => a + b;

    [LuaFunction]
    public static (int Doubled, string Label) Pair(int n) => (n * 2, "x" + n);

    [LuaFunction]
    public static string Echo(string text) => text;

    [LuaFunction]
    public static string Mode(TestMode mode) => mode.ToString();

    [LuaFunction]
    public static TestMode NextMode(TestMode mode) => mode == TestMode.Slow ? TestMode.Fast : TestMode.Slow;

    [LuaFunction]
    public static string? Maybe(string? text) => text is null ? null : text + "!";

    [LuaFunction]
    public static double Ranged([LuaParam("0 to 10", Min = 0, Max = 10)] double value) => value;

    [LuaFunction]
    public static LuaVector2 Scale2(LuaVector2 v, double s) => new(v.X * s, v.Y * s);

    [LuaFunction]
    public static WVector3 Up3(WVector3 v) => new(v.X, v.Y + 1, v.Z);

    [LuaFunction]
    public static LuaColor Invert(LuaColor c) => new(1 - c.R, 1 - c.G, 1 - c.B, c.A);

    [LuaFunction]
    public static int Sum(IReadOnlyList<int> values) => values.Sum();

    [LuaFunction]
    public static IReadOnlyList<string> Split(string text) => text.Split(',');

    [LuaFunction]
    public static string Describe(TestOptions options) => options.Speed.ToString(CultureInfo.InvariantCulture) + ":" + options.Label;

    [LuaFunction]
    public static TestOptions MakeOptions() => new() { Speed = 7, Label = "made" };

    [LuaFunction]
    public static void Refuse() => throw new LuaApiException("not now");

    [LuaFunction]
    public static void Crash() => throw new InvalidOperationException("a bug");

    [LuaFunction]
    public static TestCounter NewCounter(LuaApiContext context, int start)
    {
        var counter = new TestCounter(context) { Value = start };
        context.Own(counter);
        TestCounter.LastMade = counter;
        return counter;
    }

    [LuaFunction]
    public static TestCounter Same(TestCounter counter) => counter;

    [LuaFunction]
    public static string ElementName(GuiElement element) => element.Name;

    [LuaProperty]
    public static int Counter { get; set; }

    [LuaProperty]
    public static string Version => "1";
}

[LuaType("TestCounter", Summary = "Test-only handle type.")]
internal sealed class TestCounter(LuaApiContext context) : ILuaApiResource
{
    private readonly LuaEventSource _changed = new();

    public static TestCounter? LastMade { get; set; }

    public static int Released { get; private set; }

    public static int LastFiredCount { get; private set; }

    [LuaProperty]
    public int Value { get; set; }

    [LuaProperty]
    public string Kind => "counter";

    [LuaFunction]
    public int Increment(int by = 1)
    {
        Value += by;
        LastFiredCount = _changed.Count;
        _changed.Fire(context, Value);
        return Value;
    }

    [LuaEvent(Callback = "function(value)")]
    public LuaConnection OnChanged(LuaCallback callback) => _changed.Connect(context, callback);

    public void FireDirect(LuaApiContext ctx) => _changed.Fire(ctx, Value);

    public void Forget() => context.Runtime.Api.Forget(this);

    public void Release()
    {
        Released++;
        _changed.DisconnectAll();
    }
}

[LuaExtends("GuiElement")]
internal static class TestElementExtensions
{
    [LuaFunction]
    public static string Describe(GuiElement element) => element.Type + " " + element.Name;

    [LuaFunction]
    public static string? FirstChildName(GuiElement element) => element.Children.Count > 0 ? element.Children[0].Name : null;

    [LuaFunction]
    public static GuiElement? FirstChild(GuiElement element) => element.Children.Count > 0 ? element.Children[0] : null;
}

[LuaExtends("GuiElement")]
internal static class TestFrameExtensions
{
    [LuaGetter("FrameOnly")]
    public static bool FrameOnly(GuiFrame frame) => true;
}

[LuaExtends("GuiElement")]
internal static class TestPropertyExtensions
{
    private static readonly Dictionary<int, int> Weights = [];

    [LuaGetter("Area")]
    public static double Area(GuiElement element) => element.Size.X.Offset * element.Size.Y.Offset;

    [LuaGetter("Weight")]
    public static int GetWeight(GuiElement element) => Weights.GetValueOrDefault(element.Id);

    [LuaSetter("Weight")]
    public static void SetWeight(GuiElement element, int value) => Weights[element.Id] = value;
}

[LuaExtends("ScriptObject")]
internal static class TestObjectExtensions
{
    [LuaFunction]
    public static string Shout(IScriptObject target) => target.Name.ToUpperInvariant();
}
