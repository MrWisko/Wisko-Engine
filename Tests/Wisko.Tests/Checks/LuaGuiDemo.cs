using System.Text;
using Wisko.Engine.Assets;
using Wisko.Engine.Editor;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Projects;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>
/// Lua &amp; GUI Expansion V1, §17: the "Lua and GUI Demo" project. A short game ("Coin Rush": click the coins before the
/// time runs out) whose whole interface is made from Lua: a main menu, a HUD with a time bar, a pause menu, a settings
/// panel saved with GameSave, a shop list in a ScrollFrame, dialogs, toasts and tweens (Wisko.UI on the generated GUI
/// API), actions with AZERTY-aware key labels, and keyboard or controller navigation of the menus.
/// <c>Wisko.Tests --make-lua-gui-demo &lt;projects folder&gt;</c> writes it as an ordinary project and never replaces one.
/// </summary>
internal static class LuaGuiDemo
{
    public const string ProjectName = "Lua and GUI Demo";

    public const string GameScript = """
        -- Lua and GUI Demo: Coin Rush. Every piece of the interface is made here, with require("Wisko.UI") and the
        -- GUI API every script has (UI.Create, properties, Tween, events). Read it top to bottom; change anything.
        local Kit = require("Wisko.UI")

        local ROUND_SECONDS = 45
        local COINS_AT_ONCE = 6

        local state = "menu"          -- "menu", "playing", "paused" or "results"
        local score, best, timeLeft = 0, 0, ROUND_SECONDS
        local settings = { Volume = 0.8, Quality = "High", ShowTimer = true, Theme = "Dark" }
        local ui = {}                 -- the elements built below, by name
        local coins = {}

        -- ---------------------------------------------------------------------------------------------- saving
        local function loadSettings()
          if not GameSave.Available then return end
          local data = GameSave.Load("Settings")
          if type(data) == "table" then
            for key, value in pairs(data) do
              if settings[key] ~= nil and type(value) == type(settings[key]) then settings[key] = value end
            end
          end
          local record = GameSave.Load("Best")
          if type(record) == "table" and type(record.Score) == "number" then best = record.Score end
        end

        local function applySettings()
          Audio.SetBusVolume("Master", settings.Volume)
          Graphics.Quality = settings.Quality
          Kit.SetTheme(settings.Theme)
          if ui.TimeBar ~= nil then ui.TimeBar.Visible = settings.ShowTimer end
        end

        local function saveSettings()
          if GameSave.Available then
            local ok, why = GameSave.Save("Settings", settings)
            print(ok and "[Demo] settings saved" or ("[Demo] settings not saved: " .. tostring(why)))
          end
        end

        -- ---------------------------------------------------------------------------------------------- input
        -- Actions: physical keys (W stays where it is on AZERTY), the mouse and controllers.
        Input.BindAction("Pause", { "P", "Gamepad:Start" })
        Input.BindAction("Collect", { "Mouse:Left", "Gamepad:A" })

        local function keyHint()
          -- What the player's keyboard prints on the Pause key ("P" on every common layout, shown for the example).
          return Input.GetKeyLabel("P")
        end

        -- ---------------------------------------------------------------------------------------------- coins
        local function spawnCoin()
          local x, z = math.random(-14, 14), math.random(-10, 6)
          local coin = Scene.Create("Cylinder", {
            Name = "Coin", Position = Vector3.new(x, 1.2, z), Size = Vector3.new(1.6, 0.3, 1.6),
            Rotation = Vector3.new(90, 0, 0), Color = "#F5C542", Tags = { "Coin" }, CanCollide = false,
          })
          coins[#coins + 1] = coin
        end

        local function clearCoins()
          for _, coin in ipairs(coins) do
            if coin.Exists then coin:Destroy() end
          end
          coins = {}
        end

        -- ---------------------------------------------------------------------------------------------- HUD
        local function pulse(element)
          element.TextColor = Color.new(1, 0.85, 0.3)
          local back = Tween.Create(element, { Time = 0.35, Easing = "QuadOut" }, { TextColor = Color.new(1, 1, 1) })
          back:Play()
        end

        local function buildHud()
          local hud = UI.Create("Frame", { Name = "HUD", Size = { 1, 0, 0, 64 }, Opacity = 0, Visible = false })
          ui.HUD = hud
          ui.Score = UI.Create("Text", { Name = "Score", Parent = hud, Text = "Score 0", Position = { 0, 24, 0, 18 },
            AutoSize = "Both", FontSize = 26, FontWeight = "SemiBold", TextColor = "#FFFFFF" })
          ui.TimeBar = UI.Create("ProgressBar", { Name = "TimeBar", Parent = hud, Anchor = { 0.5, 0 }, Position = { 0.5, 0, 0, 22 },
            Size = { 0, 360, 0, 18 }, MinValue = 0, MaxValue = ROUND_SECONDS, Value = ROUND_SECONDS, CornerRadius = 9,
            FillColor = "#4CC38A", ShowText = false, Visible = settings.ShowTimer })
          ui.PauseButton = Kit.Button(hud, "Pause (" .. keyHint() .. ")", function() Pause() end,
            { Name = "PauseButton", Anchor = { 1, 0 }, Position = { 1, -24, 0, 14 }, Size = { 0, 150, 0, 36 } })
        end

        local function updateHud()
          ui.Score.Text = "Score " .. score
          ui.TimeBar.Value = timeLeft
          ui.TimeBar.FillColor = timeLeft < 10 and Color.new(0.95, 0.35, 0.3) or Color.new(0.3, 0.76, 0.54)
        end

        -- ---------------------------------------------------------------------------------------------- menus
        local showMenu, showSettings

        local function startRound()
          if ui.Menu ~= nil then ui.Menu:Destroy(); ui.Menu = nil end
          score, timeLeft, state = 0, ROUND_SECONDS, "playing"
          clearCoins()
          for _ = 1, COINS_AT_ONCE do spawnCoin() end
          ui.HUD.Visible = true
          ui.HUD.Alpha = 0
          Kit.Fade(ui.HUD, 1, 0.3)
          updateHud()
          Kit.Toast("Click the coins! " .. keyHint() .. " pauses.")
          UI.SetNavigationEnabled(false)
          print("[Demo] round started")
        end

        function Pause()
          if state ~= "playing" then return end
          state = "paused"
          Time.SetTimeScale(0)
          UI.SetNavigationEnabled(true)
          Kit.Dialog({ Name = "PauseMenu", Title = "Paused", Text = "Score " .. score .. " with " .. math.ceil(timeLeft) .. " s left.",
            Buttons = { "Settings", "Menu", "Resume" } }, function(choice)
            Time.SetTimeScale(1)
            if choice == "Resume" then
              state = "playing"
              UI.SetNavigationEnabled(false)
            elseif choice == "Menu" then
              clearCoins()
              ui.HUD.Visible = false
              showMenu()
            else
              state = "playing"
              Pause()
              showSettings()
            end
          end)
          print("[Demo] paused")
        end

        local function endRound()
          state = "results"
          clearCoins()
          ui.HUD.Visible = false
          local newBest = score > best
          if newBest then
            best = score
            if GameSave.Available then GameSave.Save("Best", { Score = best }) end
          end
          UI.SetNavigationEnabled(true)
          Kit.Dialog({ Name = "Results", Title = newBest and "New best!" or "Time!", Text = "You collected " .. score .. " coins. Best: " .. best .. ".",
            Buttons = { "Menu", "Again" } }, function(choice)
            if choice == "Again" then startRound() else showMenu() end
          end)
          print("[Demo] round over: " .. score)
        end

        local SHOP = {
          { Name = "Golden Magnet", Price = 40 }, { Name = "Slow Clock", Price = 25 }, { Name = "Double Coins", Price = 60 },
          { Name = "Coin Rain", Price = 80 }, { Name = "Lucky Charm", Price = 15 }, { Name = "Turbo Click", Price = 30 },
          { Name = "Night Mode", Price = 10 }, { Name = "Confetti", Price = 5 }, { Name = "Crown", Price = 100 },
        }

        local function showShop(parent)
          local list = Kit.List(parent, SHOP, function(list, item, index)
            local row = UI.Create("Frame", { Parent = list, Size = { 1, 0, 0, 40 }, LayoutOrder = index, Opacity = 0,
              Layout = "Horizontal", LayoutSpacing = 8, LayoutAlignment = "Center" })
            Kit.Label(row, item.Name, { LayoutOrder = 1, Size = { 0, 170, 0, 24 }, AutoSize = "None" })
            Kit.Button(row, item.Price .. " coins", function()
              if best >= item.Price then Kit.Toast(item.Name .. ": yours!") else Kit.Toast("Collect " .. item.Price .. " coins in a round first.") end
            end, { LayoutOrder = 2, Size = { 0, 110, 0, 32 } })
          end, { Name = "Shop", Size = { 1, 0, 0, 190 } })
          return list
        end

        showSettings = function()
          local shade = UI.Create("Frame", { Name = "SettingsShade", Size = { 1, 0, 1, 0 }, Color = "#000000", Opacity = 0.45, Modal = true, ZOrder = 1100 })
          local panel = Kit.Panel({ Name = "SettingsPanel", Size = { 0, 420, 0, 0 }, AutoSize = "Height", Anchor = { 0.5, 0.5 },
            Position = { 0.5, 0, 0.5, 0 } }, shade)
          Kit.Label(panel, "Settings", { FontSize = 22, FontWeight = "SemiBold", LayoutOrder = 1 })

          Kit.Label(panel, "Volume", { LayoutOrder = 2 })
          local volume = UI.Create("Slider", { Name = "VolumeSlider", Parent = panel, Size = { 1, 0, 0, 24 }, MinValue = 0, MaxValue = 1,
            Step = 0.05, Value = settings.Volume, LayoutOrder = 3 })
          volume:OnValueChanged(function(value) settings.Volume = value; Audio.SetBusVolume("Master", value) end)

          Kit.Label(panel, "Graphics quality", { LayoutOrder = 4 })
          local qualities = { "Low", "Medium", "High", "Ultra" }
          local selected = 3
          for i, name in ipairs(qualities) do if name == settings.Quality then selected = i end end
          local quality = UI.Create("Dropdown", { Name = "QualityDropdown", Parent = panel, Size = { 1, 0, 0, 34 }, Options = qualities,
            SelectedIndex = selected, LayoutOrder = 5 })
          quality:OnValueChanged(function(_, option) settings.Quality = option; Graphics.Quality = option end)

          local timer = UI.Create("Toggle", { Name = "TimerToggle", Parent = panel, Text = "Show the time bar", Style = "Switch",
            Checked = settings.ShowTimer, Size = { 1, 0, 0, 28 }, LayoutOrder = 6 })
          timer:OnValueChanged(function(on) settings.ShowTimer = on; if ui.TimeBar ~= nil then ui.TimeBar.Visible = on end end)

          local light = UI.Create("Toggle", { Name = "LightTheme", Parent = panel, Text = "Light menus", Style = "Checkbox",
            Checked = settings.Theme == "Light", Size = { 1, 0, 0, 28 }, LayoutOrder = 7 })
          light:OnValueChanged(function(on) settings.Theme = on and "Light" or "Dark"; Kit.SetTheme(settings.Theme) end)

          local row = UI.Create("Frame", { Parent = panel, Size = { 1, 0, 0, 40 }, Opacity = 0, Layout = "Horizontal", LayoutJustify = "End",
            LayoutSpacing = 8, LayoutOrder = 8 })
          Kit.Button(row, "Save", function()
            saveSettings()
            shade:Destroy()
            Kit.Toast("Settings saved")
          end, { Name = "SaveSettings", Size = { 0, 120, 1, 0 } })
          UI.SetSelected(volume)
          print("[Demo] settings open")
        end

        showMenu = function()
          state = "menu"
          UI.SetNavigationEnabled(true)
          local menu = Kit.Panel({ Name = "MainMenu", Size = { 0, 440, 0, 0 }, AutoSize = "Height", Anchor = { 0.5, 0.5 },
            Position = { 0.5, 0, 0.5, 0 } })
          ui.Menu = menu
          Kit.Label(menu, "Coin Rush", { FontSize = 34, FontWeight = "SemiBold", LayoutOrder = 1 })
          Kit.Label(menu, "Best: " .. best .. " coins", { Name = "Best", LayoutOrder = 2, TextColor = Kit.GetTheme().Muted })
          local tabs = Kit.Tabs(menu, { "Play", "Shop" }, nil, { LayoutOrder = 3, Size = { 1, 0, 0, 250 } })
          local play = tabs.Pages.Play
          play.Layout = "Vertical"
          play.LayoutSpacing = 8
          local start = Kit.Button(play, "Play", startRound, { Name = "PlayButton", Size = { 1, 0, 0, 44 }, LayoutOrder = 1 })
          Kit.Button(play, "Settings", function() showSettings() end, { Name = "SettingsButton", Size = { 1, 0, 0, 40 }, LayoutOrder = 2 })
          Kit.Button(play, "Quit", function()
            Kit.Dialog({ Title = "Quit?", Text = "Your best score and settings are saved.", Buttons = { "Stay", "Quit" } }, function(choice)
              if choice == "Quit" then Game.Quit() end
            end)
          end, { Name = "QuitButton", Size = { 1, 0, 0, 40 }, LayoutOrder = 3 })
          showShop(tabs.Pages.Shop)

          -- Slide in from below.
          menu.Position = Dim2.new(0.5, 0, 0.5, 60)
          menu.Alpha = 0
          Tween.Create(menu, { Time = 0.35, Easing = "BackOut" }, { Position = Dim2.new(0.5, 0, 0.5, 0), Alpha = 1 }):Play()
          UI.SetSelected(start)
          print("[Demo] menu ready")
        end

        -- ---------------------------------------------------------------------------------------------- the game
        function Start()
          loadSettings()
          buildHud()
          applySettings()
          showMenu()
        end

        function Update(dt)
          if Input.IsActionPressed("Pause") then Pause() end
          if state ~= "playing" then return end

          timeLeft = math.max(0, timeLeft - dt)
          for _, coin in ipairs(coins) do
            if coin.Exists then coin:Rotate(0, 0, 180 * dt) end
          end

          -- Clicks the GUI does not use reach the world (UI.IsPointerOverGui says when it does).
          if Input.IsActionPressed("Collect") and not UI.IsPointerOverGui() then
            local mouseX, mouseY = Input.GetMousePosition()
            local origin, direction = Camera.ScreenPointToRay(mouseX, mouseY)
            local hit = Physics.Raycast(origin, direction, 200, { OnlyTags = { "Coin" } })
            if hit ~= nil and hit.Object ~= nil then
              hit.Object:Destroy()
              score = score + 1
              pulse(ui.Score)
              spawnCoin()
            end
          end

          updateHud()
          if timeLeft <= 0 then endRound() end
        end
        """;

