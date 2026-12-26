using OpenTK.Windowing.GraphicsLibraryFramework;
using Wisko.Engine.Core;
using Wisko.Engine.Editor;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering;
using Wisko.Engine.UI;

namespace Wisko.Tests.Gui;

// Lua & GUI Expansion V1: the visual GUI editor in a real editor window, with scripted clicks found through the panel's
// own layout: ToolBench > UI; the Elements menu adds every new type; the generated inspector edits a number, a list
// value, a switch and a colour (one undo step each, undo and redo); a place preset; Ctrl+C / Ctrl+V; the responsive
// preview sizes; Play and Stop; Save. The saved UI.json is read back afterwards.
internal static partial class EditorFlowSmokeTests
{
    private const string GuiEditorProject = "GUI Editor Test";

    private static void RunGuiEditor(Action<string, Action> section, string work, string? screenshotDir, TestReport report)
    {
        section("GUI: Lua & GUI V1 visual GUI editor (Elements menu, generated inspector, place, undo/redo, copy/paste, previews, save), scripted input", () =>
        {
            var root = Path.Combine(work, "gui-editor");
            CreateProject(Path.Combine(root, "Projects"), GuiEditorProject, [("Floor", new Vector3(0f, 0f, 0f))]);
            RunSession(report, root, "GUI editor flow", (app, window) => new GuiEditorFlow(report, app, window, screenshotDir), GuiEditorFlow.After);
        });
    }

