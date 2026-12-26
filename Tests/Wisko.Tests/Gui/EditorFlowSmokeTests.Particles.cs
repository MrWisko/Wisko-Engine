using System.Globalization;
using System.Reflection;
using Wisko.Engine.Core;
using Wisko.Engine.Editor;
using Wisko.Engine.Gameplay;
using Wisko.Engine.Graphics;
using Wisko.Engine.Rendering;
using Wisko.Engine.UI;
using Wisko.Engine.World;
using Keys = OpenTK.Windowing.GraphicsLibraryFramework.Keys;

namespace Wisko.Tests.Gui;

// Wisko 1.0.0 follow-up: the Particles tab (ToolBench ▸ Particles) and shared materials / effect assets, driven through the
// real editor's panel: add a preset, preview, edit with undo, share an effect and a material between two objects, Save
// writes the asset files, Don't Save leaves them, Play gives each object its emitter.
internal static partial class EditorFlowSmokeTests
{
    private static void RunParticles(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: Wisko 1.0.0 Particles tab and shared assets (presets, preview, undo, effect asset, shared material, Save / Don't Save, Play), scripted input", () =>
        {
            var root = Path.Combine(work, "w100-particles");
            Directory.CreateDirectory(Path.Combine(root, "Projects"));
            GraphicsFlow.CreateProject(Path.Combine(root, "Projects"));
            RunSession(report, root, "particles flow", (app, window) => new ParticlesFlow(report, app, window, screenshotDir), ParticlesFlow.After);
        });
    }

    private sealed class ParticlesFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private const string EffectPath = "Assets/Effects/Pillar Effect.particles.json";
        private const string MaterialPath = "Assets/Materials/Pillar.material.json";

        // The roughness saved with the project (After checks the file still has it after a later Don't Save).
        private static float _savedRoughness = -1f;

        private PropertySheet Sheet => (PropertySheet)typeof(Renderer).GetField("_environmentSheet", Hidden)!.GetValue(Renderer)!;

        private UiBox PanelRect => (UiBox)typeof(Renderer).GetProperty("EnvironmentPanelRect", Hidden)!.GetValue(Renderer)!;

        private List<SheetRow> Rows => (List<SheetRow>)typeof(Renderer).GetMethod("SheetRows", Hidden)!.Invoke(Renderer, null)!;

        private EnvironmentTab Tab => (EnvironmentTab)typeof(Renderer).GetField("_environmentTab", Hidden)!.GetValue(Renderer)!;

        private PlayModeController PlayMode => (PlayModeController)typeof(Renderer).GetField("_playMode", Hidden)!.GetValue(Renderer)!;