    /// <summary>Creates the demo in <paramref name="projectsRoot"/>; refuses when a project of that name exists.</summary>
    public static int Make(string projectsRoot)
    {
        Directory.CreateDirectory(projectsRoot);
        var store = new ProjectStore(projectsRoot);
        if (store.ListProjects().Any(p => string.Equals(p.Name, ProjectName, StringComparison.OrdinalIgnoreCase)))
        {
            Console.Error.WriteLine($"refused: a project named \"{ProjectName}\" already exists in {projectsRoot} (nothing changed)");
            return 1;
        }

        var workspace = new Workspace();
        foreach (var part in Build())
        {
            workspace.AddPart(part);
        }

        if (!store.TryCreateProject(ProjectName, WorldTemplate.Classic, workspace, out var project, out var error))
        {
            Console.Error.WriteLine($"could not create the project: {error}");
            return 1;
        }

        if (!Engine.Graphics.GraphicsFile.TrySave(project.GraphicsPath, Engine.Graphics.GraphicsSettings.Default, out error))
        {
            Console.Error.WriteLine($"could not save the project's graphics settings: {error}");
            return 1;
        }

        var scripts = Path.Combine(project.FolderPath, "Assets", "Scripts");
        Directory.CreateDirectory(scripts);
        File.WriteAllText(Path.Combine(scripts, "CoinRush.lua"), GameScript, new UTF8Encoding(false));
        Console.WriteLine($"created \"{project.Name}\" at {project.FolderPath}: {workspace.Parts.Count} parts");
        return 0;
    }