    private sealed class GuiEditorFlow(TestReport report, EngineApplication app, EngineWindow window, string? screenshotDir)
        : EditorFlow(report, app, window, screenshotDir)
    {
        private GuiDocument Gui => (GuiDocument)typeof(Renderer).GetProperty("Gui", Hidden)!.GetValue(Renderer)!;

        private GuiPanel Panel => (GuiPanel)typeof(Renderer).GetField("_guiPanel", Hidden)!.GetValue(Renderer)!;

        private GuiElement? Selected => ((GuiSelection)typeof(Renderer).GetField("_guiSelection", Hidden)!.GetValue(Renderer)!).SelectedId is { } id ? Gui.Find(id) : null;

        private GuiPreviewSize Preview => (GuiPreviewSize)typeof(Renderer).GetField("_guiPreview", Hidden)!.GetValue(Renderer)!;

        private static (float X, float Y) Middle(UiBox box) => (box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f);

        public static void After(TestReport report, EditorFlow flow, string root)
        {
            var path = Path.Combine(root, "Projects", GuiEditorProject, "UI.json");
            var document = GuiFile.Load(path, out var load);
            var sliders = document.Elements.OfType<GuiSlider>().ToList();
            report.Check("GUI editor: Save wrote UI.json with the new element types and the inspector's values (read back without repairs)",
                load.Status != GuiLoadStatus.Invalid && load.Repairs.Count == 0 && sliders.Count == 2
                && sliders.All(s => s is { MaxValue: 10d, Orientation: GuiOrientation.Vertical, Enabled: true }) && sliders[0].BorderColor == new GuiRgba(255, 0, 0)
                && document.Elements.Any(e => e is GuiScrollFrame) && document.Elements.Any(e => e is GuiToggle) && document.Elements.Any(e => e is GuiDropdown)
                && document.Elements.Any(e => e is GuiProgressBar),
                $"{load.Status}; {string.Join(", ", document.Elements.Select(e => e.Type))}; repairs {string.Join("; ", load.Repairs)}");
        }

        // A control of the inspector, scrolled into view the way the wheel would (the panel's own layout says where it is).
        private IEnumerable<int> Reveal(Func<GuiPanelControl, bool> match, string label)
        {
            for (var guard = 0; guard < 60; guard++)
            {
                Step = $"inspector: reveal {label}";
                var found = Panel.Controls.Where(match).ToList();
                if (found.Count == 0)
                {
                    throw new InvalidOperationException($"the inspector has no control for {label}");
                }

                var box = found[0].Box;
                var area = Panel.Properties;
                if (box.Y >= area.Y + 4f && box.Y + box.Height <= area.Y + area.Height - 4f)
                {
                    yield break;
                }

                var scroll = typeof(Renderer).GetField("_guiPropertiesScroll", Hidden)!;
                var delta = box.Y < area.Y + 4f ? -40f : 40f;
                scroll.SetValue(Renderer, (float)scroll.GetValue(Renderer)! + delta);
                yield return 2;
            }

            throw new InvalidOperationException($"could not scroll to {label}");
        }

        private GuiPanelControl Control(Func<GuiPanelControl, bool> match) => Panel.Controls.First(match);

        private bool HasMenuItem(string label)
        {
            try
            {
                FindMenuItem(label);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private IEnumerable<int> TypeField(string key, string text) =>
            TypeField(c => c.Key == key && c.Kind == GuiPanelControlKind.Field, key, text);

        private IEnumerable<int> TypeField(Func<GuiPanelControl, bool> match, string key, string text)
        {
            foreach (var wait in Reveal(match, key))
            {
                yield return wait;
            }

            Step = $"inspector: type {key} = {text}";
            Click(Middle(Control(match).Box));
            yield return 3;
            foreach (var ch in text)
            {
                Input.OnTextInput(ch);
            }

            yield return 2;
            PressKey(Keys.Enter);
            yield return 4;
        }

        private IEnumerable<int> ClickControl(Func<GuiPanelControl, bool> match, string label)
        {
            foreach (var wait in Reveal(match, label))
            {
                yield return wait;
            }

            Step = $"inspector: click {label}";
            Click(Middle(Control(match).Box));
            yield return 4;
        }

        private IEnumerable<int> ToolbarMenu(ToolbarControl control, string item)
        {
            Step = $"toolbar {control}";
            Click(Find((x, y) => Toolbar.TryHitControl(x, y, Width, out var hit) && hit == control, 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Step = $"toolbar {control} > {item}";
            Click(FindMenuItem(item));
            yield return 6;
        }

        protected override IEnumerable<int> Steps()
        {
            yield return 10;
            foreach (var wait in OpenCard(GuiEditorProject, "open the GUI editor test"))
            {
                yield return wait;
            }

            Step = "ToolBench menu";
            Click(Find((x, y) => Toolbar.TryHitToolBench(x, y, Width), 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            Step = "ToolBench > UI";
            Click(FindMenuItem("UI"));
            yield return 8;

            // The Elements menu lists every type; a Slider is added and selected.
            Step = "Elements menu";
            Click(Find((x, y) => Toolbar.TryHitControl(x, y, Width, out var hit) && hit == ToolbarControl.GuiAdd, 0f, ToolbarRenderer.ToolbarHeight));
            yield return 4;
            var listed = Enum.GetValues<GuiElementType>().All(type => HasMenuItem(type.ToString()));
            Check("GUI editor: the Elements menu lists all ten element types", listed);
            Step = "Elements > Slider";
            Click(FindMenuItem("Slider"));
            yield return 6;
            var slider = Selected as GuiSlider;
            Check("GUI editor: Elements > Slider adds a Slider and selects it", slider is not null && Gui.Elements.Count(e => e is GuiSlider) == 1, Selected?.Type.ToString());
            if (slider is null)
            {
                yield break;
            }

            // Generated inspector rows: the Slider's own section first, then appearance, size, layout and behaviour.
            var keys = Panel.Controls.Where(c => c.Prop == GuiProp.Extended).Select(c => c.Key).Distinct().ToList();
            Check("GUI editor: the inspector shows the Slider's generated properties (MaxValue, Orientation, Enabled, CornerRadius, BorderColor, Layout...)",
                new[] { "MaxValue", "Orientation", "Enabled", "CornerRadius", "BorderColor", "Layout", "Tooltip", "Alpha" }.All(keys.Contains), string.Join(", ", keys));

            foreach (var wait in TypeField("MaxValue", "10"))
            {
                yield return wait;
            }

            Check("GUI editor: typing 10 in MaxValue sets it", slider.MaxValue == 10d, slider.MaxValue.ToString());
            foreach (var wait in TypeField("CornerRadius", "abc"))
            {
                yield return wait;
            }

            Check("GUI editor: a value that is not a number is refused (the old value stays)", slider.CornerRadius == 0f);
            PressKey(Keys.Escape);
            yield return 3;

            foreach (var wait in ClickControl(c => c.Key == "Orientation" && c.Kind == GuiPanelControlKind.Cycle, "Orientation"))
            {
                yield return wait;
            }

            Check("GUI editor: clicking Orientation moves it to the next value (Vertical)", slider.Orientation == GuiOrientation.Vertical);
            foreach (var wait in ClickControl(c => c.Key == "Enabled" && c.Kind == GuiPanelControlKind.Checkbox, "Enabled"))
            {
                yield return wait;
            }

            Check("GUI editor: the Enabled switch turns it off", !slider.Enabled);
            foreach (var wait in CtrlKey(Keys.Z))
            {
                yield return wait;
            }

            var undone = Selected as GuiSlider;
            Check("GUI editor: Undo puts Enabled back (one step)", undone is { Enabled: true, Orientation: GuiOrientation.Vertical }, $"{undone?.Enabled} {undone?.Orientation}");
            foreach (var wait in CtrlKey(Keys.Y))
            {
                yield return wait;
            }

            Check("GUI editor: Redo turns it off again", Selected is GuiSlider { Enabled: false });
            foreach (var wait in ClickControl(c => c.Key == "Enabled" && c.Kind == GuiPanelControlKind.Checkbox, "Enabled"))
            {
                yield return wait;
            }

            foreach (var wait in TypeField("BorderColor", "#ff0000"))
            {
                yield return wait;
            }

            slider = (GuiSlider)Selected!;
            Check("GUI editor: a colour typed as #ff0000 sets BorderColor", slider.BorderColor == new GuiRgba(255, 0, 0) && slider.Enabled, slider.BorderColor.ToString());

            // Place: Top / Right puts the anchor point and position at the parent's top-right corner.
            foreach (var wait in ClickControl(c => c.Prop == GuiProp.Place && c.Key == "1,0", "Place Top Right"))
            {
                yield return wait;
            }

            Check("GUI editor: Place Top Right sets the anchor point (1, 0) and position scale (1, 0)",
                slider.AnchorPoint == new GuiPoint(1f, 0f) && slider.Position == new GuiDim2(1f, 0f, 0f, 0f), $"{slider.AnchorPoint} {slider.Position}");

            // Copy and paste: a second Slider, renamed, selected.
            foreach (var wait in CtrlKey(Keys.C))
            {
                yield return wait;
            }

            foreach (var wait in CtrlKey(Keys.V))
            {
                yield return wait;
            }

            var pasted = Selected;
            Check("GUI editor: Ctrl+C then Ctrl+V pastes a copy (renamed, selected, same values)",
                pasted is GuiSlider { MaxValue: 10d } copy && copy.Id != slider.Id && copy.Name != slider.Name && Gui.Elements.Count(e => e is GuiSlider) == 2,
                $"{pasted?.Name} {pasted?.Type}");
            foreach (var wait in CtrlKey(Keys.Z))
            {
                yield return wait;
            }

            Check("GUI editor: Undo removes the pasted copy", Gui.Elements.Count(e => e is GuiSlider) == 1);
            foreach (var wait in CtrlKey(Keys.Y))
            {
                yield return wait;
            }

            Check("GUI editor: Redo pastes it again", Gui.Elements.Count(e => e is GuiSlider) == 2);

            // The other new types from the menu.
            foreach (var type in new[] { "ScrollFrame", "Toggle", "ProgressBar", "Dropdown" })
            {
                Step = $"select the Canvas row before adding {type}";
                Click(Middle(Panel.Rows[0].Box));
                yield return 3;
                foreach (var wait in ToolbarMenu(ToolbarControl.GuiAdd, type))
                {
                    yield return wait;
                }
            }

            Check("GUI editor: ScrollFrame, Toggle, ProgressBar and Dropdown are added from the menu",
                Gui.Elements.Any(e => e is GuiScrollFrame) && Gui.Elements.Any(e => e is GuiToggle) && Gui.Elements.Any(e => e is GuiProgressBar) && Gui.Elements.Any(e => e is GuiDropdown));

            // An Image's picture: a project path, the same rule as scripts' paths.
            Step = "select the Canvas row before adding Image";
            Click(Middle(Panel.Rows[0].Box));
            yield return 3;
            foreach (var wait in ToolbarMenu(ToolbarControl.GuiAdd, "Image"))
            {
                yield return wait;
            }

            var picture = Selected as GuiImage;
            Check("GUI editor: Elements > Image adds an Image with a Picture field", picture is not null && Panel.Controls.Any(c => c.Prop == GuiProp.ImagePath), Selected?.Type.ToString());
            if (picture is null)
            {
                yield break;
            }

            foreach (var wait in TypeField(c => c.Prop == GuiProp.ImagePath, "Picture", "../outside.png"))
            {
                yield return wait;
            }

            PressKey(Keys.Escape);
            yield return 3;
            Check("GUI editor: a Picture path outside the project's Assets is refused", picture.Image.Length == 0, picture.Image);
            foreach (var wait in TypeField(c => c.Prop == GuiProp.ImagePath, "Picture", "Assets/Images/Logo.png"))
            {
                yield return wait;
            }

            Check("GUI editor: typing Assets/Images/Logo.png sets the Image's picture", picture.Image == "Assets/Images/Logo.png", picture.Image);

            // Reparenting in the hierarchy: a row dropped onto a ScrollFrame's row goes inside it.
            var scroller = Gui.Elements.OfType<GuiScrollFrame>().First();
            var imageRow = Panel.Rows.First(r => ReferenceEquals(r.Element, picture)).Box;
            var scrollerRow = Panel.Rows.First(r => ReferenceEquals(r.Element, scroller)).Box;
            foreach (var wait in DragRow(Middle(imageRow), Middle(scrollerRow), "drag the Image row onto the ScrollFrame row"))
            {
                yield return wait;
            }

            Check("GUI editor: dropping the Image's hierarchy row onto the ScrollFrame moves it inside", ReferenceEquals(picture.Parent, scroller), picture.Parent?.GetType().Name);
            foreach (var wait in Shot("gui-editor-elements"))
            {
                yield return wait;
            }

            // Responsive previews.
            foreach (var wait in ToolbarMenu(ToolbarControl.GuiPreview, GuiPreviewSizes.LabelOf(GuiPreviewSize.PhonePortrait)))
            {
                yield return wait;
            }

            Check("GUI editor: the Preview menu has the portrait phone size and lays the canvas out at 1080 x 1920", Preview == GuiPreviewSize.PhonePortrait);
            foreach (var wait in Shot("gui-editor-portrait"))
            {
                yield return wait;
            }

            foreach (var wait in ToolbarMenu(ToolbarControl.GuiPreview, GuiPreviewSizes.LabelOf(GuiPreviewSize.Viewport)))
            {
                yield return wait;
            }

            // Play shows the GUI with the canvas renderer; Stop brings the edited document back.
            var before = GuiFile.ToJson(Gui);
            foreach (var wait in PlayStop())
            {
                yield return wait;
            }

            Check("GUI editor: Play and Stop leave the edited GUI as it was", GuiFile.ToJson(Gui) == before);

            foreach (var wait in CtrlKey(Keys.S))
            {
                yield return wait;
            }

            yield return 10;
            foreach (var wait in QuitClean())
            {
                yield return wait;
            }
        }
    }
}