        private bool Dirty => (bool)typeof(EngineApplication).GetProperty("HasUnsavedChanges", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(App)!;

        private Part PartNamed(string name) => Workspace.Parts.First(p => p.Name == name);

        public static void After(TestReport report, EditorFlow flow, string root)
        {
            var project = Path.Combine(root, "Projects", GraphicsFlow.ProjectName);
            var materialFile = Path.Combine(project, MaterialPath.Replace('/', Path.DirectorySeparatorChar));
            var effectFile = Path.Combine(project, EffectPath.Replace('/', Path.DirectorySeparatorChar));
            var (material, _) = File.Exists(materialFile) ? SharedMaterials.Read(File.ReadAllText(materialFile)) : (null, null);
            var (effect, _) = File.Exists(effectFile) ? ParticleEffect.Read(File.ReadAllText(effectFile)) : (null, null);
            report.Check("Particles GUI: Save wrote the shared material and the effect asset; Don't Save afterwards left the material file as saved",
                material is not null && MathF.Abs(material.Roughness - _savedRoughness) < 1e-4f && effect is not null,
                $"material roughness {material?.Roughness} (saved {_savedRoughness}), effect {(effect is null ? "missing" : "present")}");
            SceneFile.TryLoad(Path.Combine(project, "Scene.json"), out var parts, out var error);
            var pillar = parts.FirstOrDefault(p => p.Name == "Pillar");
            var rough = parts.FirstOrDefault(p => p.Name == "Rough 1");
            report.Check("Particles GUI: Scene.json has both objects' particles linked to the effect and their slots linked to the material",
                pillar is { Particles.EffectAsset: EffectPath, MaterialLinks: [{ Path: MaterialPath }] } && rough is { Particles.EffectAsset: EffectPath, MaterialLinks: [{ Path: MaterialPath }] },
                error ?? $"{pillar?.Particles?.EffectAsset} {rough?.Particles?.EffectAsset} {pillar?.MaterialLinks?.Count} {rough?.MaterialLinks?.Count}");
        }

        // The row with this key and kind, scrolled into view, and where it is now.
        private UiBox RowBox(string key, SheetRowKind kind)
        {
            var rows = Rows;
            var index = rows.FindIndex(r => r.Key == key && r.Kind == kind);
            if (index < 0)
            {
                throw new InvalidOperationException($"the {Tab} tab has no {kind} row \"{key}\"");
            }

            Sheet.Reveal(PanelRect, rows, index);
            return Sheet.Layout(PanelRect, rows).ElementAt(index).Box;
        }

        private static (float X, float Y) Center(UiBox box) => (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);

        private (float X, float Y) Track(string key, float fraction)
        {
            var track = PropertySheet.TrackBox(RowBox(key, SheetRowKind.Slider));
            return (track.X + track.Width * fraction, track.Y + track.Height * 0.5f);
        }

        private (float X, float Y) Button(string key, int index, int count) => Center(PropertySheet.ButtonBox(RowBox(key, SheetRowKind.Buttons), index, count));

        private (float X, float Y) Switch(string key) => (PropertySheet.TrackBox(RowBox(key, SheetRowKind.Toggle)).X + 10f, Center(RowBox(key, SheetRowKind.Toggle)).Y);

        // A choice's next-arrow (or its segment, when the options are shown side by side), clicked until it shows the option.
        private IEnumerable<int> Choose(string key, int index)
        {
            Step = $"{Tab} tab: {key} = option {index}";
            var row = Rows.First(r => r.Key == key && r.Kind == SheetRowKind.Choice);
            var choice = PropertySheet.ChoiceBox(RowBox(key, SheetRowKind.Choice));
            if (Sheet.Segmented(row, choice))
            {
                Click((choice.X + (index + 0.5f) * choice.Width / row.Options.Count, choice.Y + choice.Height * 0.5f));
                yield return 4;
                yield break;
            }

            for (var guard = 0; guard <= row.Options.Count && Rows.FirstOrDefault(r => r.Key == key && r.Kind == SheetRowKind.Choice)?.Selected != index; guard++)
            {
                choice = PropertySheet.ChoiceBox(RowBox(key, SheetRowKind.Choice));
                Click((choice.X + choice.Width - 8f, choice.Y + choice.Height * 0.5f));
                yield return 4;
            }
        }

        private IEnumerable<int> ChooseTab(EnvironmentTab tab)
        {
            Step = $"panel tab {EnvironmentSheet.TabNames[(int)tab]}";
            Click(Center(Sheet.TabBoxes(PanelRect)[(int)tab]));
            yield return 6;
        }

        private IEnumerable<int> Select(string name)
        {
            Step = $"World: select {name}";
            Click(PartRow(name));
            yield return 6;
        }

        private IEnumerable<int> Undo(string label)
        {
            Step = $"Ctrl+Z ({label})";
            foreach (var wait in CtrlKey(Keys.Z))
            {
                yield return wait;
            }

            yield return 4;
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GraphicsFlow.ProjectName, "open the graphics test"))
            {
                yield return wait;
            }

            yield return 20;
            var pillar = PartNamed("Pillar");
            var rough = PartNamed("Rough 1");
            foreach (var wait in Select("Pillar"))
            {
                yield return wait;
            }

            Step = "ToolBench > Particles";
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Click(FindMenuItem("Particles"));
            yield return 8;
            Check("Particles GUI: ToolBench > Particles opens the panel's Particles tab, offering presets for an object without particles",
                Tab == EnvironmentTab.Particles && Rows.Any(r => r.Key == "p.add"), Tab.ToString());

