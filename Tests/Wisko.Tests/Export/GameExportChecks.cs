using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Wisko.Engine.Export;
using Wisko.Engine.Projects;
using Wisko.Engine.Runtime;
using Wisko.Engine.World;

namespace Wisko.Tests.Export;

/// <summary>
/// Game Export V1 checks (headless): settings and identifiers, asset discovery, validation, the executable's resources,
/// the ZIP, and whole exports of the reference game (preservation, replacing, cancelling, recovering from a failure,
/// repeated exports, determinism, and that the project and personal data stay out of the game).
/// </summary>
internal static class GameExportChecks
{
    // ---- Settings

    public static void Settings(TestReport report, string dir)
    {
        Directory.CreateDirectory(dir);
        var defaults = ExportSettings.DefaultsFor("Poly Metropolitan", "42fc3112-aaaa-bbbb-cccc-000000000000");
        report.Check("Defaults: executable name from the game's name", defaults.ExecutableName == "PolyMetropolitan", defaults.ExecutableName);
        report.Check("Defaults: game id is the name's slug and the project id's first 8 characters",
            defaults.GameId == "poly-metropolitan-42fc3112" && GameManifest.CheckGameId(defaults.GameId) is null, defaults.GameId);
        report.Check("Defaults: an installer identity (GUID) and the Documents export folder",
            Guid.TryParse(defaults.InstallerId, out _) && defaults.OutputDirectory.EndsWith("Wisko Exports", StringComparison.Ordinal));
        report.Check("Executable name: punctuation and non-ASCII letters dropped, never empty",
            ExportSettings.ExecutableNameFrom("My game: part 2!") == "MyGamePart2" && ExportSettings.ExecutableNameFrom("!!!") == "Game"
            && ExportSettings.ExecutableNameFrom(new string('a', 100)).Length == 64);
        report.Check("Game id: always valid, even from a name without letters",
            GameManifest.CheckGameId(ExportSettings.GameIdFrom("???", null)) is null && GameManifest.CheckGameId(ExportSettings.GameIdFrom(new string('x', 200), "abc")) is null);

        var versions = new (string Text, bool Valid)[]
        {
            ("1.0.0", true), ("1.2.3.4", true), ("1.0.0-beta.1", true), ("0.0.1", true), ("1.0", false), ("1.0.0.0.0", false),
            ("70000.0.0", false), ("1.0.0-", false), ("v1.0.0", false), ("1.0.0 beta", false), ("", false), ("1.-1.0", false)
        };
        var wrong = versions.Where(v => ExportSettings.TryParseVersion(v.Text, out _, out _) != v.Valid).Select(v => v.Text).ToList();
        report.Check("Versions: three or four numbers up to 65535, an optional -suffix", wrong.Count == 0, string.Join(", ", wrong));
        ExportSettings.TryParseVersion("2.5.7-rc1", out var numbers, out var suffix);
        report.Check("Versions: the numbers for Windows' file version", numbers.SequenceEqual([2, 5, 7, 0]) && suffix == "rc1");

        var badNames = new[] { "", "CON", "con.txt", "Runtime", "a/b", "name.", " lead", "naïve", new string('a', 65), "a:b" };
        var accepted = badNames.Where(n => ExportValidator.ExecutableNameProblem(n) is null).ToList();
        report.Check("Executable names: reserved, unsafe, too long or non-ASCII names refused", accepted.Count == 0, string.Join(", ", accepted));
        report.Check("Executable names: ordinary names accepted",
            new[] { "PolyMetropolitan", "My Game (2)", "game_1.2", "Z" }.All(n => ExportValidator.ExecutableNameProblem(n) is null));

        // Saving and loading.
        var saved = defaults with { Publisher = "Studio", Display = defaults.Display with { WindowMode = GameWindowMode.Borderless, Width = 1600, Height = 900 } };
        report.Check("Save: ExportSettings.json written", saved.TrySave(dir, out var saveError), saveError);
        var loaded = ExportSettings.Load(dir, "ignored", null, out var exists, out var problem);
        report.Check("Load: the same settings come back", exists && loaded is not null && loaded.ToJson() == saved.ToJson(), problem);
        File.WriteAllText(Path.Combine(dir, ExportSettings.FileName), """{ "FormatVersion": 1, "Name": "Hand Made", "Version": "2.0.0" }""");
        var filled = ExportSettings.Load(dir, "Project", "0123abcd-0000", out _, out _);
        report.Check("Load: a hand-written file gets its missing identifiers (made once)",
            filled is { ExecutableName: "HandMade", GameId: "hand-made-0123abcd", Version: "2.0.0" } && Guid.TryParse(filled.InstallerId, out _), filled?.GameId);
        File.WriteAllText(Path.Combine(dir, ExportSettings.FileName), """{ "FormatVersion": 9, "Name": "Future" }""");
        report.Check("Load: a newer format is refused with the reason (and not overwritten)",
            ExportSettings.Load(dir, "P", null, out _, out var newer) is null && newer!.Contains("newer", StringComparison.Ordinal)
            && File.ReadAllText(Path.Combine(dir, ExportSettings.FileName)).Contains("Future", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(dir, ExportSettings.FileName), "{ not json");
        report.Check("Load: damaged JSON is refused with the reason (and the file is kept)",
            ExportSettings.Load(dir, "P", null, out _, out var damaged) is null && damaged is not null
            && File.ReadAllText(Path.Combine(dir, ExportSettings.FileName)) == "{ not json");
        File.Delete(Path.Combine(dir, ExportSettings.FileName));
        report.Check("Load: no file gives the defaults (exists = false)", ExportSettings.Load(dir, "Fresh Game", null, out var none, out _) is { Name: "Fresh Game" } && !none);
        report.Check("Fingerprint: the output folder (a path of this computer) does not change it",
            GameExporter.SettingsFingerprint(saved) == GameExporter.SettingsFingerprint(saved with { OutputDirectory = @"Z:\Elsewhere" })
            && GameExporter.SettingsFingerprint(saved) != GameExporter.SettingsFingerprint(saved with { Version = "9.9.9" }));
        report.Check("Scrubbing: local paths and user folders become <local path>",
            ExportValidator.ScrubLocalPaths(@"could not write C:\Users\someone\My Documents\x.txt now") == "could not write <local path> now"
            && ExportValidator.ScrubLocalPaths(@"Access to the path 'D:\Games\Out\Game' is denied.") == "Access to the path '<local path>' is denied."
            && !ExportValidator.ScrubLocalPaths("/Users/someone/game and /home/other/x").Contains("someone", StringComparison.Ordinal));
    }

    // ---- The Game global reaches scene scripts

    private sealed class TestGameHost : Wisko.Engine.Scripting.IScriptGameHost
    {
        public string Name => "Host Test";
        public string Version => "3.2.1";
        public bool IsExported => true;
        public bool Fullscreen { get; set; }
        public int QuitRequests { get; private set; }
        public void RequestQuit() => QuitRequests++;
    }

    public static void GameGlobal(TestReport report, string dir)
    {
        var root = Path.Combine(dir, "Project");
        Write(root, "Assets/Scripts/G.lua", Encoding.UTF8.GetBytes("""
            function Start()
              print("game " .. Game.Name .. " " .. Game.Version .. " " .. tostring(Game.IsExported))
              Game.Fullscreen = true
              Game.Quit()
            end
            """));
        var part = new Part("Host", Wisko.Engine.Math.Vector3.Zero, new Wisko.Engine.Math.Vector3(1f, 1f, 1f), new Wisko.Engine.Math.Vector3(1f, 1f, 1f), anchored: true);
        ScriptReference.TryCreate("Assets/Scripts/G.lua", out var script);
        part.Scripts.Add(script!);
        var host = new TestGameHost();
        var lines = new List<string>();
        using (var runtime = new Wisko.Engine.Scripting.SceneScriptRuntime(root, [part],
                   new Wisko.Engine.Scripting.LuaScriptRuntimeOptions { Game = host, Log = m => { lock (lines) lines.Add(m.Text); } }))
        {
            runtime.Start();
            runtime.Update(1.0 / 60.0);
        }

        report.Check("Game global: a scene script sees the host's name, version and IsExported", lines.Any(l => l.Contains("game Host Test 3.2.1 true", StringComparison.Ordinal)),
            string.Join(" / ", lines));
        report.Check("Game global: Game.Fullscreen and Game.Quit() reach the host", host.Fullscreen && host.QuitRequests == 1);
    }

    // ---- Discovery

    public static void Discovery(TestReport report, string dir)
    {
        var root = Path.Combine(dir, "Project");
        MakeMinimalProject(root);
        Write(root, "Assets/Textures/Used.png", [1]);
        Write(root, "Assets/Textures/Unused.png", [2]);
        Write(root, "Assets/Textures/Ads/Ad1.png", [3]);
        Write(root, "Assets/Textures/Ads/Ad2.png", [4]);
        Write(root, "Assets/Sounds/Step.wav", [5]);
        Write(root, "Assets/Materials/Stone.material.json", Encoding.UTF8.GetBytes("""{ "Name": "Stone", "BaseColorTexture": "Assets/Textures/Stone.png" }"""));
        Write(root, "Assets/Textures/Stone.png", [6]);
        Write(root, "Assets/Scripts/Lib/Tools.lua", Encoding.UTF8.GetBytes("return {}"));
        Write(root, "Assets/Scripts/Main.lua", Encoding.UTF8.GetBytes("""
            local Tools = require("Lib.Tools")
            local Day = require("Wisko.DayNight")
            local Gone = require("Missing.Module")
            Audio.Play("Assets/Sounds/Step.wav")
            -- Audio.Play("Assets/Sounds/Commented.wav")
            local ad = "Assets/Textures/Ads/Ad" .. n .. ".png"
            local folder = 'Assets/Music/'
            local missing = "Assets/Textures/NotThere.png"
            """));
        File.WriteAllText(Path.Combine(root, "UI.json"), """{ "Elements": [ { "Type": "Image", "Image": "Assets/Textures/Used.png" } ] }""");
        var catalog = AssetCatalog.Discover(root);
        bool Ref(string path) => catalog.References.Any(r => r.Path == path);
        report.Check("Discovery: every file in Assets, sorted", catalog.Files.Count == 9 && catalog.Files.Select(f => f.Path).SequenceEqual(catalog.Files.Select(f => f.Path).Order(StringComparer.Ordinal)),
            string.Join(", ", catalog.Files.Select(f => f.Path)));
        report.Check("Discovery: kinds (texture, sound, script, material)",
            AssetCatalog.KindOf("Assets/A.png") == AssetKind.Texture && AssetCatalog.KindOf("Assets/A.wav") == AssetKind.Sound
            && AssetCatalog.KindOf("Assets/A.lua") == AssetKind.Script && AssetCatalog.KindOf("Assets/Materials/A.material.json") == AssetKind.Material
            && AssetCatalog.KindOf("Assets/Effects/A.particles.json") == AssetKind.Effect && AssetCatalog.KindOf("Assets/M/A.glb") == AssetKind.Model);
        report.Check("Discovery: a GUI image, a material's texture and a script's literal path are references",
            Ref("Assets/Textures/Used.png") && Ref("Assets/Textures/Stone.png") && Ref("Assets/Sounds/Step.wav"));
        report.Check("Discovery: a path in a Lua comment is not a reference", !Ref("Assets/Sounds/Commented.wav"));
        report.Check("Discovery: paths built at run time are dynamic prefixes",
            catalog.DynamicPrefixes.Any(p => p.Path == "Assets/Textures/Ads/Ad") && catalog.DynamicPrefixes.Any(p => p.Path == "Assets/Music/"),
            string.Join(", ", catalog.DynamicPrefixes.Select(p => p.Path)));
        var used = catalog.Files.Where(catalog.IsUsed).Select(f => f.Path).ToHashSet();
        report.Check("Discovery: files under a dynamic prefix count as used; unreferenced ones do not",
            used.Contains("Assets/Textures/Ads/Ad1.png") && used.Contains("Assets/Textures/Ads/Ad2.png") && !used.Contains("Assets/Textures/Unused.png"));
        report.Check("Discovery: scripts are always used (require can name any module)", used.Contains("Assets/Scripts/Lib/Tools.lua"));
        report.Check("Discovery: missing files and modules are reported, built-in Wisko modules are not",
            catalog.Missing.Any(m => m.Path == "Assets/Textures/NotThere.png" && m.Line == 8)
            && catalog.Missing.Any(m => m.Path == "Assets/Scripts/Missing/Module.lua")
            && !catalog.Missing.Any(m => m.Path.Contains("DayNight", StringComparison.Ordinal))
            && !catalog.Missing.Any(m => m.Path.Contains("Tools", StringComparison.Ordinal)),
            string.Join(", ", catalog.Missing.Select(m => m.Path)));
        report.Check("Discovery: the project's own files outside Assets are listed (never packaged)",
            catalog.RootEntries.Contains("project.json") && catalog.RootEntries.Contains("Scene.json"));

        // A link inside Assets is never followed (when this computer allows creating one without rights).
        var linkTarget = Path.Combine(dir, "Outside");
        Directory.CreateDirectory(linkTarget);
        File.WriteAllText(Path.Combine(linkTarget, "secret.txt"), "outside the project");
        var link = Path.Combine(root, "Assets", "Linked");
        if (TryCreateJunction(link, linkTarget))
        {
            var withLink = AssetCatalog.Discover(root);
            report.Check("Discovery: a link (junction) in Assets is listed and not followed",
                withLink.Links.Contains("Assets/Linked") && !withLink.Files.Any(f => f.Path.Contains("secret", StringComparison.Ordinal)));
            Directory.Delete(link);
        }
        else
        {
            TestReport.Info("Discovery: a junction could not be made here; the link check did not run");
        }
    }

    // ---- Validation

    public static void Validation(TestReport report, string dir)
    {
        var root = Path.Combine(dir, "Project");
        MakeMinimalProject(root);
        Write(root, "Assets/Scripts/Main.lua", Encoding.UTF8.GetBytes("function Start() print('hi') end"));
        var template = FakeTemplate(Path.Combine(dir, "Template"));
        var environment = new ExportEnvironment(ExportEnvironment.WiskoVersion, null, template, null, InnoSetupCompiler: null);
        var output = Path.Combine(dir, "Out");
        var settings = ExportSettings.DefaultsFor("Validation Game", "abcdef12") with { OutputDirectory = output, MakeZip = true };
        ExportValidation Run(ExportSettings s, bool replace = false, ExportEnvironment? e = null) => ExportValidator.Validate(root, s, e ?? environment, replace);
        bool Has(ExportValidation v, string code, ExportIssueSeverity severity) => v.Issues.Any(i => i.Code == code && i.Severity == severity);

        var clean = Run(settings);
        report.Check("Validation: a sound project has no errors", !clean.HasErrors, string.Join(" | ", clean.Errors));
        report.Check("Validation: the plan names the game folder and the ZIP",
            clean.Plan is { } plan && plan.GameFolder == Path.GetFullPath(Path.Combine(output, "ValidationGame")) && plan.ZipPath!.EndsWith("ValidationGame-1.0.0-windows-x64.zip", StringComparison.Ordinal));
        report.Check("Validation: a size estimate", clean.EstimatedFolderBytes > 0 && clean.EstimatedZipBytes > 0);

        report.Check("Errors: no name, a bad executable name, version or game id",
            Has(Run(settings with { Name = " " }), "name", ExportIssueSeverity.Error)
            && Has(Run(settings with { ExecutableName = "CON" }), "executable-name", ExportIssueSeverity.Error)
            && Has(Run(settings with { Version = "1.0" }), "version", ExportIssueSeverity.Error)
            && Has(Run(settings with { GameId = "Bad Id" }), "game-id", ExportIssueSeverity.Error));
        report.Check("Errors: another platform, a display size out of range, another startup scene",
            Has(Run(settings with { Platform = "macos-arm64" }), "platform", ExportIssueSeverity.Error)
            && Has(Run(settings with { Display = settings.Display with { Width = 100 } }), "display", ExportIssueSeverity.Error)
            && Has(Run(settings with { Startup = settings.Startup with { StartupScene = "Level2.json" } }), "startup-scene", ExportIssueSeverity.Error));
        report.Check("Warning: a Development build says what it shows", Has(Run(settings with { Configuration = GameBuildConfiguration.Development }), "development", ExportIssueSeverity.Warning));

        // Icons.
        Write(root, "Assets/Small.png", IconImages.EncodePng(ExportReferenceGame.Checker(32, 4)));
        Write(root, "Assets/NotPng.png", Encoding.UTF8.GetBytes("text"));
        report.Check("Icon: a small icon is a warning, a non-PNG or missing one an error",
            Has(Run(settings with { Icon = "Assets/Small.png" }), "icon", ExportIssueSeverity.Warning)
            && Has(Run(settings with { Icon = "Assets/NotPng.png" }), "icon", ExportIssueSeverity.Error)
            && Has(Run(settings with { Icon = "Assets/None.png" }), "icon", ExportIssueSeverity.Error)
            && Has(Run(settings with { Icon = "../outside.png" }), "icon", ExportIssueSeverity.Error));

        // Scripts.
        Write(root, "Assets/Scripts/Broken.lua", Encoding.UTF8.GetBytes("function Start()\n  local x = \nend"));
        var broken = Run(settings);
        report.Check("Lua: a syntax error blocks the export, with the file and line",
            broken.Issues.Any(i => i.Code == "script-syntax" && i.Severity == ExportIssueSeverity.Error && i.Subject == "Assets/Scripts/Broken.lua" && i.Message.Contains(":3:", StringComparison.Ordinal)),
            string.Join(" | ", broken.Errors));
        File.Delete(Path.Combine(root, "Assets", "Scripts", "Broken.lua"));

        // Missing references.
        File.WriteAllText(Path.Combine(root, "UI.json"), """{ "Elements": [ { "Type": "Image", "Image": "Assets/Textures/Gone.png" } ] }""");
        Write(root, "Assets/Scripts/Loader.lua", Encoding.UTF8.GetBytes("""local s = "Assets/Sounds/Gone.wav" """));
        var missing = Run(settings);
        report.Check("References: a missing file the GUI uses is an error; one a script names is a warning",
            missing.Issues.Any(i => i.Code == "asset-missing" && i.Subject == "Assets/Textures/Gone.png")
            && missing.Issues.Any(i => i.Code == "asset-missing-script" && i.Severity == ExportIssueSeverity.Warning && i.Subject == "Assets/Sounds/Gone.wav"));
        File.Delete(Path.Combine(root, "UI.json"));
        File.Delete(Path.Combine(root, "Assets", "Scripts", "Loader.lua"));

        // Private files and personal paths.
        Write(root, "Assets/Keys/server.pem", Encoding.UTF8.GetBytes("-----BEGIN PRIVATE KEY-----"));
        Write(root, "Assets/.env", Encoding.UTF8.GetBytes("TOKEN=x"));
        var secrets = Run(settings);
        report.Check("Private files: a key and an .env file block the export",
            secrets.Issues.Count(i => i.Code == "private-file" && i.Severity == ExportIssueSeverity.Error) == 2, string.Join(" | ", secrets.Errors));
        var excluded = Run(settings with { Exclude = ["Assets/Keys", "Assets/.env"] });
        report.Check("Private files: excluded ones are left out (and listed as excluded)",
            !excluded.Issues.Any(i => i.Code == "private-file") && excluded.Left.Count(l => l.Reason == ExportValidator.LeftExcluded) == 2);
        Directory.Delete(Path.Combine(root, "Assets", "Keys"), true);
        File.Delete(Path.Combine(root, "Assets", ".env"));
        Write(root, "Assets/Data/config.json", Encoding.UTF8.GetBytes("""{ "Path": "C:\\Users\\someone\\Desktop\\level.json" }"""));
        report.Check("Personal paths: a user folder path in a data file is a warning", Has(Run(settings), "local-path", ExportIssueSeverity.Warning));
        File.Delete(Path.Combine(root, "Assets", "Data", "config.json"));
        report.Check("Junk: operating-system files are left out and listed",
            ExportValidator.IsSystemJunk("Thumbs.db") && ExportValidator.IsSystemJunk(".DS_Store") && !ExportValidator.IsSystemJunk("Tree.png"));

        // Output folder.
        report.Check("Output: inside the project is refused", Has(Run(settings with { OutputDirectory = Path.Combine(root, "Exports") }), "output-in-project", ExportIssueSeverity.Error));
        report.Check("Output: the project folder's parent with the project's own name is refused",
            Has(Run(settings with { OutputDirectory = dir, ExecutableName = "Project" }), "output-contains-project", ExportIssueSeverity.Error));
        report.Check("Output: Windows' folder and a drive's root are refused",
            Has(Run(settings with { OutputDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Games") }), "output-system", ExportIssueSeverity.Error)
            && Has(Run(settings with { OutputDirectory = Path.GetPathRoot(dir)! }), "output-folder", ExportIssueSeverity.Error));
        report.Check("Output: a relative folder is refused", Has(Run(settings with { OutputDirectory = "Exports" }), "output-folder", ExportIssueSeverity.Error));
        Directory.CreateDirectory(Path.Combine(output, "ValidationGame"));
        File.WriteAllText(Path.Combine(output, "ValidationGame", "mine.txt"), "someone's own folder");
        report.Check("Output: a folder of the same name that Wisko did not make is never replaced (even with Replace)",
            Has(Run(settings, replace: true), "output-occupied", ExportIssueSeverity.Error));
        Directory.CreateDirectory(Path.Combine(output, "ValidationGame", "Content"));
        File.WriteAllText(Path.Combine(output, "ValidationGame", "Content", GameManifest.FileName), "{}");
        File.WriteAllText(Path.Combine(output, "ValidationGame", "Content", GameExporter.BuildFileName), "{}");
        report.Check("Output: an earlier export that doesn't say which game it is is never replaced (Workspace V1)",
            Has(Run(settings, replace: true), "output-other-game", ExportIssueSeverity.Error));

        // An earlier export of this game: its build file records the game id (every Wisko export does).
        File.WriteAllText(Path.Combine(output, "ValidationGame", "Content", GameExporter.BuildFileName), $$"""{ "Format": "wisko-build", "GameId": "{{settings.GameId}}" }""");
        report.Check("Output: an earlier export needs Replace; with it, it is replaced when the new one is complete",
            Has(Run(settings), "output-exists", ExportIssueSeverity.Error) && Has(Run(settings, replace: true), "output-replace", ExportIssueSeverity.Info)
            && !Run(settings, replace: true).HasErrors);
        Directory.Delete(output, true);

        // Runtime and tools.
        report.Check("Runtime: none found is an error that says how to get it",
            Run(settings, e: environment with { Template = null, TemplateProblem = "not installed" }).Issues.Any(i => i.Code == "runtime-missing" && i.Advice!.Contains("build-player-runtime", StringComparison.Ordinal)));
        report.Check("Runtime: another version than the editor's is an error", Has(Run(settings, e: environment with { EditorVersion = "9.9.9" }), "runtime-version", ExportIssueSeverity.Error));
        Write(dir, "SameEngine/Wisko.Engine.dll", [4, 5, 6]);
        Write(dir, "OtherEngine/Wisko.Engine.dll", [4, 5, 7]);
        report.Check("Runtime: built from the editor's own engine, no engine issue",
            !Run(settings, e: environment with { EditorEngineAssembly = Path.Combine(dir, "SameEngine", "Wisko.Engine.dll") }).Issues.Any(i => i.Code == "runtime-engine"));
        report.Check("Runtime: built from other engine code than the editor's (a stale runtime) is an error, not a warning",
            Has(Run(settings, e: environment with { EditorEngineAssembly = Path.Combine(dir, "OtherEngine", "Wisko.Engine.dll") }), "runtime-engine", ExportIssueSeverity.Error));
        File.Delete(Path.Combine(template.Folder, "Runtime", "Wisko.Player.dll"));
        report.Check("Runtime: a missing runtime file is an error", Has(Run(settings), "runtime-damaged", ExportIssueSeverity.Error));
        report.Check("Installer: without Inno Setup, asking for one is an error (the folder and ZIP do not need it)",
            Has(Run(settings with { MakeInstaller = true }), "installer-tool", ExportIssueSeverity.Error));
        report.Check("Not a project: a folder without project.json is refused",
            ExportValidator.Validate(Path.Combine(dir, "Template"), settings, environment, false).Issues.Any(i => i.Code == "project"));
    }

    // ---- Executable

    public static void Executable(TestReport report, string dir)
    {
        Directory.CreateDirectory(dir);
        var square = IconImages.Square(new RgbaImage(2, 1, [255, 0, 0, 255, 0, 255, 0, 255]));
        report.Check("Icon: a wide picture is centred on a transparent square",
            square.Width == 2 && square.Height == 2 && square.Pixels[3] == 255 && square.Pixels[11] == 0);
        var badge = ExportReferenceGame.Badge(256);
        var set = IconImages.IconSet(badge);
        report.Check("Icon: seven sizes, 256 down to 16", set.Select(i => i.Width).SequenceEqual(IconImages.IconSizes) && set.All(i => i.Width == i.Height));
        var png = IconImages.EncodePng(badge);
        var decoded = IconImages.DecodePng(png);
        report.Check("Icon: the PNG writer round-trips every pixel", decoded.Width == 256 && decoded.Pixels.AsSpan().SequenceEqual(badge.Pixels));
        report.Check("Icon: the PNG writer is deterministic", IconImages.EncodePng(badge).AsSpan().SequenceEqual(png));
        var ico = IconImages.EncodeIco(set);
        report.Check("Icon: .ico header with seven entries, 256 stored as PNG",
            BitConverter.ToUInt16(ico, 2) == 1 && BitConverter.ToUInt16(ico, 4) == 7 && ico[6] == 0 && ico[BitConverter.ToInt32(ico, 18)] == 0x89);
        report.Check("Icon: a 16 x 16 entry is a 32-bit DIB with its mask",
            IconImages.EncodeDib(set[^1]).Length == 40 + 16 * 16 * 4 + 4 * 16);

        var host = AppHostForTests();
        if (host is null)
        {
            report.Check("Executable: the .NET application host is available", false, "no apphost.exe in the player runtime or the .NET host pack");
            return;
        }

        var hostBytes = File.ReadAllBytes(host);
        var copy = (byte[])hostBytes.Clone();
        GameExecutableWriter.SetAppPath(copy, GameExecutableWriter.PlayerAppPath);
        report.Check("App path: the placeholder is replaced by Runtime\\Wisko.Player.dll",
            GameExecutableWriter.ReadAppPath(copy, hostBytes) == GameExecutableWriter.PlayerAppPath);
        var threw = false;
        try
        {
            GameExecutableWriter.SetAppPath(copy, GameExecutableWriter.PlayerAppPath);
        }
        catch (InvalidDataException)
        {
            threw = true;
        }

        report.Check("App path: a host without the placeholder is refused", threw);
        var exe = Path.Combine(dir, "Reference Game.exe");
        var info = new GameExecutableInfo("Reference Game", "Reference Game", "2.3.4-beta", "Wisko Tests", "A test game", "(c) nobody");
        GameExecutableWriter.Write(host, exe, info, set);
        var pe = PeFile.Read(exe);
        var resources = pe.Resources();
        report.Check("Executable: 64-bit Windows GUI program (no console window)", pe.Machine == PeFile.MachineX64 && pe.Subsystem == PeFile.SubsystemGui);
        report.Check("Executable: icon pictures, icon group, version and manifest resources",
            resources.Count(r => r.Type == "3") == 7 && resources.Any(r => r.Type == "14") && resources.Any(r => r.Type == "16") && resources.Any(r => r.Type == "24"),
            string.Join(", ", resources.Select(r => r.Type).Distinct()));
        var manifest = Encoding.UTF8.GetString(resources.First(r => r.Type == "24").Data);
        report.Check("Executable: the manifest asks for no administrator rights (asInvoker)",
            manifest.Contains("level=\"asInvoker\"", StringComparison.Ordinal) && !manifest.Contains("requireAdministrator", StringComparison.Ordinal));
        var version = FileVersionInfo.GetVersionInfo(exe);
        report.Check("Executable: Windows shows the game's name, version, publisher and copyright",
            version.ProductName == "Reference Game" && version.ProductVersion == "2.3.4-beta" && version.CompanyName == "Wisko Tests"
            && version.LegalCopyright == "(c) nobody" && version.FileMajorPart == 2 && version.FileMinorPart == 3 && version.FileBuildPart == 4
            && version.OriginalFilename == "Reference Game.exe",
            $"{version.ProductName} {version.ProductVersion} {version.CompanyName} {version.FileVersion}");
        report.Check("Executable: nothing but the app path, subsystem and resources changed (same code)",
            pe.ImportedDlls().SequenceEqual(PeFile.Read(host).ImportedDlls()));
        report.Check("Windows libraries: the Visual C++ runtime is never mistaken for part of Windows",
            PeFile.IsVisualCppRuntimeDll("VCRUNTIME140.dll") && !PeFile.IsWindowsSystemDll("VCRUNTIME140.dll") && !PeFile.IsWindowsSystemDll("MSVCP140.dll")
            && PeFile.IsWindowsSystemDll("KERNEL32.dll") && PeFile.IsWindowsSystemDll("api-ms-win-crt-runtime-l1-1-0.dll"));
    }

    // ---- ZIP

    public static void Archive(TestReport report, string dir)
    {
        var folder = Path.Combine(dir, "Game");
        Write(folder, "Game.exe", [1, 2, 3]);
        Write(folder, "Content/Project/Scene.json", Encoding.UTF8.GetBytes("[]"));
        Write(folder, "Content/Project/Assets/Textures/A.png", new byte[5000]);
        Write(folder, "Runtime/x.dll", Encoding.UTF8.GetBytes(new string('z', 10000)));
        var first = Path.Combine(dir, "first.zip");
        var second = Path.Combine(dir, "second.zip");
        GameArchive.Write(folder, "Game", first);
        Thread.Sleep(1100);
        File.SetLastWriteTimeUtc(Path.Combine(folder, "Game.exe"), DateTime.UtcNow);
        GameArchive.Write(folder, "Game", second);
        report.Check("ZIP: the same folder gives the same bytes (fixed order and dates)", File.ReadAllBytes(first).AsSpan().SequenceEqual(File.ReadAllBytes(second)));
        var hashes = GameArchive.ListFiles(folder).ToDictionary(f => f.Relative, f => PlayerRuntimeTemplate.Sha256Of(f.Full), StringComparer.Ordinal);
        report.Check("ZIP: reading it back matches every file", GameArchive.Verify(first, "Game", hashes).Count == 0);
        using (var zip = ZipFile.OpenRead(first))
        {
            report.Check("ZIP: everything is under the game's folder; pictures are stored, the rest deflated",
                zip.Entries.All(e => e.FullName.StartsWith("Game/", StringComparison.Ordinal))
                && zip.GetEntry("Game/Content/Project/Assets/Textures/A.png")!.CompressedLength == 5000
                && zip.GetEntry("Game/Runtime/x.dll")!.CompressedLength < 1000);
        }

        var changed = new Dictionary<string, string>(hashes) { ["Runtime/x.dll"] = new string('0', 64), ["Extra.txt"] = new string('0', 64) };
        var problems = GameArchive.Verify(first, "Game", changed);
        report.Check("ZIP: a changed or missing file is caught", problems.Any(p => p.Contains("changed", StringComparison.Ordinal)) && problems.Any(p => p.Contains("missing", StringComparison.Ordinal)),
            string.Join("; ", problems));

        var unsafeNames = new[] { "../evil.txt", "Game/../../evil.txt", "/abs.txt", "C:/x.txt", "Game\\x.txt", "Game/./x", "Game//x", "Game/con.", "Game/a:b" };
        report.Check("Entry names: traversal, rooted, drive, backslash and empty parts are unsafe",
            unsafeNames.All(n => !GameArchive.IsSafeEntryName(n)) && GameArchive.IsSafeEntryName("Game/Content/Project/Scene.json"));
        var evil = Path.Combine(dir, "evil.zip");
        using (var zip = ZipFile.Open(evil, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(zip.CreateEntry("Game/ok.txt").Open()))
            {
                w.Write("ok");
            }

            using (var w = new StreamWriter(zip.CreateEntry("Game/../../escaped.txt").Open()))
            {
                w.Write("escaped");
            }
        }

        var target = Path.Combine(dir, "extract");
        var refused = false;
        try
        {
            GameArchive.ExtractSafely(evil, target);
        }
        catch (InvalidDataException)
        {
            refused = true;
        }

        report.Check("Extracting: an archive with a traversal entry is refused before anything is written",
            refused && !Directory.Exists(target) && !File.Exists(Path.Combine(dir, "escaped.txt")) && !File.Exists(Path.Combine(Path.GetDirectoryName(dir)!, "escaped.txt")));
        report.Check("Verify: the traversal entry is reported as unsafe", GameArchive.Verify(evil, "Game", new Dictionary<string, string>()).Any(p => p.Contains("unsafe", StringComparison.Ordinal)));
        GameArchive.ExtractSafely(first, target);
        report.Check("Extracting: a game ZIP unpacks to the same files",
            GameArchive.ListFiles(Path.Combine(target, "Game")).All(f => hashes.TryGetValue(f.Relative, out var h) && h == PlayerRuntimeTemplate.Sha256Of(f.Full)));
    }

    // ---- Whole exports

    public static void Exports(TestReport report, string dir)
    {
        var environment = ExportEnvironment.Current();
        if (environment.Template is null)
        {
            report.Check("Export: the player runtime is built (scripts\\build-player-runtime.ps1)", false, environment.TemplateProblem);
            return;
        }

        report.Check("Export: the player runtime is whole (every file's SHA-256)", environment.Template.Verify(hashes: true).Count == 0);
        var projects = Path.Combine(dir, "Projects");
        var project = ExportReferenceGame.Create(projects, ExportReferenceGame.ProjectName, out var createError);
        if (project is null)
        {
            report.Check("Export: the reference game is created", false, createError);
            return;
        }

        // A save of the developer's own (it must never go into the game) and the editor's own files.
        Write(project.FolderPath, "Saves/progress.json", Encoding.UTF8.GetBytes("""{ "developer": "own save" }"""));
        var root = project.FolderPath;
        var output = Path.Combine(dir, "Exports");
        var settings = ExportSettings.Load(root, project.Name, project.Id, out _, out _)! with { OutputDirectory = output, MakeZip = true, MakeInstaller = false };
        settings.TrySave(root, out _);
        var before = HashFolder(root);
        var progress = new List<ExportProgress>();
        var result = new GameExporter(environment, p => { lock (progress) progress.Add(p); }).Export(new ExportRequest(root, settings, ReplaceExisting: false));
        report.Check("Export: the reference game exports", result.Succeeded, result.Failure + " " + string.Join(" | ", result.Issues.Where(i => i.Severity == ExportIssueSeverity.Error)));
        if (!result.Succeeded)
        {
            return;
        }

        var game = result.GameFolder!;
        report.Check("Export: progress goes forward from 0 to 1 through the steps",
            progress.Count > 5 && progress[0].Fraction == 0 && progress[^1].Fraction == 1 && progress.Zip(progress.Skip(1)).All(p => p.Second.Fraction >= p.First.Fraction - 1e-9));
        report.Check("Layout: the executable, Runtime, Content and Licenses",
            File.Exists(Path.Combine(game, "ExportReference.exe")) && Directory.Exists(Path.Combine(game, "Runtime")) && File.Exists(Path.Combine(game, "Content", GameManifest.FileName))
            && File.Exists(Path.Combine(game, "Licenses", "Wisko Engine", "LICENSE.txt")) && File.Exists(Path.Combine(game, "Licenses", "Wisko Engine", "dotnet", "THIRD-PARTY-NOTICES.TXT")));
        report.Check("Layout: no editor-only libraries (file dialogs, Assimp) and no debug symbols",
            !File.Exists(Path.Combine(game, "Runtime", "nfd.dll")) && !File.Exists(Path.Combine(game, "Runtime", "Assimp64.dll"))
            && !Directory.EnumerateFiles(game, "*.pdb", SearchOption.AllDirectories).Any() && !File.Exists(Path.Combine(game, "Runtime", "Wisko.exe")));
        report.Check("Native libraries: nothing but Windows and the game's own files is needed (no Visual C++ runtime)",
            GameExporter.NativeDependencyProblems(Path.Combine(game, "Runtime")) is { Count: 0 });
        var content = Path.Combine(game, "Content", "Project");
        report.Check("Content: no project.json, developer saves, thumbnails, export settings or journals",
            !File.Exists(Path.Combine(content, "project.json")) && !Directory.Exists(Path.Combine(content, "Saves")) && !File.Exists(Path.Combine(content, "Thumbnail.png"))
            && !File.Exists(Path.Combine(content, ExportSettings.FileName)) && !Directory.EnumerateFiles(game, ".wisko-*", SearchOption.AllDirectories).Any());
        report.Check("Content: models are cooked, the original model files stay behind",
            File.Exists(Path.Combine(content, "Cooked", "Assets", "Models", "Box", "Box.glb.wiskomodel")) && !Directory.EnumerateFiles(content, "*.glb", SearchOption.AllDirectories).Any()
            && result.CookedModels == 2);
        report.Check("Content: scripts, the module, the sound, textures, the material and the effect are there",
            new[] { "Assets/Scripts/Main.lua", "Assets/Scripts/Lib/Util.lua", "Assets/Sounds/Chime.wav", "Assets/Textures/Checker.png", "Assets/Textures/Badge.png",
                    "Assets/Materials/Checker.material.json", "Assets/Effects/Sparks.particles.json", "Scene.json", "UI.json" }
                .All(p => File.Exists(Path.Combine(content, p.Replace('/', Path.DirectorySeparatorChar)))));
        report.Check("Content: an excluded folder stays behind (and is listed)",
            !Directory.Exists(Path.Combine(content, "Assets", "Notes")) && result.Validation!.Left.Any(l => l.Path == "Assets/Notes/ReadMe.txt" && l.Reason == ExportValidator.LeftExcluded));
        var manifest = GameManifest.Load(Path.Combine(game, "Content", GameManifest.FileName), out var manifestProblem);
        report.Check("Game description: name, version, game id, engine version, icon", manifest is { Name: ExportReferenceGame.ProjectName, Icon: "icon.png" }
            && manifest.GameId == settings.GameId && manifest.EngineVersion == environment.Template.EngineVersion && File.Exists(Path.Combine(game, "Content", "icon.png")), manifestProblem);

        // Nothing personal: no path of this computer anywhere in the game's text files or the report's JSON.
        // Paths of this computer as text and as JSON writes them (backslashes doubled).
        var personal = new[] { Path.GetFullPath(dir), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }
            .Where(s => s.Length > 3).SelectMany(s => new[] { s, s.Replace("\\", "\\\\", StringComparison.Ordinal), s.Replace('\\', '/') }).Distinct().ToList();
        var leaks = Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".lua", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            .Where(f => !f.Contains(Path.Combine("Licenses", "Wisko Engine", "dotnet"), StringComparison.Ordinal))
            .Where(f => personal.Any(p => File.ReadAllText(f).Contains(p, StringComparison.OrdinalIgnoreCase))).ToList();
        var reportJson = File.ReadAllText(result.ReportJsonPath!);
        report.Check("Privacy: no path of this computer or user name in the game's files", leaks.Count == 0, string.Join(", ", leaks));
        report.Check("Privacy: the export manifest holds no local path (names only)",
            !personal.Any(p => reportJson.Contains(p, StringComparison.OrdinalIgnoreCase)) && !reportJson.Contains("\"OutputDirectory\"", StringComparison.Ordinal));
        report.Check("Privacy: the executable carries no path of this computer",
            !personal.Any(p => Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(game, "ExportReference.exe"))).Contains(p, StringComparison.OrdinalIgnoreCase)
                               || Encoding.Unicode.GetString(File.ReadAllBytes(Path.Combine(game, "ExportReference.exe"))).Contains(p, StringComparison.OrdinalIgnoreCase)));

        // Every file, the runtime's libraries included (a build can carry its developer's folders, e.g. a PDB path), as
        // UTF-8 and UTF-16 bytes, without regard to case.
        var needles = personal.Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(p => new[] { Encoding.UTF8.GetBytes(p.ToLowerInvariant()), Encoding.Unicode.GetBytes(p.ToLowerInvariant()) }).ToList();
        var binaryLeaks = Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories).Where(f =>
        {
            var bytes = File.ReadAllBytes(f);
            for (var i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] is >= (byte)'A' and <= (byte)'Z')
                {
                    bytes[i] = (byte)(bytes[i] + 32);
                }
            }

            return needles.Any(n => bytes.AsSpan().IndexOf(n) >= 0);
        }).Select(f => Path.GetRelativePath(game, f)).ToList();
        report.Check("Privacy: no file of the game, its runtime libraries included, holds a path of this computer (UTF-8 or UTF-16)",
            binaryLeaks.Count == 0, binaryLeaks.Count == 0 ? $"{Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories).Count()} files" : string.Join(", ", binaryLeaks.Take(8)));

