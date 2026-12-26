using System.Diagnostics;
using Wisko.Engine.Assets;
using Wisko.Engine.Editor;
using Wisko.Engine.Gui;
using Wisko.Engine.Projects;
using Wisko.Engine.Scripting;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

// Critical Stability V1: a long editing session plays and stops the same world many times. Each Play builds physics,
// scripts, sounds, particles, animators and the runtime GUI; each Stop must give all of it back, or the editor grows
// until it fails. Bounded: 30 cycles of 2 seconds on two demo worlds, measured after a warm-up.
internal static class PlayCycleChecks
{
    private const int Cycles = 30;
    private const int WarmUp = 5;

    public static void Run(TestReport report, string dir)
    {
        var projects = Path.Combine(dir, "Projects");
        var makers = new (string Name, Func<string, int> Make)[]
        {
            (ReleaseShowcase.ProjectName, ReleaseShowcase.Make),
            (LuaV5Demo.ProjectName, LuaV5Demo.Make),
        };

        foreach (var (name, make) in makers)
        {
            if (make(projects) != 0)
            {
                report.Check($"Play cycles: the {name} project is made", false);
                continue;
            }

            var project = new ProjectStore(projects).ListProjects().First(p => p.Name == name);
            using var cache = new ModelAssetCache();
            cache.SetProject(project.FolderPath);
            SceneFile.TryLoadScene(project.ScenePath, assetPath => cache.Load(assetPath, out _), out var contents, out _);
            var workspace = new Workspace();
            foreach (var part in contents.Parts)
            {
                workspace.AddPart(part);
            }

            var gui = GuiFile.Load(project.UiPath, out _);
            var partsBefore = workspace.Parts.Count;
            var faults = new List<PlayScriptFault>();
            long heapAfterWarmUp = 0, privateAfterWarmUp = 0;
            int handlesAfterWarmUp = 0;
            var restored = true;
            var clock = Stopwatch.StartNew();
            for (var cycle = 1; cycle <= Cycles; cycle++)
            {
                var log = new OutputLog();
                var play = StartPlay(project.FolderPath, workspace, gui, log, faults);
                Step(play, 120, faults);
                play.Stop(workspace);
                play.Dispose();
                restored &= workspace.Parts.Count == partsBefore;
                if (cycle == WarmUp)
                {
                    (heapAfterWarmUp, privateAfterWarmUp, handlesAfterWarmUp) = Measure();
                }
            }

            var (heap, privateBytes, handles) = Measure();
            var heapGrowth = (heap - heapAfterWarmUp) / (double)(1 << 20);
            var privateGrowth = (privateBytes - privateAfterWarmUp) / (double)(1 << 20);
            var handleGrowth = handles - handlesAfterWarmUp;
            var detail = $"over cycles {WarmUp + 1}-{Cycles}: managed heap {heapGrowth:+0.0;-0.0} MB, private memory {privateGrowth:+0.0;-0.0} MB, " +
                $"handles {handleGrowth:+0;-0}; {clock.Elapsed.TotalSeconds:0.0} s; {faults.Count} script faults";
            TestReport.Info($"Play cycles: {name}: {detail}");
            report.Check($"Play cycles: {name} played and stopped {Cycles} times; the scene came back every time and nothing faulted",
                restored && faults.Count == 0, detail);
            // Generous bounds: a real leak of one world per cycle (its scripts, bodies and sounds) is far larger.
            report.Check($"Play cycles: {name}: memory and handles stay flat after the warm-up (heap < 8 MB, private < 48 MB, handles < 50 more)",
                heapGrowth < 8 && privateGrowth < 48 && handleGrowth < 50, detail);
        }
    }

    private static (long Heap, long Private, int Handles) Measure()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        using var process = Process.GetCurrentProcess();
        process.Refresh();
        return (GC.GetTotalMemory(forceFullCollection: true), process.PrivateMemorySize64, process.HandleCount);
    }
}