            Step = "Add: the next preset (Fire)";
            var add = PropertySheet.ChoiceBox(RowBox("p.add", SheetRowKind.Choice));
            Click((add.X + add.Width - 8f, add.Y + add.Height * 0.5f));
            yield return 6;
            Check("Particles GUI: choosing Fire gives the Pillar the Fire effect (one undo step), and the tab shows its settings",
                pillar.Particles?.Effect == ParticleEffect.Preset("Fire")!.Sanitized() && Rows.Any(r => r.Key == "p.rate") && Dirty,
                pillar.Particles?.Effect.Rate.ToString(CultureInfo.InvariantCulture));
            yield return 40;
            var previewed = Renderer.PreviewParticleCount;
            // Drawn: every particle except the ones still invisible (Fire fades in from alpha 0); the scene has no other sprites.
            Check("Particles GUI: the selected object previews its particles in Edit Mode (drawn by the Universal renderer)",
                previewed > 20 && Renderer.LastSpriteQuads > 20 && Renderer.LastSpriteQuads <= previewed, $"{previewed} particles, {Renderer.LastSpriteQuads} quads");
            foreach (var wait in Shot("w100-particles-preview"))
            {
                yield return wait;
            }

            foreach (var wait in DragRow(Track("p.rate", 0.2f), Track("p.rate", 0.6f), "Particles tab: drag Rate"))
            {
                yield return wait;
            }

            var dragged = pillar.Particles?.Effect.Rate ?? 0f;
            Check("Particles GUI: dragging Rate changes the effect (the preview follows at once)", dragged > 300f && dragged < 700f,
                dragged.ToString("0", CultureInfo.InvariantCulture));
            foreach (var wait in Undo("the Rate drag"))
            {
                yield return wait;
            }

            Check("Particles GUI: Ctrl+Z undoes the whole drag in one step (Rate 120 again)", pillar.Particles?.Effect.Rate == 120f,
                pillar.Particles?.Effect.Rate.ToString(CultureInfo.InvariantCulture));
            Click(Switch("p.additive"));
            yield return 4;
            Check("Particles GUI: the Additive switch turns glow blending off", pillar.Particles?.Effect.Additive == false);
            foreach (var wait in Undo("Additive"))
            {
                yield return wait;
            }

            Step = "Save as Effect Asset";
            Click(Button("p.assetAction", 0, 1));
            yield return 6;
            Check("Particles GUI: Save as Effect Asset links the Pillar to a new effect asset (written only when the project is saved)",
                pillar.Particles?.EffectAsset == EffectPath && Renderer.EffectLibrary.Contains(EffectPath)
                && !File.Exists(Path.Combine(Renderer.ProjectRoot!, EffectPath)), pillar.Particles?.EffectAsset);

            foreach (var wait in Select("Rough 1"))
            {
                yield return wait;
            }

            foreach (var wait in Choose("p.asset", 1))
            {
                yield return wait;
            }

            Check("Particles GUI: choosing the effect asset gives Rough 1 the same effect, linked",
                rough.Particles is { EffectAsset: EffectPath } rp && rp.Effect == pillar.Particles!.Effect, rough.Particles?.EffectAsset);
            foreach (var wait in DragRow(Track("p.size", 0.3f), Track("p.size", 0.55f), "Particles tab: drag Size on Rough 1"))
            {
                yield return wait;
            }

            var shared = rough.Particles?.Effect.Size;
            Check("Particles GUI: an edit of a linked object changes the asset and every object using it",
                shared is not null && pillar.Particles?.Effect.Size == shared && Renderer.EffectLibrary.Get(EffectPath)?.Size == shared && MathF.Abs(shared.Value - 0.7f) > 0.01f,
                $"{shared} / {pillar.Particles?.Effect.Size}");
            foreach (var wait in Undo("Size on the shared effect"))
            {
                yield return wait;
            }

