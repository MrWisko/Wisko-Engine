using Wisko.Engine.Math;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>Wisko 1.0.0, M8 reflection probes without a GPU: settings, Scene.json and Lua.</summary>
internal static class Wisko100ProbeChecks
{
    public static void Data(TestReport report)
    {
        var clean = new PartReflectionProbe { Resolution = 100, Intensity = 9f }.Sanitized();
        report.Check("M8 probe: sanitising snaps the resolution to 64/128/256 and clamps the intensity", clean is { Resolution: 128, Intensity: 2f });
        var part = new Part("Room", Vector3.Zero, new Vector3(20f, 10f, 20f), new Vector3(1f, 1f, 1f), anchored: true)
        {
            Visible = false,
            ReflectionProbe = new PartReflectionProbe { Resolution = 256, Realtime = true, Intensity = 0.8f }
        };
        var json = SceneFile.ToJson([part]);
        var plain = SceneFile.ToJson([new Part("P", Vector3.Zero, new Vector3(1f, 1f, 1f), new Vector3(1f, 1f, 1f), anchored: true)]);
        var dir = Path.Combine(Path.GetTempPath(), "wisko-m8-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var workspace = new Workspace();
            workspace.AddPart(part);
            var path = Path.Combine(dir, "Scene.json");
            SceneFile.TrySave(workspace, path, out _);
            SceneFile.TryLoad(path, out var parts, out var error);
            report.Check("M8 save: a probe survives save and load; a Part without one writes no ReflectionProbe key",
                parts.FirstOrDefault()?.ReflectionProbe == part.ReflectionProbe && json.Contains("ReflectionProbe", StringComparison.Ordinal)
                && !plain.Contains("ReflectionProbe", StringComparison.Ordinal), error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private const string Probe = """
        function Start()
          local room = Scene.Find("Room")
          chk("no_probe", room.ReflectionProbe == nil)
          local p = room:AddReflectionProbe({ Resolution = 64, Realtime = true, Intensity = 1.5 })
          chk("addprobe", p ~= nil and p.Resolution == 64 and p.Realtime == true and p.Intensity == 1.5)
          chk("bad_resolution", not pcall(function() p.Resolution = 100 end))
          chk("bad_option", not pcall(function() room:AddReflectionProbe({ Size = 3 }) end))
          p.Intensity = 7
          chk("clamped", p.Intensity == 2)
          chk("not_replaceable", not pcall(function() room.ReflectionProbe = {} end))
          room:RemoveReflectionProbe()
          chk("removeprobe", room.ReflectionProbe == nil)
          room:AddReflectionProbe()
        end
        """;

    public static void Lua(TestReport report, string dir)
    {
        var root = GameplayV5Checks.Project(dir, ("ProbeProbes", Probe));
        var workspace = new Workspace();
        var room = GameplayV5Checks.Add(workspace, "Room", new Vector3(0f, 5f, 0f), new Vector3(20f, 10f, 20f), true);
        GameplayV5Checks.AddProbe(workspace, "ProbeProbes");
        var session = GameplayV5Checks.Begin(root, workspace);
        GameplayV5Checks.Run(session, 2);
        AssertLuaChecks(report, "M8 Lua", session.Log, ["no_probe", "addprobe", "bad_resolution", "bad_option", "clamped", "not_replaceable", "removeprobe"]);
        AssertNoFaults(report, "M8 Lua", session.Faults);
        var during = room.ReflectionProbe is not null;
        GameplayV5Checks.End(session, workspace);
        report.Check("M8 Lua: a probe made in Play goes at Stop", during && room.ReflectionProbe is null);
    }
}