    public static List<Part> Build()
    {
        var parts = new List<Part>();
        Part Add(string name, Vector3 position, Vector3 size, Vector3 color, ShapeType shape = ShapeType.Block)
        {
            var part = new Part(name, position, size, color, null, anchored: true, shapeType: shape);
            parts.Add(part);
            return part;
        }

        // An arena the coins appear in, seen by the editor's default camera; the game script sits on the scoreboard.
        Add("Arena Floor", new Vector3(0f, 0.25f, -2f), new Vector3(32f, 0.5f, 22f), new Vector3(0.22f, 0.36f, 0.30f));
        Add("Wall North", new Vector3(0f, 1.25f, -13f), new Vector3(32f, 2.5f, 0.5f), new Vector3(0.35f, 0.38f, 0.45f));
        Add("Wall West", new Vector3(-16f, 1.25f, -2f), new Vector3(0.5f, 2.5f, 22f), new Vector3(0.35f, 0.38f, 0.45f));
        Add("Wall East", new Vector3(16f, 1.25f, -2f), new Vector3(0.5f, 2.5f, 22f), new Vector3(0.35f, 0.38f, 0.45f));
        var board = Add("Scoreboard (runs CoinRush.lua)", new Vector3(0f, 4f, -14f), new Vector3(10f, 5f, 0.6f), new Vector3(0.15f, 0.17f, 0.22f));
        ScriptReference.TryCreate("Assets/Scripts/CoinRush.lua", out var reference);
        board.Scripts.Add(reference!);
        return parts;
    }