            Check("Particles GUI: Ctrl+Z puts the shared effect back for both objects and the asset",
                rough.Particles?.Effect.Size == 0.7f && pillar.Particles?.Effect.Size == 0.7f && Renderer.EffectLibrary.Get(EffectPath)?.Size == 0.7f,
                $"{rough.Particles?.Effect.Size} {pillar.Particles?.Effect.Size} {Renderer.EffectLibrary.Get(EffectPath)?.Size}");

            // ---- Shared materials (Materials tab).
            foreach (var wait in Select("Pillar"))
            {
                yield return wait;
            }

            foreach (var wait in ChooseTab(EnvironmentTab.Materials))
            {
                yield return wait;
            }

            Step = "Materials tab: Save as Shared Material";
            Click(Button("m.sharedAction", 0, 1));
            yield return 6;
            Check("Shared materials GUI: Save as Shared Material links the Pillar's material to a new asset",
                pillar.MaterialLinks is [{ Index: 0, Path: MaterialPath }] && Renderer.SharedMaterialLibrary.Contains(MaterialPath), pillar.MaterialLinks?.FirstOrDefault()?.Path);
            foreach (var wait in Select("Rough 1"))
            {
                yield return wait;
            }

            foreach (var wait in Choose("m.shared", 1))
            {
                yield return wait;
            }

            Check("Shared materials GUI: choosing it gives Rough 1 the Pillar's material, linked",
                rough.MaterialLinks is [{ Path: MaterialPath }] && Equals(rough.Material ?? SurfaceMaterial.Default, pillar.Material ?? SurfaceMaterial.Default));
            foreach (var wait in DragRow(Track("m.roughness", 0.1f), Track("m.roughness", 0.9f), "Materials tab: drag Roughness on Rough 1"))
            {
                yield return wait;
            }

            var roughness = rough.Material?.Roughness ?? -1f;
            Check("Shared materials GUI: a Roughness drag on Rough 1 changes the shared material, and the Pillar follows",
                roughness > 0.8f && pillar.Material?.Roughness == roughness && Renderer.SharedMaterialLibrary.Get(MaterialPath)?.Roughness == roughness,
                $"{roughness} / {pillar.Material?.Roughness}");

            foreach (var wait in ProjectMenu("Save Project", "save the shared assets"))
            {
                yield return wait;
            }

            _savedRoughness = roughness;
            Check("Shared materials GUI: Save Project writes the asset files and nothing is left unsaved",
                !Dirty && File.Exists(Path.Combine(Renderer.ProjectRoot!, MaterialPath)) && File.Exists(Path.Combine(Renderer.ProjectRoot!, EffectPath)));

            // ---- Play: both objects emit; Stop gives the edit state back.
            Step = "Play";
            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 40;
            var gameplay = PlayMode.Gameplay;
            Check("Particles GUI: in Play each object with particles has its emitter, emitting (the preview is off)",
                gameplay is { PartEmitterCount: 2 } && gameplay.Particles.TotalCount > 20 && Renderer.PreviewParticleCount == 0,
                $"{gameplay?.PartEmitterCount} emitters, {gameplay?.Particles.TotalCount} particles");
            foreach (var wait in Shot("w100-particles-play"))
            {
                yield return wait;
            }

            Click(Find((x, y) => Toolbar.TryHitPlay(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 10;
            Check("Particles GUI: Stop keeps the saved particles and links", !PlayMode.IsPlaying && pillar.Particles?.EffectAsset == EffectPath && !Dirty);

            // ---- An unsaved change, then Don't Save: the material file stays as saved (checked after the window closed).
            foreach (var wait in Select("Rough 1"))
            {
                yield return wait;
            }

            foreach (var wait in ChooseTab(EnvironmentTab.Materials))
            {
                yield return wait;
            }

            foreach (var wait in DragRow(Track("m.roughness", 0.9f), Track("m.roughness", 0.15f), "Materials tab: an unsaved Roughness change"))
            {
                yield return wait;
            }

            Check("Shared materials GUI: the change is unsaved (the project asks on leaving)", Dirty && Renderer.SharedMaterialLibrary.Get(MaterialPath)?.Roughness < 0.5f);
            foreach (var wait in QuitWithoutSaving())
            {
                yield return wait;
            }
        }
    }
}