        // The build description lists every file with its hash.
        using (var build = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(game, "Content", GameExporter.BuildFileName))))
        {
            var listed = build.RootElement.GetProperty("Files").EnumerateArray().ToDictionary(f => f.GetProperty("Path").GetString()!, f => f.GetProperty("Sha256").GetString()!);
            var actual = GameArchive.ListFiles(game).Where(f => f.Relative != "Content/" + GameExporter.BuildFileName).ToList();
            report.Check("Build description: every file of the game, with its SHA-256",
                listed.Count == actual.Count && actual.All(f => listed.TryGetValue(f.Relative, out var h) && h == PlayerRuntimeTemplate.Sha256Of(f.Full)));
        }

        var zipHashes = GameArchive.ListFiles(game).ToDictionary(f => f.Relative, f => PlayerRuntimeTemplate.Sha256Of(f.Full), StringComparer.Ordinal);
        report.Check("ZIP: holds exactly the game folder", GameArchive.Verify(result.ZipPath!, "ExportReference", zipHashes).Count == 0);
        report.Check("Report: text and JSON in Export Reports", File.Exists(result.ReportPath) && reportJson.Contains("\"Result\": \"exported\"", StringComparison.Ordinal));
        report.Check("Staging: nothing left behind in the export folder", !Directory.EnumerateDirectories(output, GameExporter.StagingPrefix + "*").Any());
        report.Check("Project: not one file changed by the export", HashFolder(root).SequenceEqual(before));

        // Again without Replace: refused, nothing changed.
        var gameHashes = HashFolder(game);
        var again = new GameExporter(environment).Export(new ExportRequest(root, settings, ReplaceExisting: false));
        report.Check("Again without Replace: refused, the earlier export untouched",
            !again.Succeeded && again.Issues.Any(i => i.Code == "output-exists") && HashFolder(game).SequenceEqual(gameHashes));

        // Again with Replace: the same files (deterministic), the ZIP identical too.
        var zipBefore = PlayerRuntimeTemplate.Sha256Of(result.ZipPath!);
        var replaced = new GameExporter(environment).Export(new ExportRequest(root, settings, ReplaceExisting: true));
        report.Check("Again with Replace: exported, every file identical (deterministic)", replaced.Succeeded && HashFolder(game).SequenceEqual(gameHashes),
            replaced.Failure);
        report.Check("Again with Replace: the ZIP is byte-for-byte the same", replaced.Succeeded && PlayerRuntimeTemplate.Sha256Of(replaced.ZipPath!) == zipBefore);

        // Cancelling while models cook: the earlier export stays exactly as it was.
        using (var cancel = new CancellationTokenSource())
        {
            var cancelled = new GameExporter(environment, p =>
            {
                if (p.Step == "Cooking models")
                {
                    cancel.Cancel();
                }
            }).Export(new ExportRequest(root, settings, ReplaceExisting: true), cancel.Token);
            report.Check("Cancel: the export stops, says so, and changes nothing",
                cancelled.Cancelled && !cancelled.Succeeded && HashFolder(game).SequenceEqual(gameHashes) && PlayerRuntimeTemplate.Sha256Of(result.ZipPath!) == zipBefore
                && !Directory.EnumerateDirectories(output, GameExporter.StagingPrefix + "*").Any());
        }

        // A game runtime from other engine code than the editor's: refused before anything is written.
        Write(dir, "OtherEngine/Wisko.Engine.dll", [0x4D, 0x5A, 0x90, 0x00]);
        var mismatched = new GameExporter(environment with { EditorEngineAssembly = Path.Combine(dir, "OtherEngine", "Wisko.Engine.dll") })
            .Export(new ExportRequest(root, settings with { Version = "1.0.2" }, ReplaceExisting: true));
        report.Check("Runtime identity: a runtime from other engine code is refused; the earlier export is untouched",
            !mismatched.Succeeded && mismatched.Issues.Any(i => i.Code == "runtime-engine" && i.Severity == ExportIssueSeverity.Error)
            && HashFolder(game).SequenceEqual(gameHashes) && PlayerRuntimeTemplate.Sha256Of(result.ZipPath!) == zipBefore
            && !File.Exists(Path.Combine(output, "ExportReference-1.0.2-windows-x64.zip")), mismatched.Failure);
        report.Check("Runtime identity: the exported game's engine is this editor's",
            environment.EditorEngineAssembly is { } editorEngine
            && PlayerRuntimeTemplate.Sha256Of(Path.Combine(game, "Runtime", "Wisko.Engine.dll")) == PlayerRuntimeTemplate.Sha256Of(editorEngine));

        // A file of the earlier export in use: the new one cannot replace it, so everything is put back.
        using (new FileStream(Path.Combine(game, "ExportReference.exe"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var blocked = new GameExporter(environment).Export(new ExportRequest(root, settings with { Version = "1.0.1" }, ReplaceExisting: true));
            report.Check("Recovery: a game in use cannot be replaced; the export fails and says why",
                !blocked.Succeeded && blocked.Failure is not null && blocked.Failure.Contains("in use", StringComparison.Ordinal), blocked.Failure);
        }

        report.Check("Recovery: the earlier game folder and ZIP are intact, the new version's ZIP was not left behind",
            HashFolder(game).SequenceEqual(gameHashes) && PlayerRuntimeTemplate.Sha256Of(result.ZipPath!) == zipBefore
            && !File.Exists(Path.Combine(output, "ExportReference-1.0.1-windows-x64.zip"))
            && !Directory.EnumerateDirectories(output, GameExporter.StagingPrefix + "*").Any());

        // A staging folder an earlier export left (its process is gone) is removed; a look-alike without the marker is not.
        var stale = Directory.CreateDirectory(Path.Combine(output, GameExporter.StagingPrefix + "deadbeef0000")).FullName;
        File.WriteAllText(Path.Combine(stale, GameExporter.StagingMarker), """{ "ProcessId": 2147483000 }""");
        var lookalike = Directory.CreateDirectory(Path.Combine(output, GameExporter.StagingPrefix + "notours")).FullName;
        File.WriteAllText(Path.Combine(lookalike, "keep.txt"), "someone's");
        GameExporter.RemoveStaleStaging(output);
        report.Check("Staging: an abandoned staging folder is cleaned up, a look-alike without the marker is kept", !Directory.Exists(stale) && File.Exists(Path.Combine(lookalike, "keep.txt")));
        Directory.Delete(lookalike, true);

        // Repeated exports.
        var repeated = Enumerable.Range(0, 3).Select(_ => new GameExporter(environment).Export(new ExportRequest(root, settings, ReplaceExisting: true))).ToList();
        report.Check("Repeated exports: three in a row succeed, each identical", repeated.All(r => r.Succeeded) && HashFolder(game).SequenceEqual(gameHashes));
        report.Check("Project: still not one file changed after every export", HashFolder(root).SequenceEqual(before));

        // Referenced content: the unreferenced file is left out and listed; everything used is still there.
        Write(root, "Assets/Textures/Unused.png", IconImages.EncodePng(ExportReferenceGame.Checker(8, 2)));
        var referenced = new GameExporter(environment).Export(new ExportRequest(root, settings with { Content = ExportContentMode.Referenced, OutputDirectory = Path.Combine(dir, "Referenced") }, false));
        var refContent = Path.Combine(dir, "Referenced", "ExportReference", "Content", "Project", "Assets");
        report.Check("Referenced content: an unused texture is left out (listed with a warning); used and run-time-named files stay",
            referenced.Succeeded && !File.Exists(Path.Combine(refContent, "Textures", "Unused.png")) && File.Exists(Path.Combine(refContent, "Textures", "Checker.png"))
            && File.Exists(Path.Combine(refContent, "Sounds", "Chime.wav")) && referenced.Issues.Any(i => i.Code == "content-referenced"),
            referenced.Failure);
        File.Delete(Path.Combine(root, "Assets", "Textures", "Unused.png"));

        // The installer script (built when Inno Setup is installed).
        var script = InstallerBuilder.Script(settings, @"C:\Staging\Game", @"C:\Staging", "Game-1.0.0-windows-x64-setup", null);
        report.Check("Installer script: per user (no administrator rights), this game's identity, Start menu and optional desktop shortcut",
            script.Contains("PrivilegesRequired=lowest", StringComparison.Ordinal) && !script.Contains("PrivilegesRequiredOverridesAllowed", StringComparison.Ordinal)
            && script.Contains("AppId={{" + settings.InstallerId.ToUpperInvariant() + "}", StringComparison.Ordinal)
            && script.Contains("{autoprograms}", StringComparison.Ordinal) && script.Contains("Tasks: desktopicon", StringComparison.Ordinal)
            && script.Contains("Check: WasGameFolder", StringComparison.Ordinal));
        report.Check("Installer script: Setup and Uninstall wait while the game runs (AppMutex = the game's running mutex)",
            script.Split('\n').Any(line => line.TrimEnd('\r') == $"AppMutex=WiskoGame-{settings.GameId}") && GameManifest.RunningMutexName(settings.GameId) == $"WiskoGame-{settings.GameId}");
        report.Check("Installer script: braces in names cannot become Inno Setup constants",
            InstallerBuilder.Escape("A {app} game") == "A {{app} game");
        if (environment.InnoSetupCompiler is not null)
        {
            var withInstaller = new GameExporter(environment).Export(new ExportRequest(root, settings with { MakeInstaller = true }, ReplaceExisting: true));
            var setupManifest = withInstaller.InstallerPath is { } setup && File.Exists(setup)
                ? PeFile.Read(setup).Resources().Where(r => r.Type == "24").Select(r => Encoding.UTF8.GetString(r.Data)).FirstOrDefault() ?? string.Empty
                : string.Empty;
            report.Check("Installer: built with Inno Setup; its manifest asks for no administrator rights (asInvoker)",
                withInstaller.Succeeded && setupManifest.Contains("asInvoker", StringComparison.Ordinal) && !setupManifest.Contains("requireAdministrator", StringComparison.Ordinal),
                withInstaller.Failure ?? (setupManifest.Length == 0 ? "no manifest" : null));
        }
        else
        {
            TestReport.Info("Installer: Inno Setup 6 is not installed here; the installer build did not run");
        }
    }

    // ---- Helpers

    public static void MakeMinimalProject(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "Assets"));
        var workspace = new Workspace();
        workspace.AddPart(new Part("Floor", new Wisko.Engine.Math.Vector3(0f, -0.5f, 0f), new Wisko.Engine.Math.Vector3(20f, 1f, 20f), new Wisko.Engine.Math.Vector3(0.5f, 0.5f, 0.5f), anchored: true));
        SceneFile.TrySave(workspace, Path.Combine(root, "Scene.json"), out _);
        File.WriteAllText(Path.Combine(root, "project.json"), JsonSerializer.Serialize(new
        {
            Id = Guid.NewGuid().ToString("D"),
            Name = Path.GetFileName(root),
            CreatedUtc = DateTime.UtcNow,
            LastOpenedUtc = DateTime.UtcNow,
            FormatVersion = ProjectInfo.CurrentFormatVersion,
            WorldTemplate = "Classic"
        }));
    }

    public static void Write(string root, string relative, byte[] data)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
    }

    /// <summary>Every file of a folder as (relative path, SHA-256), sorted.</summary>
    public static List<(string, string)> HashFolder(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => (Path.GetRelativePath(folder, f).Replace('\\', '/'), PlayerRuntimeTemplate.Sha256Of(f)))
            .OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();

    /// <summary>The application host: the player runtime's, or the one in the .NET SDK's host pack.</summary>
    public static string? AppHostForTests()
    {
        if (PlayerRuntimeTemplate.Locate(out _) is { } template)
        {
            return Path.Combine(template.Folder, template.AppHost);
        }

        var dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "packs", "Microsoft.NETCore.App.Host.win-x64");
        return Directory.Exists(dotnet)
            ? Directory.EnumerateFiles(dotnet, "apphost.exe", SearchOption.AllDirectories).OrderDescending(StringComparer.Ordinal).FirstOrDefault()
            : null;
    }

    /// <summary>A small player runtime template (real hashes, a copy of the .NET host when there is one) for validation checks.</summary>
    private static PlayerRuntimeTemplate FakeTemplate(string folder)
    {
        Write(folder, "Runtime/Wisko.Player.dll", [1, 2, 3]);
        Write(folder, "Runtime/Wisko.Engine.dll", [4, 5, 6]);
        Write(folder, "apphost.exe", AppHostForTests() is { } host ? File.ReadAllBytes(host) : [0x4D, 0x5A]);
        var files = new[] { "apphost.exe", "Runtime/Wisko.Engine.dll", "Runtime/Wisko.Player.dll" }
            .Select(p => new { Path = p, Size = new FileInfo(Path.Combine(folder, p)).Length, Sha256 = PlayerRuntimeTemplate.Sha256Of(Path.Combine(folder, p)) });
        File.WriteAllText(Path.Combine(folder, PlayerRuntimeTemplate.ManifestFileName), JsonSerializer.Serialize(new
        {
            Format = "wisko-player-runtime",
            FormatVersion = 1,
            EngineVersion = ExportEnvironment.WiskoVersion,
            Rid = "win-x64",
            DotnetVersion = "10.0.0",
            AppHost = "apphost.exe",
            EntryAssembly = "Runtime/Wisko.Player.dll",
            Files = files
        }));
        return PlayerRuntimeTemplate.Load(folder, out _)!;
    }

    private static bool TryCreateJunction(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            process!.WaitForExit(10000);
            return Directory.Exists(link) && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