    /// <summary>
    /// The demo played headless as the editor plays it: the menu, Settings (a slider moved, a switch flipped, Save), Play,
    /// coins in the world, the HUD's Pause button, the modal pause menu, Resume, and the time running out; no script faults.
    /// This drives the GUI through its pointer input: it checks the demo works, not that people find it easy to use.
    /// </summary>
    public static void Flow(TestReport report, string dir)
    {
        var projects = Path.Combine(dir, "Projects");
        report.Check("Lua and GUI Demo: the project is made (and a second make refuses to replace it)", Make(projects) == 0 && Make(projects) == 1);
        var project = new ProjectStore(projects).ListProjects().First(p => p.Name == ProjectName);
        using var cache = new ModelAssetCache();
        cache.SetProject(project.FolderPath);
        SceneFile.TryLoadScene(project.ScenePath, assetPath => cache.Load(assetPath, out _), out var contents, out _);
        var workspace = new Workspace();
        foreach (var part in contents.Parts)
        {
            workspace.AddPart(part);
        }

        var log = new OutputLog();
        var faults = new List<PlayScriptFault>();
        var play = StartPlay(project.FolderPath, workspace, GuiFile.Load(project.UiPath, out _), log, faults);
        var canvas = new GuiRect(0, 0, 1280, 720);
        var gui = play.Gui!;

        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Step(play, 1, faults);
                gui.Update(canvas);
            }
        }

        GuiElement? Named(string name) => gui.Document.Elements.FirstOrDefault(e => e.Name == name);
        bool Click(Func<GuiElement, bool> match)
        {
            gui.Update(canvas);
            var element = gui.Document.Elements.FirstOrDefault(match);
            if (element is null || !gui.Layout.TryGet(element.Id, out var entry))
            {
                return false;
            }

            var x = entry.Rect.X + entry.Rect.Width * 0.5f;
            var y = entry.Rect.Y + entry.Rect.Height * 0.5f;
            gui.UpdatePointer(canvas, x, y, true, true, true, false);
            gui.UpdatePointer(canvas, x, y, true, false, false, true);
            Frames(2);
            return true;
        }

        bool Printed(string text) => Enumerable.Range(0, log.Count).Any(i => log[i].Message.Contains(text, StringComparison.Ordinal));

        Frames(30);
        report.Check("Lua and GUI Demo: the main menu is built and slides in (tabs, Play, Settings, Quit, a shop list)",
            Printed("[Demo] menu ready") && Named("MainMenu") is { Alpha: > 0.99f } && Named("PlayButton") is GuiButton && Named("Shop") is GuiScrollFrame
            && Named("Shop")!.Children.Count == 9 && gui.NavigationFocusId == Named("PlayButton")!.Id);

        report.Check("Lua and GUI Demo: Settings opens a modal panel", Click(e => e.Name == "SettingsButton") && Named("SettingsPanel") is not null && Printed("[Demo] settings open"));
        var slider = (GuiSlider)Named("VolumeSlider")!;
        gui.Layout.TryGet(slider.Id, out var sliderEntry);
        var (track, _, _, _) = GuiWidgetGeometry.Slider(slider, sliderEntry.Rect, 1f);
        gui.UpdatePointer(canvas, track.X + track.Width * 0.3f, track.Y, true, true, true, false);
        gui.UpdatePointer(canvas, track.X + track.Width * 0.3f, track.Y, true, false, false, true);
        Frames(2);
        var switched = Click(e => e.Name == "TimerToggle");
        report.Check("Lua and GUI Demo: the volume slider and the time-bar switch change with the pointer",
            Math.Abs(slider.Value - 0.3) < 0.051 && switched && Named("TimerToggle") is GuiToggle { Checked: false });
        report.Check("Lua and GUI Demo: Save saves the settings (GameSave) and closes the panel",
            Click(e => e.Name == "SaveSettings") && Printed("[Demo] settings saved") && Named("SettingsPanel") is null);

        report.Check("Lua and GUI Demo: Play starts a round: the menu goes, the HUD shows, coins appear in the world",
            Click(e => e.Name == "PlayButton") && Printed("[Demo] round started") && Named("MainMenu") is null && Named("HUD") is { Visible: true }
            && workspace.Parts.Count(p => p.Name == "Coin") == 6 && Named("TimeBar") is { Visible: false });
        Frames(60);
        var bar = (GuiProgressBar)Named("TimeBar")!;
        report.Check("Lua and GUI Demo: the round's time runs down on the HUD", bar.Value is < 45 and > 40);

        report.Check("Lua and GUI Demo: the HUD's Pause button opens the modal pause menu and stops time",
            Click(e => e.Name == "PauseButton") && Printed("[Demo] paused") && Named("PauseMenu") is not null);
        var pausedAt = bar.Value;
        Frames(30);
        report.Check("Lua and GUI Demo: nothing runs down while paused", Math.Abs(bar.Value - pausedAt) < 1e-6);
        report.Check("Lua and GUI Demo: Resume closes the pause menu and the round goes on",
            Click(e => e is GuiButton { Text: "Resume" }) && Named("PauseMenu") is null);
        Frames(30);
        report.Check("Lua and GUI Demo: time moves again after Resume", bar.Value < pausedAt);

        AssertNoFaults(report, "Lua and GUI Demo", faults);
        play.Stop(workspace);
        play.Dispose();
        report.Check("Lua and GUI Demo: Stop removes the coins the round made", workspace.Parts.All(p => p.Name != "Coin"));
    }
}
