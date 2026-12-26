using Wisko.Tests.Checks;
using Wisko.Tests.Gui;

namespace Wisko.Tests;

/// <summary>
/// Runs Wisko's checks against the real engine. No arguments: the headless suite. Options:
/// <c>--gui-smoke</c> the real editor, scripted (Windows; needs a desktop and a GPU);
/// <c>--screenshots &lt;dir&gt;</c> PNGs from the GUI smoke test; <c>--work &lt;dir&gt;</c> where test projects are written
/// (default: a new temporary folder, removed afterwards); <c>--keep</c> keeps the work folder.
/// Exit code 0 when every check passed.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        var gui = args.Contains("--gui-smoke");
        var keep = args.Contains("--keep");
        var work = ValueOf(args, "--work") ?? Path.Combine(Path.GetTempPath(), $"wisko-tests-{Guid.NewGuid():N}");
        var screenshots = ValueOf(args, "--screenshots");
        var only = ValueOf(args, "--only");
        if (Wisko.Engine.Export.ExportCommand.IsRequested(args))
        {
            // The editor's command-line export (Wisko.exe --export), runnable from the tests' console.
            return Wisko.Engine.Export.ExportCommand.Run(args);
        }

        var unknown = args.Where((arg, i) => arg.StartsWith("--", StringComparison.Ordinal)
            && arg is not ("--gui-smoke" or "--keep" or "--work" or "--screenshots" or "--only" or "--make-demo" or "--make-anim-demo" or "--make-v5-demo" or "--make-graphics-demo" or "--bench-graphics" or "--no-render-optimizations" or "--decode-sound" or "--bench-project" or "--views" or "--mode" or "--backend" or "--parity" or "--metal-editor-check" or "--metal-fault" or "--showcase" or "--lights" or "--resolution"
                or "--make-template-previews" or "--make-release-demo" or "--make-lua-gui-demo" or "--make-templates" or "--make-physics-demo" or "--crash-save-child" or "--crash-journal-child" or "--frame-pacing-probe"
                or "--compare-images" or "--compare-folders" or "--out" or "--threshold" or "--mask" or "--record-universal-glsl"
                or "--cook-probe" or "--make-export-reference" or "--play-exported" or "--validate-workspace-copy" or "--new-from-template" or "--gui" or "--compare-play-export" or "--seconds" or "--rounds" or "--delete-once-playing"
                or "--bench-lua-gui" or "--quick" or "--no-accounting" or "--collector" or "--generate-lua-api-docs")).ToList();
        if (unknown.Count > 0)
        {
            Console.Error.WriteLine($"Unknown option {unknown[0]}. Options: --gui-smoke, --screenshots <dir>, --work <dir>, --keep, --only <section text>, "
                + "--make-demo <projects folder>, --make-anim-demo <projects folder>, --make-v5-demo <projects folder>, --make-graphics-demo <projects folder>, "
                + "--make-release-demo <projects folder>, --make-lua-gui-demo <projects folder>, --make-template-previews [folder], "
                + "--make-templates <example projects folder> <templates folder>, --make-physics-demo <projects folder>, "
                + "--bench-graphics <result file> [--mode classic|low|medium|high|ultra] [--backend opengl|bgfx] [--parity m2|m2-noaa] [--showcase|--lights] [--resolution auto|native|88|75|63|50], "
                + "--compare-images <reference.png> <candidate.png> [--out <folder>] [--threshold n] [--mask x,y,w,h]..., "
                + "--compare-folders <reference folder> <candidate folder> --out <folder> [--threshold n] [--mask x,y,w,h]..., "
                + "--record-universal-glsl <file>, --cook-probe <project>, --make-export-reference <projects folder>, "
                + "--validate-workspace-copy <copied folder> <validation folder>, "
                + "--new-from-template <templates folder> <template name> <workspace> <project name>, "
                + "--play-exported <game folder> <work folder> [--delete-once-playing <file under the game folder>] [--gui], "
                + "--compare-play-export <project folder> <game folder> <work folder> [--seconds n] [--rounds n], "
                + "--bench-lua-gui <result file> [--quick] [--no-accounting] [--collector incremental|generational], "
                + "--generate-lua-api-docs <docs folder>");
            return 2;
        }

        // --generate-lua-api-docs: writes the Lua API reference, LuaLS definitions and JSON metadata generated from the
        // engine's API definitions (docs/lua-api); a test compares the checked-in copies with the engine.
        if (ValueOf(args, "--generate-lua-api-docs") is { } docsFolder)
        {
            foreach (var written in Wisko.Engine.Scripting.Api.LuaApiDocs.WriteAll(Path.GetFullPath(docsFolder)))
            {
                Console.WriteLine($"Wrote {written}");
            }

            return 0;
        }

        // --bench-lua-gui: Lua & GUI Expansion V1's CPU measurements (runtime setup, call costs, events, GUI layout and draw
        // submission at 100 to 20,000 elements); no tests run.
        if (ValueOf(args, "--bench-lua-gui") is { } luaGuiResult)
        {
            return LuaGuiBenchmark.Run(Path.GetFullPath(luaGuiResult), args.Contains("--quick"), args.Contains("--no-accounting"),
                ValueOf(args, "--collector") is { } collector ? Enum.Parse<KeraLua.LuaGC>(collector, ignoreCase: true) : null);
        }

        // --compare-images / --compare-folders: rendering parity numbers (PSNR, SSIM, differences outside and inside
        // edges, heat maps); no tests run.
        if (ValueOf(args, "--cook-probe") is { } cookProject)
        {
            return Export.CookProbe.Run(cookProject, ValueOf(args, "--out") ?? Path.Combine(Path.GetTempPath(), $"wisko-cook-{Guid.NewGuid():N}"));
        }

        if (args.Contains("--compare-images"))
        {
            return Tools.ImageComparer.RunCommandLine(args, "--compare-images");
        }

        if (args.Contains("--compare-folders"))
        {
            return Tools.ImageComparer.RunCommandLine(args, "--compare-folders");
        }

        // --record-universal-glsl: re-records the hashes of the GLSL sent to the OpenGL driver (intended changes only).
        if (args.Contains("--record-universal-glsl"))
        {
            if (ValueOf(args, "--record-universal-glsl") is not { } glslFile)
            {
                Console.Error.WriteLine("--record-universal-glsl needs the file (" + ShaderToolchainChecks.UniversalGlslHashes + ")");
                return 2;
            }

            return ShaderToolchainChecks.RecordUniversalGlsl(Path.GetFullPath(glslFile));
        }

        // --crash-save-child: internal to the save-safety crash test (saves a scene until killed).
        if (ValueOf(args, "--crash-save-child") is { } crashPath)
        {
            return SaveSafetyChecks.RunCrashChild(crashPath);
        }

        // --crash-journal-child: internal to the project-save journal crash test (saves four files until killed).
        if (ValueOf(args, "--crash-journal-child") is { } journalFolder)
        {
            return ProjectSaveJournalChecks.RunCrashChild(journalFolder);
        }

        // --frame-pacing-probe: internal to the real DwmFlush check (measures 60 paced frames in a fresh process).
        if (ValueOf(args, "--frame-pacing-probe") is { } probeMode)
        {
            return FramePacingChecks.RunProbeProcess(probeMode);
        }

        // --metal-fault <id>: one fault injection of the Universal renderer on Metal (prints a RESULT line).
        if (args.Contains("--metal-fault"))
        {
            var id = ValueOf(args, "--metal-fault");
            return id is null ? 2 : MetalFaultCheck.Run(id, work);
        }

        // --metal-editor-check: the real editor on Metal with the Universal renderer; overlays, Play, Hub, resize (images).
        if (args.Contains("--metal-editor-check"))
        {
            var folder = ValueOf(args, "--metal-editor-check");
            if (folder is null)
            {
                Console.Error.WriteLine("--metal-editor-check needs an output folder");
                return 2;
            }

            return MetalEditorCheck.Run(Path.GetFullPath(folder), work);
        }

        // --bench-project <project folder> --views <file> --out <result file>: an uncapped benchmark of a copy of a project.
        if (args.Contains("--bench-project"))
        {
            var project = ValueOf(args, "--bench-project");
            var viewsFile = ValueOf(args, "--views");
            var outFile = ValueOf(args, "--out");
            if (project is null || viewsFile is null || outFile is null)
            {
                Console.Error.WriteLine("--bench-project <project folder> --views <file> --out <result file> [--work <dir>]");
                return 2;
            }

            return ProjectBenchmark.Run(project, viewsFile, Path.GetFullPath(outFile), work);
        }

        // --decode-sound <file>: decodes a WAV, OGG or MP3 file as Wisko does and prints what came out; no tests run.
        if (args.Contains("--decode-sound"))
        {
            var file = ValueOf(args, "--decode-sound");
            Wisko.Engine.Audio.AudioClip? clip = null;
            string? decodeError = "give a file";
            if (file is null || !Wisko.Engine.Audio.AudioClip.TryLoad(Path.GetFullPath(file), out clip, out decodeError))
            {
                Console.Error.WriteLine($"--decode-sound: {decodeError}");
                return 2;
            }

            double sum = 0, peak = 0;
            foreach (var s in clip!.Samples)
            {
                sum += s * (double)s;
                peak = Math.Max(peak, Math.Abs(s));
            }

            Console.WriteLine(FormattableString.Invariant(
                $"{Path.GetFileName(file)}: {clip.Channels} channel(s), {clip.Seconds:0.000} s at 48 kHz, peak {peak:0.000}, RMS {Math.Sqrt(sum / Math.Max(1, clip.Samples.Length)):0.0000}"));
            return 0;
        }

        // --bench-graphics: the Graphics V1 benchmark (nine scenes, one renderer mode) into a result file; no tests run.
        if (args.Contains("--bench-graphics"))
        {
            var result = ValueOf(args, "--bench-graphics");
            if (result is null)
            {
                Console.Error.WriteLine("--bench-graphics needs the result file");
                return 2;
            }

            Wisko.Engine.Rendering.Universal.UniversalTuning.SubmissionOptimizations = !args.Contains("--no-render-optimizations");
            return GraphicsBenchmark.Run(Path.GetFullPath(result), work, (ValueOf(args, "--mode") ?? "medium").ToLowerInvariant(), ValueOf(args, "--backend") ?? "opengl", ValueOf(args, "--parity"), args.Contains("--showcase"), args.Contains("--lights"), ValueOf(args, "--resolution"));
        }

        // --make-template-previews: renders the New World screen's template pictures with Wisko (Engine/Assets/TemplatePreviews
        // unless a folder is given); opens a window. No tests run.
        if (args.Contains("--make-template-previews"))
        {
            var folder = ValueOf(args, "--make-template-previews") is { } given && !given.StartsWith("--", StringComparison.Ordinal)
                ? given
                : EditorFlowSmokeTests.DefaultTemplatePreviewFolder();
            if (folder is null)
            {
                Console.Error.WriteLine("--make-template-previews: give the folder (the repository was not found above the test binaries)");
                return 2;
            }

            return EditorFlowSmokeTests.MakeTemplatePreviews(Path.GetFullPath(folder));
        }

        // --make-release-demo: writes the first public release's showcase project (drag, typed rotation, chat); never
        // replaces an existing project. No tests run.
        if (args.Contains("--make-release-demo"))
        {
            var projects = ValueOf(args, "--make-release-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-release-demo needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return ReleaseShowcase.Make(projects);
        }

        // --make-templates <example projects folder> <templates folder>: writes the built-in project templates (Workspace V1);
        // the build puts them in dist\Wisko\Templates. No tests run.
        if (args.Contains("--make-templates"))
        {
            var at = Array.IndexOf(args, "--make-templates");
            if (at + 2 >= args.Length)
            {
                Console.Error.WriteLine("--make-templates needs the example projects folder and the templates folder");
                return 2;
            }

            return BuiltInTemplates.Make(args[at + 1], args[at + 2]);
        }

        // --make-physics-demo: writes Physics Playground (the Physics Playground template's project); never replaces a project.
        if (args.Contains("--make-physics-demo"))
        {
            var projects = ValueOf(args, "--make-physics-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-physics-demo needs the projects folder");
                return 2;
            }

            return BuiltInTemplates.MakePhysics(projects);
        }

        // --make-lua-gui-demo: writes the Lua and GUI Demo (Lua & GUI Expansion V1, §17); never replaces a project. No tests run.
        if (args.Contains("--make-lua-gui-demo"))
        {
            var projects = ValueOf(args, "--make-lua-gui-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-lua-gui-demo needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return LuaGuiDemo.Make(projects);
        }

        // --compare-play-export <project folder> <exported game folder> <work folder> [--seconds n] [--rounds n] (Game Export V1, §12).
        if (args.Contains("--compare-play-export"))
        {
            var at = Array.IndexOf(args, "--compare-play-export");
            if (at + 3 >= args.Length || !OperatingSystem.IsWindows())
            {
                Console.Error.WriteLine("--compare-play-export needs the project folder, the exported game's folder and a work folder (Windows)");
                return 2;
            }

            var seconds = int.TryParse(ValueOf(args, "--seconds"), out var s) ? s : 30;
            var rounds = int.TryParse(ValueOf(args, "--rounds"), out var r) ? r : 2;
            return Gui.EditorFlowSmokeTests.ComparePlayAndExport(Path.GetFullPath(args[at + 1]), Path.GetFullPath(args[at + 2]), Path.GetFullPath(args[at + 3]), seconds, rounds);
        }

        // --new-from-template <templates folder> <template name> <workspace> <project name>: a project from a template in a
        // workspace (made when missing), as the hub's New World ▸ More Templates does; for checks of an installed build.
        if (args.Contains("--new-from-template"))
        {
            var at = Array.IndexOf(args, "--new-from-template");
            if (at + 4 >= args.Length)
            {
                Console.Error.WriteLine("--new-from-template needs the templates folder, the template's name, the workspace and the new project's name");
                return 2;
            }

            var workspace = Wisko.Engine.Workspaces.WorkspaceFolder.Open(Path.GetFullPath(args[at + 3]));
            if (!workspace.TryCreateMissingFolders(createRoot: true, out _, out var folderError))
            {
                Console.Error.WriteLine(folderError);
                return 1;
            }

            var template = Wisko.Engine.Workspaces.ProjectTemplates.List(Path.GetFullPath(args[at + 1]), Wisko.Engine.Workspaces.TemplateSource.BuiltIn)
                .FirstOrDefault(t => t.Name == args[at + 2]);
            if (template is null)
            {
                Console.Error.WriteLine($"no template \"{args[at + 2]}\" in {args[at + 1]}");
                return 1;
            }

            var made = Wisko.Engine.Workspaces.ProjectTemplates.TryCreateProject(new Wisko.Engine.Projects.ProjectStore(workspace.ProjectsPath), template, args[at + 4], out var makeError);
            Console.WriteLine(made is null ? $"failed: {makeError}" : $"created {made.FolderPath} ({made.Id})");
            return made is null ? 1 : 0;
        }

        // --validate-workspace-copy <copied folder> <validation folder>: Workspace V1 §15 on a copy of a developer's folder.
        if (args.Contains("--validate-workspace-copy"))
        {
            var at = Array.IndexOf(args, "--validate-workspace-copy");
            if (at + 2 >= args.Length)
            {
                Console.Error.WriteLine("--validate-workspace-copy needs the copied folder and a validation folder");
                return 2;
            }

            return Gui.EditorFlowSmokeTests.RunWorkspaceCopyValidation(Path.GetFullPath(args[at + 1]), Path.GetFullPath(args[at + 2]), screenshots);
        }

        // --play-exported <game folder> <work folder>: a scripted playthrough of an exported game (Game Export V1, §17).
        if (args.Contains("--play-exported"))
        {
            var at = Array.IndexOf(args, "--play-exported");
            if (at + 2 >= args.Length || !OperatingSystem.IsWindows())
            {
                Console.Error.WriteLine("--play-exported needs the exported game's folder and a work folder (Windows)");
                return 2;
            }

            return Gui.ExportedGamePlaythrough.Run(Path.GetFullPath(args[at + 1]), Path.GetFullPath(args[at + 2]), ValueOf(args, "--delete-once-playing"),
                args.Contains("--gui"));
        }

        // --make-export-reference: writes the Game Export V1 reference game (every content kind an export carries).
        if (args.Contains("--make-export-reference"))
        {
            var projects = ValueOf(args, "--make-export-reference");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-export-reference needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return Export.ExportReferenceGame.Make(projects);
        }

        // --make-graphics-demo: writes the Graphics V1 showcase project (examples/graphics-demo); no tests run.
        if (args.Contains("--make-graphics-demo"))
        {
            var projects = ValueOf(args, "--make-graphics-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-graphics-demo needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return GraphicsShowcase.Make(projects);
        }

        // --make-v5-demo: writes the Lua Capabilities V5 showcase project (examples/gameplay-systems); no tests run.
        if (args.Contains("--make-v5-demo"))
        {
            var projects = ValueOf(args, "--make-v5-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-v5-demo needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return LuaV5Demo.Make(projects);
        }

        // --make-anim-demo: writes the Animation System V1 demonstration project (examples/animation-demo); no tests run.
        if (args.Contains("--make-anim-demo"))
        {
            var projects = ValueOf(args, "--make-anim-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-anim-demo needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return AnimationDemo.Make(projects);
        }

        // --make-demo: writes the Lua V4 demonstration project (examples/gameplay-basics) into a projects folder; no tests run.
        if (args.Contains("--make-demo"))
        {
            var projects = ValueOf(args, "--make-demo");
            if (projects is null)
            {
                Console.Error.WriteLine("--make-demo needs the projects folder (e.g. %USERPROFILE%\\Documents\\Wisko\\Projects)");
                return 2;
            }

            return LuaV4Demo.Make(projects);
        }

        Directory.CreateDirectory(work);
        var report = new TestReport();

        // --only: just the headless sections whose title contains the text (case-insensitive).
        void Section(string title, Action body)
        {
            if (only is null || title.Contains(only, StringComparison.OrdinalIgnoreCase))
            {
                report.Section(title, body);
            }
        }

        try
        {
            if (gui)
            {
                GuiSmokeTest.Run(report, work, screenshots, only);
            }
            else
            {
                Section("Lua runtime and sandbox", () => LuaChecks.Sandbox(report, Path.Combine(work, "lua")));
                Section("Script API catalog vs live sandbox", () => LuaChecks.Catalog(report, Path.Combine(work, "catalog")));
                Section("Lua API: generated bindings (conversions, errors)", () => LuaApiChecks.Binding(report));
                Section("Lua API: handles, events, callbacks and lifetimes", () => LuaApiChecks.Handles(report));
                Section("Lua API: GUI element and object extensions", () => LuaApiChecks.Extensions(report));
                Section("Lua API: value types and math (Lua-implemented)", () => LuaApiChecks.LuaTypes(report));
                Section("Lua API: call costs", () => LuaApiChecks.Costs(report));
                Section("Lua API: input actions, controllers, text, key labels, cursor", () => LuaInputChecks.Run(report));
                Section("Play Mode physics, gameplay callbacks, GUI scripting, Stop restore", () => PlayModeChecks.Gameplay(report, Path.Combine(work, "play")));
                Section("Script faults and runaway protection", () => PlayModeChecks.Faults(report, Path.Combine(work, "faults")));
                Section("Gameplay scripting: camera and movement", () => GameplayScriptingChecks.CameraAndMovement(report, Path.Combine(work, "movement")));
                Section("Gameplay scripting: script communication", () => GameplayScriptingChecks.Communication(report, Path.Combine(work, "communication")));
                Section("Gameplay scripting: physics filters, gravity, projectiles", () => GameplayScriptingChecks.PhysicsAndProjectiles(report, Path.Combine(work, "projectiles")));
                Section("Gameplay scripting: Play-only attachment", () => GameplayScriptingChecks.Attachment(report, Path.Combine(work, "attachment")));
                Section("V4: gravity scale, damping, moving and spinning Parts", () => GameplayV4Checks.MotionPrimitives(report, Path.Combine(work, "v4-motion")));
                Section("V4: conveyor belts", () => GameplayV4Checks.Conveyors(report, Path.Combine(work, "v4-conveyors")));
                Section("V4: collision groups and pass-through", () => GameplayV4Checks.CollisionRules(report, Path.Combine(work, "v4-collision")));
                Section("V4: joints (weld, hinge motor and limits, ball socket)", () => GameplayV4Checks.Joints(report, Path.Combine(work, "v4-joints")));
                Section("V4: object space, rotation helpers, attribute signals, math", () => GameplayV4Checks.ObjectSpaceAndSignals(report, Path.Combine(work, "v4-space")));
                Section("V4: flight and a raycast car (Lua-only examples)", () => GameplayV4Checks.FlightAndVehicle(report, Path.Combine(work, "v4-vehicle")));
                Section("V4: World panel groups (operations, undo, Scene.json, Play)", () => EditorV4Checks.Groups(report, Path.Combine(work, "v4-groups")));
                Section("V4: GUI Image elements and UI.Create options", () => EditorV4Checks.GuiImages(report, Path.Combine(work, "v4-gui")));
                Section("V4 systems: mining, resource drops, regrowth (Lua only)", () => GameplaySystemsV4Checks.Resources(report, Path.Combine(work, "v4-resources")));
                Section("V4 systems: stats, coins, objectives and a Lua HUD", () => GameplaySystemsV4Checks.SurvivalHud(report, Path.Combine(work, "v4-hud")));
                Section("V4 systems: damage, knockback, timed effects, X-ray targeting", () => GameplaySystemsV4Checks.StatusEffects(report, Path.Combine(work, "v4-effects")));
                Section("V4 systems: collision acceptance (solid, pass-through, selective, trigger)", () => GameplaySystemsV4Checks.CollisionAcceptance(report, Path.Combine(work, "v4-collision-acceptance")));
                Section("V4 systems: eating, drinking and feeding", () => GameplaySystemsV4Checks.Consumables(report, Path.Combine(work, "v4-consumables")));
                Section("V4 systems: getting in and out of the car, chase camera", () => GameplaySystemsV4Checks.CarSeatAndCamera(report, Path.Combine(work, "v4-carseat")));
                Section("V4 demo: the whole demonstration scene, headless", () => GameplaySystemsV4Checks.Demo(report, Path.Combine(work, "v4-demo")));
                Section("Project persistence and deletion", () => ProjectChecks.Persistence(report, Path.Combine(work, "projects")));
                Section("Script assets and script file store", () => ProjectChecks.ScriptAssets(report, Path.Combine(work, "scripts")));
                Section("Assimp model import", () => ModelImportChecks.Run(report, Path.Combine(work, "models")));
                Section("Visual C++ runtime (Windows): detection, explanation, no crash", () => VisualCppRuntimeChecks.Run(report, Path.Combine(work, "vc-runtime")));
                Section("Animation: import of real rigged models (skeletons, skins, clips)", () => AnimationChecks.Import(report));
                Section("Animation: transforms, keyframe sampling, pose and skin matrices", () => AnimationChecks.Evaluation(report));
                Section("Animation: playback timing (30/60/144 fps), loop, one-shot, pause, speed, seek", () => AnimationChecks.Playback(report));
                Section("Animation: crossfades, interrupted transitions, missing channels", () => AnimationChecks.Blending(report));
                Section("Animation: independent instances of one model", () => AnimationChecks.Instances(report));
                Section("Animation: bad data (bones, bind poses, limits, tracks, files)", () => AnimationChecks.BadData(report, Path.Combine(work, "anim-bad")));
                Section("Animation: Lua API on real models (Play, errors, events, destroy, clone, Stop)", () => AnimationPlayChecks.LuaApi(report, Path.Combine(work, "anim-lua")));
                Section("Animation: Play on start, scene file, duplicates, missing files, reimport", () => AnimationPlayChecks.PlayOnStartAndPersistence(report, Path.Combine(work, "anim-persist")));
                Section("Animation demo: the demonstration scene and its character, headless", () => AnimationPlayChecks.Demo(report, Path.Combine(work, "anim-demo")));
                Section("V5: Time.OnUpdate, time scale, Random, Noise, Path", () => GameplayV5Checks.Foundations(report, Path.Combine(work, "v5-foundations")));
                Section("V5: game clock, schedules and Wisko.DayNight", () => GameplayV5Checks.Clock(report, Path.Combine(work, "v5-clock")));
                Section("V5: game saves (types, errors, slots, damage, safe writes, next session)", () => GameplayV5Checks.Saves(report, Path.Combine(work, "v5-saves")));
                Section("V5: debug lines and particles", () => GameplayV5Checks.DrawingAndParticles(report, Path.Combine(work, "v5-draw")));
                Section("V5: cameras (switching, blends, shake, paths, events)", () => GameplayV5Checks.Cameras(report, Path.Combine(work, "v5-cameras")));
                Section("V5: trigger connections, Teleport, pads and checkpoints", () => GameplayV5Checks.TriggersAndTeleport(report, Path.Combine(work, "v5-teleport")));
                Section("V5: bones and equipment on an animated model", () => GameplayV5Checks.BonesAndEquipment(report, Path.Combine(work, "v5-bones")));
                Section("V5: navigation (paths, reachability, rebakes, agents: patrol, follow)", () => GameplayV5Checks.Navigation(report, Path.Combine(work, "v5-nav")));
                Section("V5: perception (view, sight, sensors, noise)", () => GameplayV5Checks.Perception(report, Path.Combine(work, "v5-sight")));
                Section("V5 modules: dialogue, quests, crafting, building, logic, racing, generation, weather", () => GameplayV5Checks.Modules(report, Path.Combine(work, "v5-modules")));
                Section("V5 showcase: the whole demonstration scene headless, save and reopen", () => GameplayV5Checks.Demo(report, Path.Combine(work, "v5-demo")));
                Section("Graphics V1: colour spaces, materials, presets, lights, model overrides", () => GraphicsDataChecks.ColorsAndMaterials(report));
                Section("Graphics V1: Graphics.json, quality presets, editor preferences", () => GraphicsDataChecks.SettingsFiles(report, Path.Combine(work, "gfx-settings")));
                Section("Graphics V1: Scene.json materials and lights, snapshots, duplicates", () => GraphicsDataChecks.ScenePersistence(report, Path.Combine(work, "gfx-scene")));
                Section("Graphics V1: Atmosphere environment lighting (ambient mode, ground, reflections)", () => GraphicsDataChecks.AtmosphereEnvironment(report, Path.Combine(work, "gfx-atmosphere")));
                Section("Graphics V1: Khronos sample models import (alpha modes, sides, wrap modes, emission, tangents)", () => GraphicsImportChecks.SampleModels(report, Path.Combine(work, "gfx-import")));
                Section("Graphics V1: Lua (object.Material, object.Light, AddLight, Graphics, Atmosphere environment, Stop)", () => GraphicsLuaChecks.Run(report, Path.Combine(work, "gfx-lua")));
                Section("Graphics V1: editor panels (Material, Light and Rendering edits and rows)", () => GraphicsEditingChecks.Sheets(report));
                Section("Graphics V1: Environment & Graphics panel (every Atmosphere and Graphics setting in exactly one tab, edits as before)",
                    () => GraphicsEditingChecks.EnvironmentPanel(report));
                Section("First release: template previews (pictures, fingerprints, densities, layout)", () => ReleasePrepChecks.TemplatePreviews(report));
                Section("First release: deletable baseplate (Scene.json, editor rules, undo, Play, Lua raycasts)", () => ReleasePrepChecks.Baseplate(report, Path.Combine(work, "release-baseplate")));
                Section("First release: numeric rotation (input, normalization, orientation, undo, save)", () => ReleasePrepChecks.Rotation(report, Path.Combine(work, "release-rotation")));
                Section("First release: dragging a Part's body (no jump, grab offset, level plane, groups, overlap, cancel)", () => ReleasePrepChecks.BodyDrag(report));
                Section("First release: chat text cleaning (line breaks, controls, bidi, invisible, combining marks, length, reserved names)", () => ChatChecks.Sanitizer(report));
                Section("First release: chat service (rate limit, channels, history, system/NPC, names, simulated remote transport: mute, block, forgeries, flood)", () => ChatChecks.Service(report));
                Section("First release: chat Lua API (next-frame delivery, kinds, impersonation, channels, history, filters, rate limit, failing listener, Stop)", () => ChatChecks.LuaApi(report, Path.Combine(work, "release-chat")));
                Section("First release: chat filters fail closed", () => ChatChecks.FilterFailsClosed(report, Path.Combine(work, "release-chat-filter")));
                Section("First release: GUI TextBox (focus, typing, caret, paste, Enter, Escape, pointer, UI.json)", () => ChatChecks.TextBox(report, Path.Combine(work, "release-textbox")));
                Section("First release: TextBox from Lua (UI.Create, OnSubmit, OnFocusLost, Input.IsTyping, UI.MeasureText)", () => ChatChecks.TextBoxLua(report, Path.Combine(work, "release-textbox-lua")));
                Section("Lua & GUI V1: GUI model, registry and UI.json", () => GuiExpansionChecks.Model(report, Path.Combine(work, "luagui-model")));
                Section("Lua & GUI V1: GUI layout (lists, grid, size rules, scroll, clip)", () => GuiExpansionChecks.Layout(report));
                Section("Lua & GUI V1: GUI canvas renderer (shapes, caching, culling, clipping, batches, text)", () => GuiExpansionChecks.Renderer(report));
                Section("Lua & GUI V1: GUI runtime (controls, drag, wheel, modal, tooltip, navigation)", () => GuiExpansionChecks.Runtime(report));
                Section("Lua & GUI V1: GUI from Lua (types, properties, events, Tween, navigation)", () => GuiExpansionChecks.Lua(report, Path.Combine(work, "luagui-lua")));
                Section("Lua & GUI V1: sandbox boundaries (standard library, cross-script tampering, metatables, paths, NaN, limits, stale handles, runaway code)",
                    () => LuaSecurityChecks.Boundaries(report, Path.Combine(work, "lua-security")));
                Section("Critical Stability V1: work in Lua's C library is counted (runaway pattern matching and table copying stop; results and errors are Lua's)", () => LuaCountedLibraryChecks.Run(report));
                Section("Lua & GUI V1: API coverage policy (the matrix names real Lua, classifies every global and list, explains every gap)",
                    () => LuaCoverageChecks.Policy(report));
                Section("Lua & GUI V1: the Lua and GUI Demo plays (menu, settings saved, round, HUD, pause, resume)", () => LuaGuiDemo.Flow(report, Path.Combine(work, "lua-gui-demo")));
                Section("Lua & GUI V1: GUI editor pieces (copy/paste keys, preview sizes, Elements menu, clipboard copy, labels)", () => GuiExpansionChecks.EditorPieces(report));
                Section("Lua & GUI V1: the glyph atlas starts zeroed", () => GuiExpansionChecks.GlyphAtlasStartsZeroed(report));
                Section("Workspace V1: location (default, synchronized folders, drives, permissions, space, existing folders)", () => WorkspaceChecks.Location(report, Path.Combine(work, "ws-location")));
                Section("Workspace V1: the chosen workspace, its folders and settings (switching, damaged files, --projects sessions)", () => WorkspaceChecks.FolderAndPreferences(report, Path.Combine(work, "ws-folder")));
                Section("Workspace V1: path safety (names, reserved names, traversal, junctions)", () => WorkspaceChecks.Paths(report, Path.Combine(work, "ws-paths")));
                Section("Workspace V1: verified project copies (import, duplicate, register, rename, remove, interrupted)", () => WorkspaceChecks.Copies(report, Path.Combine(work, "ws-copies")));
                Section("Workspace V1: templates (independent projects, Save as Template)", () => WorkspaceChecks.Templates(report, Path.Combine(work, "ws-templates")));
                Section("Workspace V1: migration (plan, conflicts, space, interruption, retry, cancel, originals kept)", () => WorkspaceChecks.Migration(report, Path.Combine(work, "ws-migration")));
                Section("Workspace V1: backups (make, check, find, restore new or over with a protective backup, failures)", () => WorkspaceDataChecks.Backups(report, Path.Combine(work, "ws-backups")));
                Section("Workspace V1: the asset library (scan, search, metadata, add with conflicts, never overwrite)", () => WorkspaceDataChecks.Library(report, Path.Combine(work, "ws-library")));
                Section("Workspace V1: portability and export (copy plays and exports without the workspace; defaults; same-game rule)", () => WorkspaceDataChecks.Portability(report, Path.Combine(work, "ws-portable")));
                Section("Workspace V1: Lua stays inside its project (the library, other projects and backups are out of reach)", () => WorkspaceLuaChecks.Boundaries(report, Path.Combine(work, "ws-lua")));
                Section("Workspace V1: built-in templates (Empty 3D, 3D Exploration, Lua Gameplay, GUI and Lua, Physics Playground, examples)", () => BuiltInTemplates.Checks(report, Path.Combine(work, "ws-builtin")));
                Section("Workspace V1: the installer keeps developer data", () => WorkspaceChecks.Installer(report));
                Section("Lua & GUI V1: generated Lua API docs match the engine (reference, LuaLS definitions, JSON)", () => GuiExpansionChecks.DocsDrift(report));
                Section("Lua & GUI V1: require(\"Wisko.UI\") (panel, label, button, list, tabs, theme, modal dialog, toast)", () => GuiExpansionChecks.Kit(report, Path.Combine(work, "luagui-kit")));
                Section("First release: the default chat window (Wisko.ChatUI: lines, wrapping, colours, focus key, sending, notices, one owner)", () => ChatChecks.DefaultUi(report, Path.Combine(work, "release-chat-ui")));
                Section("First release: chat stress (12,000 messages, bounded history)", () => ChatChecks.Stress(report, Path.Combine(work, "release-chat-stress")));
                Section("Chat: message Data (checks, cleaning, Send, Post, transports)", () => ChatRefinementChecks.Data(report));
                Section("Chat: message Data from Lua (styling values, history, copies, refusals; never the sender or kind)",
                    () => ChatRefinementChecks.DataLua(report, Path.Combine(work, "chat-data")));
                Section("Chat: the default window's placement and colours, and Data.Color", () => ChatRefinementChecks.DefaultUiOptions(report, Path.Combine(work, "chat-styled")));
                Section("Chat: no chat interface unless a script asks (new projects, games that never use Chat)",
                    () => ChatRefinementChecks.NoChatUnlessAsked(report, Path.Combine(work, "chat-none")));
                Section("Chat: the custom chat example (examples/chat/CustomChat.lua) as it ships",
                    () => ChatRefinementChecks.CustomChatExample(report, Path.Combine(work, "chat-custom")));
                Section("First release: stress (1,000 Parts: group body drag, drag among them and cancel, typed rotation, save without a baseplate)",
                    () => ReleasePrepIntegrationChecks.Stress(report, Path.Combine(work, "release-stress")));
                Section("First release: all together in Play (no baseplate, typed rotation, chat; Stop; save and read back)",
                    () => ReleasePrepIntegrationChecks.AllFeatures(report, Path.Combine(work, "release-all")));
                Section("First release: the release showcase (made once, refused twice, its chat script in Play)",
                    () => ReleasePrepIntegrationChecks.Showcase(report, Path.Combine(work, "release-showcase")));
                Section("Save safety: atomic file writes (failures at every stage, disk full, held and read-only files, stale temporary files, repeated and overlapping saves)",
                    () => SaveSafetyChecks.FileWrites(report, Path.Combine(work, "save-safety")));
                Section("Logs: the console log mirror (both streams, size limit, two threads at once)", () => ConsoleLogChecks.Run(report, Path.Combine(work, "console-log")));
                Section("Save safety: every project and user file writer (Scene, Atmosphere, UI, Graphics, preferences, scripts, game saves, project.json, thumbnails)",
                    () => SaveSafetyChecks.Writers(report, Path.Combine(work, "save-writers")));
                Section("Save safety: a saving process killed at random moments (real crashes)",
                    () => SaveSafetyChecks.CrashWhileSaving(report, Path.Combine(work, "save-crash")));
                Section("Project save journal: one transaction for every project file (normal saves, refusals, compatibility)",
                    () => ProjectSaveJournalChecks.Basics(report, Path.Combine(work, "journal-basics")));
                Section("Project save journal: interrupted at every stage, then recovered (all old or all new)",
                    () => ProjectSaveJournalChecks.Interruptions(report, Path.Combine(work, "journal-interrupt")));
                Section("Project save journal: full disk, failures after the commit point, simultaneous saves",
                    () => ProjectSaveJournalChecks.Failures(report, Path.Combine(work, "journal-failures")));
                Section("Project save journal: malformed and hostile journals, files changed after a crash, links",
                    () => ProjectSaveJournalChecks.Safeguards(report, Path.Combine(work, "journal-safeguards")));
                Section("Project save journal: a process saving four files killed at random moments (real crashes)",
                    () => ProjectSaveJournalChecks.CrashWhileSaving(report, Path.Combine(work, "journal-crash")));
                Section("Lua memory limit: runaway tables, huge strings, caught errors, coroutines, Update; memory comes back",
                    () => LuaMemoryChecks.Enforcement(report));
                Section("Lua memory limit: host calls at the limit (events, GUI, queries) in Play",
                    () => LuaMemoryChecks.HostCallsAtTheLimit(report, Path.Combine(work, "lua-memory-host")));
                Section("Lua memory limit: sessions and scripts created and released (no leaks, reclamation)", () => LuaMemoryChecks.Lifecycle(report));
                Section("Lua memory limit: the per-computer preference (default, clamping, broken files)",
                    () => LuaMemoryChecks.Preferences(report, Path.Combine(work, "lua-memory-prefs")));
                Section("Lua memory limit: the default against every demo and showcase (20 s of Play each)",
                    () => LuaMemoryChecks.DefaultAgainstDemos(report, Path.Combine(work, "lua-memory-demos")));
                Section("Lua memory limit: the accounting's cost (information)", () => LuaMemoryChecks.Cost(report, Path.Combine(work, "lua-memory-cost")));
                Section("Critical Stability V1: a project.json name never leads a backup outside its folder",
                    () => ProjectNameSafetyChecks.Run(report, Path.Combine(work, "project-names")));
                Section("Critical Stability V1: repeated Play / Stop gives everything back (memory and handles stay flat)",
                    () => PlayCycleChecks.Run(report, Path.Combine(work, "play-cycles")));
                Section("Graphics V1: texture import into a project (copy, reuse, refusals)", () => GraphicsEditingChecks.TextureImport(report, Path.Combine(work, "gfx-textures")));
                Section("Lua syntax validator", () => LuaChecks.SyntaxValidator(report));
                Section("Branding: the icon pipeline on synthetic shapes (backgrounds, halos, sizes, .ico, .icns, refusals)",
                    () => BrandingPipelineChecks.Run(report, Path.Combine(work, "branding")));
                Section("Windows frame pacing (compositor wait)", () => FramePacingChecks.Run(report));
                Section("Wisko 1.0.0 M6a: render statistics service and overlay rows (latest, history, averages, n/a not 0)",
                    () => Wisko100StatsChecks.Service(report));
                Section("Wisko 1.0.0 M6a: Graphics.Stats in Lua (headless unavailable, published frame, read-only, catalog)",
                    () => Wisko100StatsChecks.Lua(report, Path.Combine(work, "w100-stats-lua")));
                Section("Wisko 1.0.0 M7: texture offset (data, sanitising, save/load compatibility, Materials tab rows)",
                    () => Wisko100MaterialChecks.Data(report));
                Section("Wisko 1.0.0 M7: per-slot materials in Lua (MaterialCount, GetMaterialNames, GetMaterial, slot-only edits, Reset)",
                    () => Wisko100MaterialChecks.Lua(report, Path.Combine(work, "w100-material-lua")));
                Section("Wisko 1.0.0 M4: model colliders (Box, Sphere, Capsule, Convex Hull, Mesh, Compound, Auto), moving models, primitives",
                    () => Wisko100CollisionChecks.Shapes(report));
                Section("Wisko 1.0.0 M4: raycasts and CanQuery, touches and triggers with CanTouch", () => Wisko100CollisionChecks.QueriesAndTouch(report));
                Section("Wisko 1.0.0 M4: continuous collision against a thin wall", () => Wisko100CollisionChecks.Continuous(report));
                Section("Wisko 1.0.0 M4: Lua (Collider, CanTouch, CanQuery, ContinuousCollision; a model joins and leaves the simulation)",
                    () => Wisko100CollisionChecks.Lua(report, Path.Combine(work, "w100-collision-lua")));
                Section("Wisko 1.0.0 M4: Scene.json collision keys (absent by default, round trip, unknown names)", () => Wisko100CollisionChecks.Saving(report));
                Section("Wisko 1.0.0 M4: scale: 400 mesh-collider models and 300 balls (timing)", () => Wisko100CollisionChecks.Scale(report));
                Section("Wisko 1.0.0 M6b submission: static shadow merging", () => Wisko100SubmissionChecks.ShadowMerge(report));
                Section("Wisko 1.0.0 M6b submission: deterministic material/mesh order", () => Wisko100SubmissionChecks.Order(report));
                Section("Wisko 1.0.0 M6b submission: small-object culling", () => Wisko100SubmissionChecks.SmallObjects(report));
                Section("Wisko 1.0.0 M10: invisible models are not drawn", () => Wisko100SubmissionChecks.InvisibleModels(report));
                Section("Wisko 1.0.0 M8 reflection probes: settings and Scene.json", () => Wisko100ProbeChecks.Data(report));
                Section("Wisko 1.0.0 M8 reflection probes: Lua", () => Wisko100ProbeChecks.Lua(report, Path.Combine(work, "w100-probe-lua")));
                Section("Wisko 1.0.0 M3 decals: projection and clipping (box face, edge, sphere, model), following, raycast, cap, save",
                    () => Wisko100DecalChecks.Geometry(report));
                Section("Wisko 1.0.0 M3 decals: Lua (AddDecal, DecalCount, ClearDecals, Decals.Spawn, refusals, Stop)",
                    () => Wisko100DecalChecks.Lua(report, Path.Combine(work, "w100-decal-lua")));
                Section("Wisko 1.0.0 M2/M9: atlas frames, sprite animation, Part.Sprite save, Text2D raster", () => Wisko100SpriteChecks.Data(report));
                Section("Wisko 1.0.0 M9: particle appearance over life (colour, alpha, size keys) and spin", () => Wisko100SpriteChecks.ParticleAppearance(report));
                Section("Wisko 1.0.0 M2/M9: Lua (object.Sprite, AddSprite, emitter texture/atlas/blend/curves, refusals)",
                    () => Wisko100SpriteChecks.Lua(report, Path.Combine(work, "w100-sprite-lua")));
                Section("Wisko 1.0.0 decals on large meshes: grid clipping equals the full pass", () => Wisko100DecalGridChecks.Grid(report));
                Section("Wisko 1.0.0 decals: same-look runs share one mesh", () => Wisko100DecalGridChecks.Runs(report));
                Section("Wisko 1.0.0 decals: atlas regions (UV rectangle) and Scene.json", () => Wisko100DecalGridChecks.AtlasRegion(report));
                Section("Wisko 1.0.0 Canvas2D: drawing (fills, lines, circles, text, images, blending, edges)", () => Wisko100CanvasChecks.Drawing(report));
                Section("Wisko 1.0.0 Canvas2D: Scene.json canvas sprites", () => Wisko100CanvasChecks.Saving(report));
                Section("Wisko 1.0.0 Canvas2D: Lua (AddCanvas, object.Canvas, refusals, Stop)", () => Wisko100CanvasChecks.Lua(report, Path.Combine(work, "w100-canvas-lua")));
                Section("Wisko 1.0.0 fullscreen: Exclusive / Borderless preference, screen modes, Rendering tab rows", () => Wisko100CanvasChecks.FullscreenPreference(report));
                Section("Wisko 1.0.0 particles: effects, presets, effect files, the panel's simple keys", () => Wisko100ParticleChecks.Effects(report));
                Section("Wisko 1.0.0 particles and shared materials: Scene.json keys and undo snapshots", () => Wisko100ParticleChecks.Saving(report));
                Section("Wisko 1.0.0 shared materials: the library (load, sync, adopt, names, save rules)", () => Wisko100ParticleChecks.Library(report));
                Section("Wisko 1.0.0 particles and shared materials: the Particles tab and Materials tab rows", () => Wisko100ParticleChecks.Sheets(report));
                Section("Wisko 1.0.0 particles: Part emitters in Play (start, follow, removal, end)", () => Wisko100ParticleChecks.PlayEmitters(report));
                Section("Wisko 1.0.0 particles and shared materials: Lua (object.Particles, AddParticles, Materials, SetSharedMaterial, Stop)",
                    () => Wisko100ParticleChecks.Lua(report, Path.Combine(work, "w100-particles-lua")));
                Section("Wisko 1.0.0 M1 audio: WAV decoding (8/16/24/32-bit, float, channels, 44.1 kHz resampling, refusals)", () => Wisko100AudioChecks.Decoding(report));
                Section("Wisko 1.0.0 M1 audio: the mixer (levels, buses, pitch, loops, fades, pause, spatial, voice limit, limiter, threads)", () => Wisko100AudioChecks.Mixing(report));
                Section("Wisko 1.0.0 M1 audio: bus effects (LowPass, HighPass, Echo, Reverb) measured", () => Wisko100AudioChecks.Effects(report));
                Section("Wisko 1.0.0 M1 audio: OGG Vorbis and MP3 decoding (NVorbis, NLayer)", () => Wisko100AudioChecks.Compressed(report));
                Section("Wisko 1.0.0 M1 audio: project sound files (paths, import, listing, cache, reload)", () => Wisko100AudioChecks.ProjectFiles(report, Path.Combine(work, "w100-audio-files")));
                Section("Wisko 1.0.0 M1 audio: Lua (Audio, Sound, object.Sound, Part sounds in Play, Stop)", () => Wisko100AudioChecks.Lua(report, Path.Combine(work, "w100-audio-lua")));
                Section("Wisko 1.0.0 M1 audio: Scene.json Sound key", () => Wisko100AudioChecks.Saving(report));
                Section("Wisko 1.0.0 M1 audio: the real Windows sound device, silent (master volume 0)", () => Wisko100AudioChecks.Device(report));
                Section("macOS fix pass: editor shortcuts (Windows Ctrl unchanged, macOS Command, layout letters, Save)",
                    () => MacFixPassChecks.Shortcuts(report));
                Section("macOS fix pass: World panel rename takes the OS's text (AZERTY, accents, Unicode, editing keys)",
                    () => MacFixPassChecks.RenameText(report));
                Section("macOS fix pass: starting without a display (bounded wait, clean refusal)", () => MacFixPassChecks.NoDisplay(report));
                Section("macOS fix pass: renderer capabilities (Metal Classic labels, settings kept, notice, New World note)",
                    () => MacFixPassChecks.Capabilities(report));
                Section("macOS fix pass: bgfx vertex budget, MSAA flags, OpenGL frame pacing, texture formats",
                    () => MacFixPassChecks.BudgetPacingFormats(report, Path.Combine(work, "fixpass-formats")));
                Section("Mesh spawning: Add Meshes rests on what the view looks at (baseplate, Parts, walls, slopes), floats only at nothing",
                    () => MeshSpawnChecks.Primitives(report));
                Section("Mesh spawning: Import Model (GLB, glTF, FBX, OBJ, empty) rests the same way; Scene.json keeps the placement",
                    () => MeshSpawnChecks.Models(report, Path.Combine(work, "mesh-spawn")));
                Section("Shader toolchain: Metal shader list, embedded binaries and lock (no shader changed without recompiling)",
                    () => ShaderToolchainChecks.MetalShaders(report));
                Section("Shader toolchain: Universal GLSL sent to the OpenGL driver (30 programs: 0.1.0's 24, 1.0.0's 2 sprite and 4 instanced programs; byte for byte the recorded sources)",
                    () => ShaderToolchainChecks.UniversalGlsl(report));
                Section("Image comparison: differences, PSNR, SSIM, edge mask and heat map (synthetic images)",
                    () => ShaderToolchainChecks.ImageComparison(report, Path.Combine(work, "image-compare")));
                Section("Shader library lint: the shared shading library both backends include (pure functions; GL composition unchanged)",
                    () => ShaderToolchainChecks.SharedLibraryLint(report));
                Section("Universal frame plan: lights per frame and per object, the light layout",
                    () => UniversalPlanChecks.Lights(report));
                Section("Universal frame plan: culling and draw order",
                    () => UniversalPlanChecks.Visibility(report));
                Section("Universal frame plan: sun cascades (0.1.0 golden values), shadow slots and cache signatures",
                    () => UniversalPlanChecks.Shadows(report));
                Section("Universal frame plan: light calibration and frame decisions",
                    () => UniversalPlanChecks.Calibration(report));
                Section("Universal frame plan: materials with missing and broken textures (fake texture factory)",
                    () => UniversalPlanChecks.Materials(report, Path.Combine(work, "plan-materials")));
                Section("Universal conventions: Metal clip depth and texture origin conversions (OpenGL unchanged)",
                    () => UniversalConventionsChecks.Clip(report));
                Section("Universal conventions: Retina 3D resolution policy (ladder, budgets, floor, hysteresis, debounce)",
                    () => UniversalConventionsChecks.Resolution(report));
                Section("Universal on Metal: eligibility (M1+, macOS 15+, formats, 8 GB)",
                    () => UniversalMetalChecks.Eligibility(report));
                Section("Universal on Metal: the crash-loop sentinel (starting, healthy, fatal, Try Again, unreadable)",
                    () => UniversalMetalChecks.Sentinel(report, Path.Combine(work, "metal-sentinel")));
                Section("Universal on Metal: samplers, CPU mips, MSL extraction, fatal codes",
                    () => UniversalMetalChecks.Backend(report));
                Section("Universal on Metal: shader text that must equal OpenGL's (output grade, shadow taps)",
                    () => UniversalMetalChecks.ShaderText(report));
                Section("Universal on Metal: capabilities the panels see",
                    () => UniversalMetalChecks.Capabilities(report));
                Section("Universal on Metal (M6): 3D Resolution preference file (additive, tolerant)",
                    () => UniversalPostChecks.Preferences(report, Path.Combine(work, "m6-preferences")));
                Section("Universal on Metal (M6): the Rendering tab's 3D Resolution row and notes",
                    () => UniversalPostChecks.Panel(report));
                Section("Universal on Metal (M6): GPU class, 3D Resolution setting, F8 resolution cap",
                    () => UniversalPostChecks.Policy(report));
                Section("Universal on Metal (M6): the quality safeguard (estimates, budgets, documented example)",
                    () => UniversalPostChecks.Safeguard(report));
                Section("Universal on Metal (M6): post-processing shader constants equal OpenGL's",
                    () => UniversalPostChecks.ShaderText(report));
                Section("Game Export: settings, names, versions and identifiers", () => Export.GameExportChecks.Settings(report, Path.Combine(work, "export-settings")));
                Section("Game Export: the Game global reaches scene scripts (exported games and Play Mode)", () => Export.GameExportChecks.GameGlobal(report, Path.Combine(work, "export-game-global")));
                Section("Game Export: the Export Game window's settings, files and background jobs", () => Export.ExportWindowChecks.Run(report, Path.Combine(work, "export-window")));
                Section("Game Export: asset discovery and run-time asset paths", () => Export.GameExportChecks.Discovery(report, Path.Combine(work, "export-discovery")));
                Section("Game Export: validation (errors block, warnings explain)", () => Export.GameExportChecks.Validation(report, Path.Combine(work, "export-validation")));
                Section("Game Export: executable, icon, version and manifest", () => Export.GameExportChecks.Executable(report, Path.Combine(work, "export-exe")));
                Section("Game Export: ZIP integrity and archive safety", () => Export.GameExportChecks.Archive(report, Path.Combine(work, "export-zip")));
                Section("Game Export: whole exports (layout, privacy, replace, cancel, recovery, determinism)",
                    () => Export.GameExportChecks.Exports(report, Path.Combine(work, "export-full")));
                Section("Developer build: the build stamp, About Wisko and the public install's guard",
                    () => DeveloperBuildChecks.Run(report, Path.Combine(work, "dev-build")));
            }
        }
        finally
        {
            if (!keep)
            {
                TryDelete(work);
            }
            else
            {
                Console.WriteLine($"\nWork folder kept: {work}");
            }
        }

        return report.PrintSummary() ? 0 : 1;
    }

    private static string? ValueOf(string[] args, string option)
    {
        var index = Array.IndexOf(args, option);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[INFO] Could not remove the work folder {folder}: {ex.Message}");
        }
    }
}
