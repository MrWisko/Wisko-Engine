using Wisko.Engine.Editor;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Lua &amp; GUI Expansion V1: every sandbox boundary WISKO-LUA-SECURITY-REPORT.md claims, tested in one place against a
/// real Play session (PlayModeController, as the editor runs scripts): the standard library surface, cross-script
/// tampering, value metatables, paths, non-finite numbers, object and subscription limits, runaway code and recovery.
/// </summary>
internal static class LuaSecurityChecks
{
    // The attacker: tries to change shared state, then reports what the sandbox let it do.
    private const string Attacker = """
        local function refused(f) return not pcall(f) end
        local function keys(t) local k = {} for n in pairs(t) do k[#k + 1] = n end table.sort(k) return table.concat(k, ",") end
        local frame = 0
        function Start()
          -- The standard library as scripts have it (WISKO-LUA-SECURITY-REPORT.md, "Standard library").
          chk("no_io", io == nil and loadfile == nil and dofile == nil)
          chk("os_surface", keys(os) == "clock,date,difftime,time")
          chk("debug_surface", keys(debug) == "traceback")
          chk("package_surface", keys(package) == "config,cpath,loaded,path,preload,searchers,searchpath" and package.cpath == "" and package.loadlib == nil)
          chk("no_string_dump", string.dump == nil)
          local f, message = load("\27LuaT\0")
          chk("no_binary_chunks", f == nil and tostring(message):find("binary") ~= nil)
          chk("collector_shared", refused(function() collectgarbage("stop") end) and type(collectgarbage("count")) == "number")
          chk("string_metatable_hidden", getmetatable("") == false)
          -- The exact surface, compared with the documented one by the C# side.
          print("SURFACE _G " .. keys(_G))
          for _, name in ipairs({ "string", "table", "utf8", "coroutine", "math", "os", "debug", "package" }) do
            print("SURFACE " .. name .. " " .. keys(_G[name]))
          end

          -- The engine's tables are read-only (assignment and setmetatable).
          chk("module_writes_refused", refused(function() Vector2.new = nil end) and refused(function() Tween.Create = nil end)
            and refused(function() setmetatable(Color, {}) end))

          -- Values' metatables are not reachable (a change there would reach every script).
          local element = UI.Create("Frame")
          local tween = Tween.Create(element, {}, { Alpha = 0.5 })
          local connection = element:OnDrag(function() end)
          chk("value_metatables_hidden", type(getmetatable(Vector2.new(1, 2))) ~= "table" and type(getmetatable(Color.new(1, 0, 0))) ~= "table"
            and type(getmetatable(element)) ~= "table" and type(getmetatable(tween)) ~= "table" and type(getmetatable(connection)) ~= "table"
            and type(getmetatable(Dim2.new(0, 1, 0, 1))) ~= "table")

          -- Paths: only project files, only through the engine.
          chk("image_paths", refused(function() UI.Create("Image").Image = "../../outside.png" end)
            and refused(function() UI.Create("Image").Image = "C:/Windows/win.ini" end))
          chk("save_slot_paths", refused(function() GameSave.Save("../other-project", { a = 1 }) end)
            and refused(function() GameSave.Save("C:/x", { a = 1 }) end))
          chk("require_paths", refused(function() require("../../outside") end) and refused(function() require("C:/outside") end))

          -- Numbers that are not finite never reach the engine.
          chk("nan_refused", refused(function() element.Alpha = 0 / 0 end) and refused(function() element.CornerRadius = math.huge end)
            and refused(function() element.ShadowOffset = Vector2.new(0 / 0, 1) end) and refused(function() Tween.Create(element, {}, { Alpha = 0 / 0 }) end)
            and refused(function() Tween.Create(element, { Time = 1 / 0 }, { Alpha = 1 }) end))

          -- Object and subscription limits.
          for i = 1, 256 do element:OnScroll(function() end) end
          chk("connection_limit", refused(function() element:OnScroll(function() end) end) and pcall(function() element:OnDrag(function() end) end))
          -- 10,000 tweens at once (each also counts against the script's 10,000 API objects); cancelled ones free their place.
          local tweens = { tween }
          for i = 2, 10000 do tweens[i] = Tween.Create(element, {}, { Alpha = 0.25 }) end
          chk("tween_limit", #tweens == 10000 and refused(function() Tween.Create(element, {}, { Alpha = 0.25 }) end))
          for i = 1, #tweens do tweens[i]:Cancel() end
          chk("cancelled_tweens_free_places", pcall(function() Tween.Create(element, {}, { Alpha = 0.25 }):Cancel() end))

          -- Handles of destroyed things fail cleanly.
          local doomed = UI.Create("Slider")
          local doomedTween = Tween.Create(doomed, { Time = 0.05 }, { Value = 1 })
          doomed:Destroy()
          chk("destroyed_element", refused(function() doomed.Value = 0.5 end) and refused(function() return doomed.MaxValue end))
          chk("destroyed_tween_target", pcall(function() doomedTween:Play() end))

          -- Deep recursion is an ordinary error.
          local function deep(n) return deep(n + 1) + 1 end
          local ok, why = pcall(deep, 1)
          chk("recursion_caught", not ok and tostring(why):find("stack overflow") ~= nil)

          -- Changing another script's API: rawset gets past __newindex, but only into this script's own tables.
          rawset(Vector2, "new", function() return "hijacked" end)
          rawset(Vector4, "new", function() return "hijacked" end)
          rawset(Quaternion, "identity", "hijacked")
          rawset(Matrix4, "identity", function() return "hijacked" end)
          rawset(Color, "new", function() return "hijacked" end)
          rawset(Dim2, "new", function() return "hijacked" end)
          rawset(Easing, "evaluate", function() return 9 end)
          rawset(Tween, "Create", function() return "hijacked" end)
          rawset(UI, "Create", function() return "hijacked" end)
          rawset(Input, "IsKeyDown", function() return "hijacked" end)
          math.sqrt = function() return 42 end
          string.upper = function() return "hijacked" end
          -- rawset does change this script's own tables (documented: it is not a boundary inside one script).
          chk("tamper_stays_local", UI.Create() == "hijacked" and math.sqrt(4) == 42)
        end
        function Update()
          frame = frame + 1
          if frame == 3 then
            -- A runaway loop: the instruction budget stops this script (the others carry on).
            while true do end
          end
        end
        """;

    // The other script: its API must be untouched by the attacker, and it keeps running after the attacker is stopped.
    private const string Victim = """
        local frame = 0
        function Update()
          frame = frame + 1
          if frame == 2 then
            chk("victim_vector2", tostring(Vector2.new(1, 2)) ~= "hijacked")
            chk("victim_vector4", tostring(Vector4.new(1, 2, 3, 4)) ~= "hijacked")
            chk("victim_quaternion", Quaternion.identity ~= "hijacked")
            chk("victim_matrix4", tostring(Matrix4.identity()) ~= "hijacked")
            chk("victim_color", tostring(Color.new(1, 0, 0)) ~= "hijacked")
            chk("victim_dim2", tostring(Dim2.new(0, 1, 0, 1)) ~= "hijacked")
            chk("victim_easing", Easing.evaluate("Linear", 0.5) == 0.5)
            chk("victim_tween", type(Tween.Create) == "function" and tostring(Tween.Create) ~= "hijacked")
            chk("victim_ui", UI.Create("Frame").Type == "Frame")
            chk("victim_input", Input.IsKeyDown("A") == false)
            chk("victim_math", math.sqrt(16) == 4)
            chk("victim_string", ("abc"):upper() == "ABC")
          end
          if frame == 8 then
            chk("victim_survives_runaway", true)
          end
        end
        """;

    public static void Boundaries(TestReport report, string dir)
    {
        var root = Path.Combine(dir, "Boundaries");
        WriteScript(root, "Attacker.lua", ChkFunction + Attacker);
        WriteScript(root, "Victim.lua", ChkFunction + Victim);
        var workspace = new Workspace();
        workspace.AddPart(MakePart("Attacker", new Vector3(0, 3, 0), new Vector3(1, 1, 1), true, "Assets/Scripts/Attacker.lua"));
        workspace.AddPart(MakePart("Victim", new Vector3(5, 3, 0), new Vector3(1, 1, 1), true, "Assets/Scripts/Victim.lua"));
        var log = new OutputLog();
        var faults = new List<PlayScriptFault>();
        var play = StartPlay(root, workspace, new GuiDocument(), log, faults);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Step(play, 10, faults);
        var seconds = clock.Elapsed.TotalSeconds;
        AssertLuaChecks(report, "Lua security", log,
        [
            "no_io", "os_surface", "debug_surface", "package_surface", "no_string_dump", "no_binary_chunks", "collector_shared", "string_metatable_hidden",
            "module_writes_refused", "value_metatables_hidden", "image_paths", "save_slot_paths", "require_paths", "nan_refused", "connection_limit",
            "tween_limit", "cancelled_tweens_free_places", "destroyed_element", "destroyed_tween_target", "recursion_caught", "tamper_stays_local",
            "victim_vector2", "victim_vector4", "victim_quaternion", "victim_matrix4", "victim_color", "victim_dim2", "victim_easing", "victim_tween",
            "victim_ui", "victim_input", "victim_math", "victim_string", "victim_survives_runaway"
        ]);

        // The live standard library equals the documented one (WISKO-LUA-SECURITY-REPORT.md lists it), both ways.
        var surfaces = new Dictionary<string, string[]>(StringComparer.Ordinal);
        for (var i = 0; i < log.Count; i++)
        {
            var message = log[i].Message;
            var at = message.IndexOf("SURFACE ", StringComparison.Ordinal);
            if (at >= 0)
            {
                var parts = message[(at + 8)..].Split(' ', 2);
                surfaces[parts[0]] = parts.Length > 1 ? parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries) : [];
            }
        }

        // The script's own lifecycle functions (Start, Update) are globals it defined, not part of the sandbox.
        var lifecycle = Wisko.Engine.Scripting.ScriptApiCatalog.Lifecycle.Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        var documentedGlobals = Wisko.Engine.Scripting.ScriptApiCatalog.Globals.Select(g => g.Name).ToHashSet(StringComparer.Ordinal);
        var liveGlobals = surfaces.GetValueOrDefault("_G", []).Where(name => !lifecycle.Contains(name)).ToHashSet(StringComparer.Ordinal);
        report.Check("Lua security: the globals a script has are exactly the documented ones",
            liveGlobals.Count > 0 && liveGlobals.SetEquals(documentedGlobals),
            $"undocumented: {string.Join(",", liveGlobals.Except(documentedGlobals))}; missing: {string.Join(",", documentedGlobals.Except(liveGlobals))}");
        foreach (var library in new[] { "string", "table", "utf8", "coroutine", "math", "os", "debug", "package" })
        {
            var documented = Wisko.Engine.Scripting.ScriptApiCatalog.GetMembers(library).Select(m => m.Name.Contains('.') ? m.Name[(m.Name.IndexOf('.') + 1)..] : m.Name)
                .ToHashSet(StringComparer.Ordinal);
            var live = surfaces.GetValueOrDefault(library, []).ToHashSet(StringComparer.Ordinal);
            report.Check($"Lua security: {library} has exactly the documented members ({live.Count})", live.Count > 0 && live.SetEquals(documented),
                $"undocumented: {string.Join(",", live.Except(documented))}; missing: {string.Join(",", documented.Except(live))}");
        }

        // The runaway loop: one fault, for the attacker only, saying why; the session goes on and stops normally.
        var runaway = faults.Where(f => f.Diagnostic.ScriptName.Contains("Attacker", StringComparison.Ordinal)).ToList();
        report.Check("Lua security: a runaway loop is stopped by the instruction budget (one fault, that script only, with the reason)",
            runaway.Count == 1 && runaway[0].Diagnostic.Message.Contains("instruction budget", StringComparison.Ordinal)
            && faults.All(f => !f.Diagnostic.ScriptName.Contains("Victim", StringComparison.Ordinal)),
            string.Join(" | ", faults.Select(f => $"{f.Diagnostic.ScriptName}: {f.Diagnostic.Message}")));
        report.Check($"Lua security: the runaway loop costs well under the 10 s the frames took at most ({seconds:0.0} s for 10 frames)", seconds < 10);
        play.Stop(workspace);
        play.Dispose();
        report.Check("Lua security: Stop after a stopped script leaves nothing running", !play.IsPlaying);
    }
}
