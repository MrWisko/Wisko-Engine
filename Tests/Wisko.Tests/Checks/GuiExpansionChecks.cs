using Wisko.Engine.Editor;
using Wisko.Engine.Gui;
using Wisko.Engine.Math;
using Wisko.Engine.Scripting.Api.Modules;
using Wisko.Engine.World;
using static Wisko.Tests.TestSupport;

namespace Wisko.Tests.Checks;

/// <summary>Lua &amp; GUI Expansion V1: the GUI model, UI.json, layout, the canvas renderer, the runtime and the Lua API.</summary>
internal static class GuiExpansionChecks
{
    private static readonly GuiRect Canvas = new(0f, 0f, 800f, 600f);

    // ---- Model and UI.json ----

    public static void Model(TestReport report, string dir)
    {
        // Every type can be made, copied and saved; the registry lists the extended properties per type.
        foreach (var type in Enum.GetValues<GuiElementType>())
        {
            var element = GuiElementFactory.Create(type);
            report.Check($"GUI model: {type} is made by the factory with its type", element.Type == type && GuiElementFactory.ClrTypeOf(type) == element.GetType());
        }

        report.Check("GUI model: the factory parses only exact type names", GuiElementFactory.TryParse("Slider", out var slider) && slider == GuiElementType.Slider
            && !GuiElementFactory.TryParse("slider", out _) && !GuiElementFactory.TryParse("3", out _) && !GuiElementFactory.TryParse(null, out _));
        var common = GuiPropertyRegistry.For(GuiElementType.Frame).Select(p => p.Name).ToHashSet();
        report.Check("GUI model: every type has the common appearance, behaviour and layout properties",
            Enum.GetValues<GuiElementType>().All(t => GuiPropertyRegistry.For(t).Select(p => p.Name).ToHashSet().IsSupersetOf(common))
            && common.IsSupersetOf(["CornerRadius", "BorderSize", "BorderColor", "GradientEnabled", "ShadowSize", "Alpha", "ClipsChildren", "Layout", "PaddingLeft", "MinSize", "AspectRatio", "AutoSize", "Tooltip", "Modal"]),
            string.Join(", ", common));
        report.Check("GUI model: type-specific properties only on their types",
            GuiPropertyRegistry.Find(GuiElementType.Slider, "Value") is not null && GuiPropertyRegistry.Find(GuiElementType.Frame, "Value") is null
            && GuiPropertyRegistry.Find(GuiElementType.Text, "TextWrapped") is not null && GuiPropertyRegistry.Find(GuiElementType.Button, "TextWrapped") is null);
        report.Check("GUI model: dependent values (Value, SelectedIndex) are applied after their ranges",
            GuiPropertyRegistry.For(GuiElementType.Slider)[^1].Name == "Value" && GuiPropertyRegistry.For(GuiElementType.Dropdown)[^1].Name == "SelectedIndex");

        // Values are kept valid.
        var frame = new GuiFrame { CornerRadius = float.NaN, BorderSize = -4f, Alpha = 7f, AspectRatio = float.PositiveInfinity, GridColumns = -3 };
        report.Check("GUI model: bad numbers are repaired (NaN radius 0, negative border 0, alpha clamped, infinite ratio 0, columns >= 0)",
            frame is { CornerRadius: 0f, BorderSize: 0f, Alpha: 1f, AspectRatio: 0f, GridColumns: 0 });
        var s = new GuiSlider { MinValue = 10, MaxValue = 20, Step = 2.5, Value = 13.6 };
        report.Check("GUI model: a Slider's value snaps to its step and range", s.Value == 12.5 && new GuiSlider { MinValue = 0, MaxValue = 1, Value = 5 }.Value == 1d
            && new GuiSlider { Value = double.NaN }.Value == 0d, s.Value.ToString());
        var dropdown = new GuiDropdown { Options = ["A", "B"], SelectedIndex = 2 };
        report.Check("GUI model: a Dropdown keeps its choice inside its options", dropdown.Selected == "B"
            && new GuiDropdown { Options = ["A"], SelectedIndex = 4 }.SelectedIndex == 0);
        dropdown.Options = ["Only"];
        report.Check("GUI model: shrinking the options drops a choice past the end", dropdown.SelectedIndex == 0 && dropdown.Selected is null);
        var bar = new GuiProgressBar { MaxValue = 200, Value = 50 };
        report.Check("GUI model: a ProgressBar reports its fraction", MathF.Abs((float)bar.Fraction - 0.25f) < 1e-6f);

        // Paint-only changes keep the layout; layout changes bump it.
        var document = new GuiDocument();
        var added = document.Add(new GuiFrame());
        var layoutVersion = document.LayoutVersion;
        var version = document.Version;
        added.BorderColor = new GuiRgba(1, 2, 3);
        added.CornerRadius = 6f;
        report.Check("GUI model: paint-only changes (colour, radius) change Version but not LayoutVersion", document.LayoutVersion == layoutVersion && document.Version > version);
        var legacyText = document.Add(new GuiText { Text = "Hi" });
        layoutVersion = document.LayoutVersion;
        added.BackgroundColor = new GuiColor(9, 8, 7);
        added.Opacity = 0.25f;
        legacyText.TextColor = new GuiColor(1, 1, 1);
        report.Check("GUI model: the older colour properties (BackgroundColor, Opacity, TextColor) are paint-only too", document.LayoutVersion == layoutVersion);
        legacyText.Text = "Hello";
        report.Check("GUI model: a text change is a layout change (AutoSize may depend on it)", document.LayoutVersion > layoutVersion);
        layoutVersion = document.LayoutVersion;
        added.PaddingLeft = 4f;
        report.Check("GUI model: a layout change (padding) changes LayoutVersion", document.LayoutVersion > layoutVersion);

        // Copying keeps the extended properties.
        var source = new GuiDocument();
        var styled = source.Add(new GuiButton { CornerRadius = 9f, HoverColor = new GuiRgba(10, 20, 30, 200), FontWeight = GuiFontWeight.SemiBold, Tooltip = "Tip" });
        var copy = source.Clone().Find(styled.Id) as GuiButton;
        report.Check("GUI model: Clone keeps extended properties", copy is { CornerRadius: 9f, FontWeight: GuiFontWeight.SemiBold, Tooltip: "Tip" } && copy.HoverColor == new GuiRgba(10, 20, 30, 200));

        // UI.json: nothing new is written for defaults; extended values and new types round-trip.
        var legacy = new GuiDocument();
        var legacyFrame = legacy.Add(new GuiFrame { Name = "Panel", Opacity = 0.5f });
        legacy.Add(new GuiText { Name = "Label", Text = "Hi" }, legacyFrame);
        legacy.Add(new GuiButton { Name = "Go" });
        legacy.Add(new GuiImage { Name = "Pic" });
        legacy.Add(new GuiTextBox { Name = "Field" });
        var legacyJson = GuiFile.ToJson(legacy);
        var extendedNames = Enum.GetValues<GuiElementType>().SelectMany(GuiPropertyRegistry.For).Select(p => p.Name)
            .Except(["Text", "TextColor", "FontSize", "Enabled", "BackgroundColor"]).Distinct().ToList();
        var leaked = extendedNames.Where(name => legacyJson.Contains($"\"{name}\"", StringComparison.Ordinal)).ToList();
        report.Check("UI.json: a GUI using no new property writes none of them (files stay as before)", leaked.Count == 0, string.Join(", ", leaked));

        var rich = new GuiDocument();
        var list = rich.Add(new GuiScrollFrame { Name = "List", Layout = GuiLayoutMode.Vertical, LayoutSpacing = 6, AutomaticCanvasSize = true, CanvasPosition = new GuiVector2(0, 12), BorderSize = 2, CornerRadius = 8 });
        rich.Add(new GuiToggle { Name = "Sound", Checked = true, Style = GuiToggleStyle.Switch, Group = "g" }, list);
        rich.Add(new GuiSlider { Name = "Volume", MinValue = 0, MaxValue = 10, Step = 1, Value = 7, Orientation = GuiOrientation.Vertical }, list);
        rich.Add(new GuiProgressBar { Name = "Health", MaxValue = 100, Value = 42, ShowText = true, FillColor = new GuiRgba(200, 10, 10, 128) }, list);
        rich.Add(new GuiDropdown { Name = "Quality", Options = ["Low", "High"], SelectedIndex = 2, Tooltip = "Graphics" }, list);
        rich.Add(new GuiText { Name = "Wrapped", TextWrapped = true, FontWeight = GuiFontWeight.Monospace, LineSpacing = 1.5f, ShadowSize = 4, GradientEnabled = true });
        rich.Add(new GuiTextBox { Name = "Notes", MultiLine = true, Text = "a\nb" });
        var path = Path.Combine(dir, "Rich", "UI.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var saved = GuiFile.TrySave(path, rich, out var saveError);
        var loaded = GuiFile.Load(path, out var loadReport);
        var again = GuiFile.ToJson(loaded);
        report.Check("UI.json: new types and extended properties save and load back exactly (second save identical)",
            saved && loadReport.Repairs.Count == 0 && again == GuiFile.ToJson(rich) && loaded.Count == rich.Count,
            saveError ?? string.Join("; ", loadReport.Repairs));
        var loadedList = loaded.Canvas.Children.OfType<GuiScrollFrame>().FirstOrDefault();
        report.Check("UI.json: loaded values are the saved ones",
            loadedList is { Layout: GuiLayoutMode.Vertical, AutomaticCanvasSize: true, CornerRadius: 8f }
            && loadedList.Children.OfType<GuiSlider>().FirstOrDefault() is { Value: 7d, Orientation: GuiOrientation.Vertical }
            && loadedList.Children.OfType<GuiDropdown>().FirstOrDefault() is { Selected: "High", Tooltip: "Graphics" }
            && loaded.Canvas.Children.OfType<GuiTextBox>().FirstOrDefault() is { MultiLine: true, Text: "a\nb" });

        // Bad values in the file are repaired and reported, the rest kept.
        var badPath = Path.Combine(dir, "Bad", "UI.json");
        Directory.CreateDirectory(Path.GetDirectoryName(badPath)!);
        File.WriteAllText(badPath, """
            { "FormatVersion": 1, "NextId": 3, "Canvas": { "Children": [
              { "Id": 1, "Type": "Slider", "Name": "S", "Value": "loud", "CornerRadius": 4, "Layout": "Diagonal", "BorderColor": [1, 2, 300, 4] },
              { "Id": 2, "Type": "FutureWidget", "Name": "F" } ] } }
            """);
        var bad = GuiFile.Load(badPath, out var badReport);
        report.Check("UI.json: a wrong value is reported and its default kept; good ones are read",
            bad.Canvas.Children.OfType<GuiSlider>().FirstOrDefault() is { Value: 0d, CornerRadius: 4f, Layout: GuiLayoutMode.None } badSlider
            && badSlider.BorderColor == GuiRgba.White && badReport.Repairs.Count >= 3, string.Join("; ", badReport.Repairs));
    }

    // ---- Layout ----

    public static void Layout(TestReport report)
    {
        var document = new GuiDocument();
        var list = document.Add(new GuiFrame { Size = new GuiDim2(0, 200, 0, 300), Layout = GuiLayoutMode.Vertical, LayoutSpacing = 10, PaddingLeft = 5, PaddingTop = 7 });
        var a = document.Add(new GuiFrame { Size = new GuiDim2(0, 50, 0, 20) }, list);
        var b = document.Add(new GuiFrame { Size = new GuiDim2(0, 60, 0, 30), LayoutOrder = -1 }, list);
        var hidden = document.Add(new GuiFrame { Size = new GuiDim2(0, 60, 0, 30), Visible = false }, list);
        var c = document.Add(new GuiFrame { Size = new GuiDim2(0, 70, 0, 40), Margin = 3 }, list);
        var layout = new GuiLayout();
        layout.Update(document, Canvas);
        layout.TryGet(a.Id, out var ea);
        layout.TryGet(b.Id, out var eb);
        layout.TryGet(c.Id, out var ec);
        report.Check("GUI layout: a vertical list places children in LayoutOrder with padding, spacing and margins (hidden ones skipped)",
            eb.Rect == new GuiRect(5, 7, 60, 30) && ea.Rect == new GuiRect(5, 47, 50, 20) && ec.Rect == new GuiRect(8, 80, 70, 40),
            $"{eb.Rect} {ea.Rect} {ec.Rect}");
        list.LayoutAlignment = GuiLayoutAlign.Stretch;
        layout.Update(document, Canvas);
        layout.TryGet(a.Id, out ea);
        report.Check("GUI layout: Stretch gives children the content area's width", ea.Rect.Width == 195f, ea.Rect.ToString());
        list.Layout = GuiLayoutMode.Horizontal;
        list.LayoutAlignment = GuiLayoutAlign.Center;
        list.LayoutJustify = GuiLayoutJustify.End;
        layout.Update(document, Canvas);
        layout.TryGet(c.Id, out ec);
        report.Check("GUI layout: a horizontal list justified to the end and centred across", MathF.Abs(ec.Rect.Right + 3f - 200f) < 0.01f && MathF.Abs(ec.Rect.Y - (7f + (293f - 40f) / 2f)) < 0.01f,
            ec.Rect.ToString());

        var grid = document.Add(new GuiFrame { Size = new GuiDim2(0, 330, 0, 300), Layout = GuiLayoutMode.Grid, GridCellSize = new GuiVector2(100, 50), LayoutSpacing = 10 });
        var cells = Enumerable.Range(0, 5).Select(_ => document.Add(new GuiFrame(), grid)).ToList();
        layout.Update(document, Canvas);
        layout.TryGet(cells[3].Id, out var cell3);
        layout.TryGet(cells[4].Id, out var cell4);
        report.Check("GUI layout: a grid fits as many columns as there is room for (3 at 330 px) and wraps",
            cell3.Rect == new GuiRect(0, 60, 100, 50) && cell4.Rect == new GuiRect(110, 60, 100, 50), $"{cell3.Rect} {cell4.Rect}");

        var sized = document.Add(new GuiFrame { Size = new GuiDim2(0, 400, 0, 100), AspectRatio = 2f, MinSize = new GuiVector2(0, 120), MaxSize = new GuiVector2(150, 0), AnchorPoint = new GuiPoint(0.5f, 0.5f), Position = new GuiDim2(0, 400, 0, 300) });
        layout.Update(document, Canvas);
        layout.TryGet(sized.Id, out var es);
        report.Check("GUI layout: aspect ratio, then min and max sizes, around the anchor point",
            es.Rect.Width == 150f && es.Rect.Height == 120f && MathF.Abs(es.Rect.X + 75f - 400f) < 0.01f && MathF.Abs(es.Rect.Y + 60f - 300f) < 0.01f, es.Rect.ToString());

        var label = document.Add(new GuiText { Text = "Hello", FontSize = 20, AutoSize = GuiAutoSize.Both, Size = new GuiDim2(0, 10, 0, 10) });
        layout.Update(document, Canvas);
        layout.TryGet(label.Id, out var el);
        report.Check("GUI layout: AutoSize fits text (estimated headless: 5 chars x 10 px, 25 px line)", el.Rect.Width == 50f && el.Rect.Height == 25f, el.Rect.ToString());
        layout.TextMeasurer = (text, size, weight, wrap) => new GuiTextBlock(text.Length * 3f, 9f);
        layout.Update(document, Canvas);
        layout.TryGet(label.Id, out el);
        report.Check("GUI layout: a text measurer (the renderer's font) replaces the estimate", el.Rect.Width == 15f && el.Rect.Height == 9f, el.Rect.ToString());

        // ScrollFrame: canvas, clip, scroll clamped; clip and alpha inherited.
        var scroll = document.Add(new GuiScrollFrame { Position = new GuiDim2(0, 100, 0, 100), Size = new GuiDim2(0, 200, 0, 100), Layout = GuiLayoutMode.Vertical, AutomaticCanvasSize = true, CanvasSize = new GuiDim2(1, 0, 0, 0), CanvasPosition = new GuiVector2(0, 9999), Alpha = 0.5f });
        var rows = Enumerable.Range(0, 10).Select(_ => document.Add(new GuiFrame { Size = new GuiDim2(1, 0, 0, 30), Alpha = 0.5f }, scroll)).ToList();
        layout.Update(document, Canvas);
        layout.TryGetScroll(scroll.Id, out var info);
        layout.TryGet(rows[9].Id, out var last);
        report.Check("GUI layout: an automatic ScrollFrame canvas fits its children and the scroll is kept inside it",
            info.ContentHeight == 300f && info.ScrollY == 200f && MathF.Abs(last.Rect.Bottom - 200f) < 0.01f, $"{info} {last.Rect}");
        report.Check("GUI layout: children of a ScrollFrame are clipped to it and multiply its Alpha",
            last.Clip == new GuiRect(100, 100, 200, 100) && MathF.Abs(last.Alpha - 0.25f) < 1e-6f, $"{last.Clip} {last.Alpha}");

        // The cache follows LayoutVersion only.
        var rebuilds = layout.Rebuilds;
        rows[0].BorderColor = new GuiRgba(9, 9, 9);
        layout.Update(document, Canvas);
        report.Check("GUI layout: a paint-only change does not lay out again", layout.Rebuilds == rebuilds);
        rows[0].Size = new GuiDim2(1, 0, 0, 31);
        layout.Update(document, Canvas);
        report.Check("GUI layout: a size change does", layout.Rebuilds == rebuilds + 1);
    }

    // ---- Canvas renderer ----

    private sealed class Textures : IGuiTextureSource
    {
        public int Generation => 0;

        public bool TryGet(string image, out GuiTexture texture)
        {
            texture = new GuiTexture(image == "Assets/a.png" ? 11 : 22, 200, 100);
            return image.StartsWith("Assets/", StringComparison.Ordinal);
        }
    }

    public static void Renderer(TestReport report)
    {
        var text = new GuiEstimatedText();
        var document = new GuiDocument();
        var panel = document.Add(new GuiFrame { Size = new GuiDim2(0, 100, 0, 50), CornerRadius = 12, BorderSize = 2, BorderColor = new GuiRgba(255, 0, 0), ShadowSize = 6 });
        var layout = new GuiLayout();
        var renderer = new GuiCanvasRenderer();
        var stats = renderer.Build(layout.Update(document, Canvas), Canvas, 1f, text, null, null, layout);
        var vertices = renderer.Geometry.Vertices;
        report.Check("GUI canvas: a rounded, bordered, shadowed frame is two quads (shadow, then shape), one batch",
            stats is { Quads: 2, Batches: 1, Elements: 1 } && vertices[0].Blur == 6f && vertices[4].Radius == 12f && vertices[4].Border == 2f
            && vertices[4].Color2 == GuiCanvasRenderer.Pack(new GuiRgba(255, 0, 0), 1f), stats.ToString());
        report.Check("GUI canvas: shape corners carry their offset from the centre (the shader's distance)",
            vertices[4].U == -50f && vertices[4].V == -25f && vertices[6].U == 50f && vertices[6].V == 25f && vertices[4].HalfWidth == 50f);

        var second = renderer.Build(layout.Update(document, Canvas), Canvas, 1f, text, null, null, layout);
        report.Check("GUI canvas: an unchanged GUI reuses its geometry (no rebuild, nothing re-made)", !second.Rebuilt && second.Reused == 1);

        panel.GradientEnabled = true;
        panel.GradientColor = new GuiRgba(0, 0, 255);
        panel.GradientRotation = 0f;
        panel.BackgroundColor = new GuiColor(255, 255, 255);
        var third = renderer.Build(layout.Update(document, Canvas), Canvas, 1f, text, null, null, layout);
        vertices = renderer.Geometry.Vertices;
        report.Check("GUI canvas: a horizontal gradient runs from the left corners to the right ones",
            third.Rebuilt && vertices[4].Color == GuiCanvasRenderer.Pack(new GuiRgba(255, 255, 255), 1f) && vertices[5].Color == GuiCanvasRenderer.Pack(new GuiRgba(0, 0, 255), 1f));

        // Many elements: only the changed one is re-made; offscreen and clipped-away ones add nothing.
        var many = new GuiDocument();
        var items = Enumerable.Range(0, 200).Select(i => many.Add(new GuiFrame { Position = new GuiDim2(0, i * 10 + 4, 0, 0), Size = new GuiDim2(0, 8, 0, 8) })).ToList();
        var manyRenderer = new GuiCanvasRenderer();
        var manyLayout = new GuiLayout();
        var first = manyRenderer.Build(manyLayout.Update(many, Canvas), Canvas, 1f, text, null, null, manyLayout);
        // Anything within 3 px of the canvas still draws (antialiased edges, the focus ring): x = 804 is past it.
        report.Check("GUI canvas: elements past the canvas edge are culled (80 on screen of 200)", first.Elements == 80 && first.Culled == 120, first.ToString());
        items[3].BackgroundColor = new GuiColor(1, 2, 3);
        var after = manyRenderer.Build(manyLayout.Update(many, Canvas), Canvas, 1f, text, null, null, manyLayout);
        report.Check("GUI canvas: one changed element is re-made, the other 79 reused", after is { Rebuilt: true, Reused: 79 }, after.ToString());

        var clipper = many.Add(new GuiFrame { Position = new GuiDim2(0, 0, 0, 100), Size = new GuiDim2(0, 50, 0, 50), ClipsChildren = true });
        var inner = many.Add(new GuiFrame { Position = new GuiDim2(0, 40, 0, 40), Size = new GuiDim2(0, 30, 0, 30) }, clipper);
        many.Add(new GuiFrame { Position = new GuiDim2(0, 60, 0, 0), Size = new GuiDim2(0, 30, 0, 30) }, clipper);
        manyRenderer.Build(manyLayout.Update(many, Canvas), Canvas, 1f, text, null, null, manyLayout);
        var geometry = manyRenderer.Geometry;
        var lastQuad = geometry.QuadCount - 1;
        var cut = geometry.Vertices[lastQuad * 4 + 2];
        report.Check("GUI canvas: a child is cut to its clipping parent on the CPU (a child fully outside draws nothing)",
            cut.X == 50f && cut.Y == 150f && geometry.Vertices[lastQuad * 4].X == 40f, $"{cut.X},{cut.Y}");

        // Pictures: batches break only where a different texture is needed; draw order is kept.
        var pictures = new GuiDocument();
        pictures.Add(new GuiImage { Image = "Assets/a.png", Size = new GuiDim2(0, 10, 0, 10) });
        pictures.Add(new GuiFrame { Size = new GuiDim2(0, 10, 0, 10) });
        pictures.Add(new GuiImage { Image = "Assets/a.png", Size = new GuiDim2(0, 10, 0, 10) });
        pictures.Add(new GuiImage { Image = "Assets/b.png", Size = new GuiDim2(0, 10, 0, 10), ScaleMode = GuiScaleMode.Fit });
        pictures.Add(new GuiText { Text = "Hi", Size = new GuiDim2(0, 40, 0, 20) });
        var pictureRenderer = new GuiCanvasRenderer();
        var pictureLayout = new GuiLayout();
        var pictureStats = pictureRenderer.Build(pictureLayout.Update(pictures, Canvas), Canvas, 1f, text, new Textures(), null, pictureLayout);
        var batches = pictureRenderer.Geometry.Batches;
        report.Check("GUI canvas: same-texture pictures share a batch; a new texture starts one (2 batches for a, a, b)",
            batches.Count == 2 && batches[0].Texture == 11 && batches[1].Texture == 22 && pictureStats.Quads == 6, string.Join(" ", batches));
        var fit = pictureRenderer.Geometry.Vertices[3 * 4];
        report.Check("GUI canvas: Fit keeps a 2:1 picture's shape inside a square box", fit.Y == 2.5f && pictureRenderer.Geometry.Vertices[3 * 4 + 2].Y == 7.5f);

        // Text: wrapping and truncation.
        var block = renderer.Measure(text, "aaaa bbbb cccc", 10f, GuiFontWeight.Regular, 40f);
        var twoLines = renderer.Measure(text, "aaaa bbbb cccc", 10f, GuiFontWeight.Regular, 50f);
        var oneLine = renderer.Measure(text, "aaaa bbbb cccc", 10f, GuiFontWeight.Regular, 0f);
        report.Check("GUI canvas: text wraps at spaces to the width (estimated 5 px a character, 12.5 px lines: 3, 2, then 1 line unwrapped)",
            block.Width == 20f && block.Height == 37.5f && twoLines.Width == 45f && twoLines.Height == 25f && oneLine.Width == 70f && oneLine.Height == 12.5f,
            $"{block} {twoLines} {oneLine}");
    }

    // ---- Runtime ----

    public static void Runtime(TestReport report)
    {
        var document = new GuiDocument();
        var active = document.Add(new GuiFrame { Name = "Card", Position = new GuiDim2(0, 0, 0, 0), Size = new GuiDim2(0, 100, 0, 100), Active = true });
        var plain = document.Add(new GuiFrame { Name = "Back", Position = new GuiDim2(0, 0, 0, 200), Size = new GuiDim2(0, 100, 0, 100) });
        var toggle = document.Add(new GuiToggle { Position = new GuiDim2(0, 200, 0, 0), Size = new GuiDim2(0, 100, 0, 30) });
        var radioA = document.Add(new GuiToggle { Style = GuiToggleStyle.Radio, Group = "r", Checked = true, Position = new GuiDim2(0, 200, 0, 40), Size = new GuiDim2(0, 100, 0, 30) });
        var radioB = document.Add(new GuiToggle { Style = GuiToggleStyle.Radio, Group = "r", Position = new GuiDim2(0, 200, 0, 80), Size = new GuiDim2(0, 100, 0, 30) });
        var slider = document.Add(new GuiSlider { Position = new GuiDim2(0, 400, 0, 0), Size = new GuiDim2(0, 218, 0, 24), KnobSize = 18, MaxValue = 100, Step = 1 });
        var dropdown = document.Add(new GuiDropdown { Position = new GuiDim2(0, 400, 0, 100), Size = new GuiDim2(0, 200, 0, 30), Options = ["Low", "Medium", "High"] });
        var disabled = document.Add(new GuiToggle { Enabled = false, Position = new GuiDim2(0, 200, 0, 300), Size = new GuiDim2(0, 100, 0, 30) });
        var runtime = new GuiRuntime(document);
        var events = new List<GuiElementEvent>();
        var clicks = new List<int>();
        runtime.ElementEvent += events.Add;
        runtime.ButtonClicked += clicks.Add;
        void Click(float x, float y)
        {
            runtime.UpdatePointer(Canvas, x, y, true, true, true, false);
            runtime.UpdatePointer(Canvas, x, y, true, false, false, true);
        }

        var docActive = runtime.Document.Find(active.Id)!;
        Click(50, 50);
        report.Check("GUI runtime: an Active frame is clicked and blocks the game under it", clicks.SequenceEqual([active.Id]));
        runtime.UpdatePointer(Canvas, 50, 250, true, false, false, false);
        report.Check("GUI runtime: a plain frame does not take the pointer (the game gets it)", !runtime.PointerBlocked && runtime.PointerElementId is null);
        runtime.UpdatePointer(Canvas, 50, 50, true, false, false, false);
        report.Check("GUI runtime: over an Active element the pointer is blocked", runtime.PointerBlocked && runtime.PointerElementId == docActive.Id);

        Click(250, 15);
        var docToggle = (GuiToggle)runtime.Document.Find(toggle.Id)!;
        report.Check("GUI runtime: a click flips a Toggle and reports the change", docToggle.Checked && events.Any(e => e is { Kind: GuiElementEventKind.ValueChanged } && e.Id == toggle.Id));
        Click(250, 95);
        report.Check("GUI runtime: checking a radio unchecks the others of its group",
            ((GuiToggle)runtime.Document.Find(radioB.Id)!).Checked && !((GuiToggle)runtime.Document.Find(radioA.Id)!).Checked);
        events.Clear();
        Click(250, 315);
        report.Check("GUI runtime: a disabled Toggle blocks but does not change", !((GuiToggle)runtime.Document.Find(disabled.Id)!).Checked && events.Count == 0 && runtime.PointerBlocked);

        // Slider: press on the track sets the value; dragging follows the pointer even past the end.
        var docSlider = (GuiSlider)runtime.Document.Find(slider.Id)!;
        runtime.UpdatePointer(Canvas, 409 + 50, 12, true, true, true, false);
        var pressedValue = docSlider.Value;
        runtime.UpdatePointer(Canvas, 900, 12, true, false, true, false);
        var draggedValue = docSlider.Value;
        runtime.UpdatePointer(Canvas, 900, 12, true, false, false, true);
        report.Check("GUI runtime: a Slider takes the value under the pointer and follows a drag (to the end, on its step)",
            pressedValue == 25d && draggedValue == 100d, $"{pressedValue} {draggedValue}");

        // Dropdown: a click opens it; a click on an option chooses it and closes the list; a press outside only closes.
        var docDropdown = (GuiDropdown)runtime.Document.Find(dropdown.Id)!;
        Click(500, 115);
        report.Check("GUI runtime: a click opens a Dropdown's list", runtime.OpenDropdownId == dropdown.Id);
        Click(500, 130 + 30 + 15);
        report.Check("GUI runtime: clicking the second option chooses it and closes the list", docDropdown.SelectedIndex == 2 && docDropdown.Selected == "Medium" && runtime.OpenDropdownId is null);
        Click(500, 115);
        clicks.Clear();
        var consumed = runtime.UpdatePointer(Canvas, 50, 50, true, true, true, false);
        runtime.UpdatePointer(Canvas, 50, 50, true, false, false, true);
        report.Check("GUI runtime: a press outside an open list only closes it (nothing under it is clicked)", consumed && runtime.OpenDropdownId is null && clicks.Count == 0);

        // Wheel over a ScrollFrame; a thumb drag; a Draggable element; a Modal; tooltips; navigation.
        var scrollDoc = new GuiDocument();
        var scroll = scrollDoc.Add(new GuiScrollFrame { Size = new GuiDim2(0, 200, 0, 100), CanvasSize = new GuiDim2(1, 0, 0, 500) });
        var inside = scrollDoc.Add(new GuiButton { Size = new GuiDim2(0, 100, 0, 30) }, scroll);
        var drag = scrollDoc.Add(new GuiFrame { Position = new GuiDim2(0, 300, 0, 300), Size = new GuiDim2(0, 50, 0, 50), Draggable = true, Tooltip = "Drag me" });
        var scrollRuntime = new GuiRuntime(scrollDoc);
        var scrollEvents = new List<GuiElementEvent>();
        scrollRuntime.ElementEvent += scrollEvents.Add;
        long now = 0;
        scrollRuntime.Clock = () => now;
        scrollRuntime.UpdatePointer(Canvas, 50, 15, true, false, false, false, -2f);
        var docScroll = (GuiScrollFrame)scrollRuntime.Document.Find(scroll.Id)!;
        report.Check("GUI runtime: the wheel over a ScrollFrame's child scrolls it (2 notches down = 96 px) and reports the wheel",
            docScroll.CanvasPosition.Y == 96f && scrollEvents.Any(e => e.Kind == GuiElementEventKind.Scroll && e.Id == inside.Id && e.DeltaY == -2f), docScroll.CanvasPosition.ToString());
        scrollRuntime.UpdatePointer(Canvas, 196, 30, true, true, true, false);
        scrollRuntime.UpdatePointer(Canvas, 196, 95, true, false, true, false);
        scrollRuntime.UpdatePointer(Canvas, 196, 95, true, false, false, true);
        report.Check("GUI runtime: dragging the scroll bar thumb to the bottom scrolls to the end", docScroll.CanvasPosition.Y == 400f, docScroll.CanvasPosition.ToString());

        var docDrag = scrollRuntime.Document.Find(drag.Id)!;
        scrollRuntime.UpdatePointer(Canvas, 320, 320, true, true, true, false);
        scrollRuntime.UpdatePointer(Canvas, 322, 321, true, false, true, false);
        var beforeThreshold = docDrag.Position;
        scrollRuntime.UpdatePointer(Canvas, 340, 330, true, false, true, false);
        scrollRuntime.UpdatePointer(Canvas, 340, 330, true, false, false, true);
        report.Check("GUI runtime: a Draggable element moves only past the threshold, then keeps its grab offset (start, drag, end reported)",
            beforeThreshold == drag.Position && docDrag.Position == new GuiDim2(0, 320, 0, 310)
            && scrollEvents.Count(e => e.Id == drag.Id && e.Kind is GuiElementEventKind.DragStart or GuiElementEventKind.DragEnd) == 2, docDrag.Position.ToString());

        scrollEvents.Clear();
        scrollRuntime.UpdatePointer(Canvas, 330, 320, true, false, false, false);
        now += 100;
        scrollRuntime.UpdatePointer(Canvas, 330, 320, true, false, false, false);
        var early = scrollRuntime.TooltipId;
        now += GuiRuntime.TooltipDelayMilliseconds;
        scrollRuntime.UpdatePointer(Canvas, 330, 320, true, false, false, false);
        report.Check("GUI runtime: a tooltip shows only after the pointer rests", early is null && scrollRuntime.TooltipId == drag.Id);

        var modal = scrollRuntime.Document.Add(new GuiFrame { Position = new GuiDim2(0, 500, 0, 0), Size = new GuiDim2(0, 100, 0, 100), Modal = true });
        var modalButton = scrollRuntime.Document.Add(new GuiButton { Size = new GuiDim2(0, 50, 0, 20) }, modal);
        var modalClicks = new List<int>();
        scrollRuntime.ButtonClicked += modalClicks.Add;
        var blockedPress = scrollRuntime.UpdatePointer(Canvas, 50, 15, true, true, true, false);
        scrollRuntime.UpdatePointer(Canvas, 50, 15, true, false, false, true);
        scrollRuntime.UpdatePointer(Canvas, 510, 5, true, true, true, false);
        scrollRuntime.UpdatePointer(Canvas, 510, 5, true, false, false, true);
        report.Check("GUI runtime: while a Modal shows, presses elsewhere are used up and only its contents can be clicked",
            blockedPress && modalClicks.SequenceEqual([modalButton.Id]) && scrollRuntime.PointerBlocked);

        // Navigation (opt-in): Tab cycles controls, Activate clicks, Left / Right move a Slider.
        runtime.NavigationEnabled = true;
        runtime.HandleNavigation(GuiNavigation.Next);
        var firstFocus = runtime.NavigationFocusId;
        runtime.HandleNavigation(GuiNavigation.Next);
        report.Check("GUI navigation: Tab starts at the first control and moves on in draw order (disabled ones skipped)",
            firstFocus == active.Id && runtime.NavigationFocusId == toggle.Id, $"{firstFocus} {runtime.NavigationFocusId}");
        var before = docToggle.Checked;
        runtime.HandleNavigation(GuiNavigation.Activate);
        report.Check("GUI navigation: Activate presses the selected control", docToggle.Checked != before);
        runtime.SelectElement(slider.Id);
        var sliderBefore = docSlider.Value;
        runtime.HandleNavigation(GuiNavigation.Left);
        report.Check("GUI navigation: Left moves a selected Slider down one step", docSlider.Value == sliderBefore - 1d);
        report.Check("GUI navigation: a disabled control cannot be selected", !runtime.SelectElement(disabled.Id));
        runtime.NavigationEnabled = false;
        report.Check("GUI navigation: turning it off clears the selection and ignores input", runtime.NavigationFocusId is null && !runtime.HandleNavigation(GuiNavigation.Next));
        runtime.Dispose();
        scrollRuntime.Dispose();
    }

    // ---- Lua ----

    private const string LuaProbe = """
        local changed, completed, frame = {}, 0, 0
        function Start()
          local types = UI.GetTypes()
          chk("types", #types == 10 and types[6] == "ScrollFrame" and types[10] == "Dropdown")
          local placed = UI.Create("Frame", { Name = "Placed" })
          placed.Position = Dim2.new(0.5, -10, 0, 40)
          placed.Size = { 0, 120, 0, 30 }
          placed.AnchorPoint = Vector2.new(0.5, 2)
          local px, pxo, py, pyo = placed:GetPosition()
          chk("position_props", placed.Position == Dim2.new(0.5, -10, 0, 40) and px == 0.5 and pxo == -10 and pyo == 40
            and placed.Size == Dim2.new(0, 120, 0, 30) and placed.AnchorPoint.x == 0.5 and placed.AnchorPoint.y == 1
            and not pcall(function() placed.Position = Dim2.new(0 / 0, 0, 0, 0) end) and not pcall(function() placed.Size = "big" end))
          placed:Destroy()
          -- Members run interpreted for their first calls, then compiled: the same results and errors on both sides.
          local tiers, sameErrors = UI.Create("Frame"), true
          for i = 1, 20 do
            local ok, why = pcall(function() tiers.CornerRadius = 0 / 0 end)
            sameErrors = sameErrors and not ok and tostring(why):find("CornerRadius: value must be a finite number", 1, true) ~= nil
            tiers.CornerRadius = i
            sameErrors = sameErrors and tiers.CornerRadius == i
          end
          chk("interpreted_then_compiled", sameErrors)
          tiers:Destroy()
          local panel = UI.Create("Frame", { Name = "Panel", Size = { 0, 300, 0, 200 } })
          panel.CornerRadius = 12
          panel.BorderColor = Color.fromHex("#FF0000")
          panel.ShadowOffset = Vector2.new(2, 3)
          panel.Layout = "Vertical"
          chk("properties", panel.CornerRadius == 12 and panel.BorderColor.r == 1 and panel.ShadowOffset.y == 3 and panel.Layout == "Vertical")
          chk("bad_enum", not pcall(function() panel.Layout = "Diagonal" end))
          chk("bad_kind", not pcall(function() panel.CornerRadius = "big" end))
          chk("unknown", not pcall(function() panel.Bogus = 1 end))
          chk("type_specific", not pcall(function() return panel.Value end))
          panel.Color = Color.new(0, 0.5, 1)
          chk("legacy_color_table", panel.Color == "#0080FF")
          local slider = UI.Create("Slider", { Parent = panel })
          slider.MaxValue = 10
          slider.Step = 1
          slider.Value = 3.6
          chk("slider", slider.Type == "Slider" and slider.Value == 4 and slider.Enabled == true)
          slider:OnValueChanged(function(value) changed[#changed + 1] = value end)
          local toggle = UI.Create("Toggle", { Parent = panel, Text = "Sound" })
          chk("toggle_text", toggle.Text == "Sound" and toggle.TextColor.r == 1)
          local dropdown = UI.Create("Dropdown", { Parent = panel })
          dropdown.Options = { "Low", "High" }
          dropdown.SelectedIndex = 2
          chk("dropdown", dropdown.Selected == "High" and #dropdown.Options == 2)
          chk("frame_onclick", pcall(function() panel:OnClick(function() end) end) and panel.Active == true)
          chk("textbox_still_no_onclick", not pcall(function() return UI.Create("TextBox", { Position = { 0, 0, 0, 500 } }).OnClick end))
          local fade = Tween.Create(panel, { Time = 0.1, Easing = "Linear" }, { Alpha = 0, Position = Dim2.new(0, 100, 0, 0) })
          fade:OnCompleted(function() completed = completed + 1 end)
          fade:Play()
          chk("tween_playing", fade.State == "Playing")
          chk("tween_bad_property", not pcall(Tween.Create, panel, {}, { Bogus = 1 }))
          chk("tween_bad_easing", not pcall(Tween.Create, panel, { Easing = "Wobbly" }, { Alpha = 0 }))
          chk("tween_bad_goal", not pcall(Tween.Create, panel, {}, { Alpha = "none" }))
          chk("tween_bad_info", not pcall(Tween.Create, panel, { Tme = 1 }, { Alpha = 0 }))
          PANEL, FADE, SLIDER = panel, fade, slider
          UI.SetNavigationEnabled(true)
          chk("navigation", UI.GetNavigationEnabled() == true and UI.SetSelected(slider) == true)
          chk("navigation_selected", UI.GetSelected() == slider)
          chk("pointer_free", UI.IsPointerOverGui() == false and UI.GetHovered() == nil)
          local w = panel:GetAbsoluteSize()
          chk("absolute_size_before_layout", w.x == 0 or w.x == 300)
        end
        function Update()
          frame = frame + 1
          if frame == 12 then
            local _, xOffset = PANEL:GetPosition()
            chk("tween_done", FADE.State == "Completed" and completed == 1 and PANEL.Alpha == 0 and xOffset == 100)
            chk("value_changed", #changed == 1 and changed[1] == 7)
            local size = PANEL:GetAbsoluteSize()
            chk("absolute_size", size.x == 300 and size.y == 200)
          end
        end
        """;

    public static void Lua(TestReport report, string dir)
    {
        var root = Path.Combine(dir, "GuiLua");
        // Tween's curves (C#) and Easing.evaluate (Lua) are the same functions: same names, same numbers.
        var parity = new System.Text.StringBuilder("local easingParity = true\nlocal easingNames = {}\n");
        foreach (var name in GuiEasing.Names.Order(StringComparer.Ordinal))
        {
            parity.Append(System.Globalization.CultureInfo.InvariantCulture, $"easingNames[#easingNames + 1] = \"{name}\"\n");
            foreach (var t in new[] { 0d, 0.1, 0.25, 0.4, 0.5, 0.6, 0.75, 0.9, 1d })
            {
                parity.Append(System.Globalization.CultureInfo.InvariantCulture,
                    $"if math.abs(Easing.evaluate(\"{name}\", {t:R}) - {GuiEasing.Find(name)!(t):R}) > 1e-12 then easingParity = false end\n");
            }
        }

        parity.Append("local luaNames = Easing.names()\nif #luaNames ~= #easingNames then easingParity = false end\n");
        parity.Append("for i = 1, #luaNames do if luaNames[i] ~= easingNames[i] then easingParity = false end end\n");
        parity.Append("chk(\"easing_parity\", easingParity)\n");
        WriteScript(root, "Gui.lua", ChkFunction + LuaProbe.Replace("function Start()", "function Start()\n" + parity, StringComparison.Ordinal));
        var workspace = new Workspace();
        workspace.AddPart(MakePart("Holder", new Vector3(0, 3, 0), new Vector3(1, 1, 1), true, "Assets/Scripts/Gui.lua"));
        var log = new OutputLog();
        var faults = new List<PlayScriptFault>();
        var play = StartPlay(root, workspace, new GuiDocument(), log, faults);
        Step(play, 1, faults);
        var gui = play.Gui!;
        gui.Update(Canvas);
        var slider = gui.Document.Elements.OfType<GuiSlider>().Single();
        gui.Layout.TryGet(slider.Id, out var entry);
        var (track, _, _, _) = GuiWidgetGeometry.Slider(slider, entry.Rect, 1f);
        gui.UpdatePointer(Canvas, track.X + track.Width * 0.7f, track.Y, true, true, true, false);
        gui.UpdatePointer(Canvas, track.X + track.Width * 0.7f, track.Y, true, false, false, true);
        Step(play, 12, faults);
        AssertLuaChecks(report, "GUI (Lua)", log,
        [
            "types", "position_props", "interpreted_then_compiled", "properties", "bad_enum", "bad_kind", "unknown", "type_specific", "legacy_color_table", "slider", "toggle_text", "dropdown",
            "frame_onclick", "textbox_still_no_onclick", "tween_playing", "tween_bad_property", "tween_bad_easing", "tween_bad_goal", "tween_bad_info",
            "navigation", "navigation_selected", "pointer_free", "easing_parity", "absolute_size_before_layout", "tween_done", "value_changed", "absolute_size"
        ]);
        AssertNoFaults(report, "GUI (Lua)", faults);
        play.Stop(workspace);
        play.Dispose();
    }

    // ---- require("Wisko.UI") ----

    private const string KitProbe = """
        local Kit = require("Wisko.UI")
        local chosen, selected, frame = nil, {}, 0
        function Start()
          local panel = Kit.Panel({ Name = "KitPanel" })
          chk("panel", panel.Type == "Frame" and panel.Layout == "Vertical" and panel.CornerRadius == 8 and panel.ShadowSize == 12)
          local label = Kit.Label(panel, "Settings")
          chk("label", label.Text == "Settings" and label.AutoSize == "Both")
          local clicked = 0
          local button = Kit.Button(panel, "Go", function(b) clicked = clicked + 1 end)
          chk("button", button.Type == "Button" and button.Text == "Go" and button.FontWeight == "SemiBold")
          local list = Kit.List(panel, { "a", "b", "c" })
          chk("list", list.Type == "ScrollFrame" and #list:GetChildren() == 3 and list:GetChildren()[2].Text == "b")
          Kit.SetItems(list, { 1, 2 })
          chk("list_refill", #list:GetChildren() == 2)
          local tabs = Kit.Tabs(nil, { "Audio", "Video" }, function(name) selected[#selected + 1] = name end)
          chk("tabs", tabs.Selected == "Audio" and tabs.Pages.Audio.Visible == true and tabs.Pages.Video.Visible == false)
          tabs.Select("Video")
          chk("tabs_select", selected[2] == "Video" and tabs.Pages.Video.Visible == true and tabs.Pages.Audio.Visible == false)
          chk("theme_bad", not pcall(Kit.SetTheme, "Neon"))
          Kit.SetTheme("Light")
          chk("theme", Kit.GetTheme().Text == "#16181D")
          Kit.SetTheme("Dark")
          local box = Kit.Dialog({ Title = "Quit?", Text = "Progress is saved.", Buttons = { "Stay", "Quit" } }, function(choice) chosen = choice end)
          chk("dialog", box ~= nil and UI.Find("Dialog").Modal == true)
          TOAST = Kit.Toast("Saved", 0.05)
          chk("toast", TOAST.Name == "Toast")
          chk("bad_option", not pcall(Kit.Panel, { Bogus = 1 }) and UI.Find("KitPanel") == panel)
          chk("create_extended_options", UI.Create("Slider", { MaxValue = 10, Step = 1, Value = 6 }).Value == 6)
        end
        function Update()
          frame = frame + 1
          if frame == 40 then
            chk("dialog_choice", chosen == "Quit" and UI.Find("Dialog") == nil)
            chk("toast_gone", UI.Find("Toast") == nil)
          end
        end
        """;

    public static void Kit(TestReport report, string dir)
    {
        var root = Path.Combine(dir, "GuiKit");
        WriteScript(root, "Kit.lua", ChkFunction + KitProbe);
        var workspace = new Workspace();
        workspace.AddPart(MakePart("Holder", new Vector3(0, 3, 0), new Vector3(1, 1, 1), true, "Assets/Scripts/Kit.lua"));
        var log = new OutputLog();
        var faults = new List<PlayScriptFault>();
        var play = StartPlay(root, workspace, new GuiDocument(), log, faults);
        Step(play, 1, faults);
        var gui = play.Gui!;
        gui.Update(Canvas);

        // The modal shade takes every press; only the dialog's own buttons can be clicked.
        var go = gui.Document.Elements.OfType<GuiButton>().First(b => b.Text == "Go");
        gui.Layout.TryGet(go.Id, out var goEntry);
        var blocked = gui.UpdatePointer(Canvas, goEntry.Rect.X + 5, goEntry.Rect.Y + 5, true, true, true, false);
        gui.UpdatePointer(Canvas, goEntry.Rect.X + 5, goEntry.Rect.Y + 5, true, false, false, true);
        var quit = gui.Document.Elements.OfType<GuiButton>().First(b => b.Text == "Quit");
        gui.Layout.TryGet(quit.Id, out var quitEntry);
        var center = (X: quitEntry.Rect.X + quitEntry.Rect.Width / 2, Y: quitEntry.Rect.Y + quitEntry.Rect.Height / 2);
        gui.UpdatePointer(Canvas, center.X, center.Y, true, true, true, false);
        gui.UpdatePointer(Canvas, center.X, center.Y, true, false, false, true);
        report.Check("Wisko.UI: a dialog is modal (a press elsewhere is used up) and its button is clickable", blocked && gui.PointerBlocked);
        Step(play, 40, faults);
        AssertLuaChecks(report, "Wisko.UI", log,
        [
            "panel", "label", "button", "list", "list_refill", "tabs", "tabs_select", "theme_bad", "theme", "dialog", "toast", "bad_option",
            "create_extended_options", "dialog_choice", "toast_gone"
        ]);
        AssertNoFaults(report, "Wisko.UI", faults);
        play.Stop(workspace);
        play.Dispose();
    }

    // ---- Editor pieces (pure parts; the windowed flow drives the real editor) ----

    /// <summary>The glyph atlas starts zeroed: bilinear sampling at a glyph's edge reads its padding gutter, and a new
    /// texture's contents are undefined (seen as faint vertical lines beside large letters before this check).</summary>
    public static void GlyphAtlasStartsZeroed(TestReport report)
    {
        var surface = new RecordingAtlasSurface();
        using (var atlas = new Wisko.Engine.Text.GlyphAtlas(surface))
        {
            atlas.Initialize();
            report.Check("Text: a new glyph atlas is zeroed before any glyph goes in (its padding gutters hold no undefined pixels)",
                surface.Uploads.Count == 1 && surface.Uploads[0] is (0, 0, Wisko.Engine.Text.GlyphAtlas.Size, Wisko.Engine.Text.GlyphAtlas.Size, var data)
                && data.Length == Wisko.Engine.Text.GlyphAtlas.Size * Wisko.Engine.Text.GlyphAtlas.Size && data.All(b => b == 0),
                string.Join("; ", surface.Uploads.Select(u => $"{u.X},{u.Y} {u.Width}x{u.Height}")));
        }
    }

    private sealed class RecordingAtlasSurface : Wisko.Engine.Text.IGlyphAtlasSurface
    {
        public List<(int X, int Y, int Width, int Height, byte[] Data)> Uploads { get; } = [];

        public int Handle => 1;

        public void Create(int size)
        {
        }

        public void Upload(int x, int y, int width, int height, byte[] coverage) => Uploads.Add((x, y, width, height, (byte[])coverage.Clone()));

        public void Dispose()
        {
        }
    }

    public static void EditorPieces(TestReport report)
    {
        var pc = Wisko.Engine.Input.EditorShortcuts.Evaluate(Wisko.Engine.Input.ShortcutConvention.PcStyle, true, false, false, letter => letter == 'C');
        var pcPaste = Wisko.Engine.Input.EditorShortcuts.Evaluate(Wisko.Engine.Input.ShortcutConvention.PcStyle, true, false, false, letter => letter == 'V');
        var mac = Wisko.Engine.Input.EditorShortcuts.Evaluate(Wisko.Engine.Input.ShortcutConvention.MacStyle, false, true, false, letter => letter == 'C');
        var plain = Wisko.Engine.Input.EditorShortcuts.Evaluate(Wisko.Engine.Input.ShortcutConvention.PcStyle, false, false, false, letter => letter is 'C' or 'V');
        report.Check("GUI editor: Ctrl+C / Ctrl+V copy and paste (Command on macOS); plain C and V do nothing",
            pc is { Copy: true, Paste: false } && pcPaste is { Paste: true, Copy: false } && mac.Copy && !plain.Copy && !plain.Paste);

        report.Check("GUI editor: every fixed preview has a size and a label; Viewport has none",
            GuiPreviewSizes.All.All(p => p == GuiPreviewSize.Viewport ? GuiPreviewSizes.PixelsOf(p) is null : GuiPreviewSizes.PixelsOf(p) is { Width: > 0, Height: > 0 })
            && GuiPreviewSizes.All.Select(GuiPreviewSizes.LabelOf).Distinct().Count() == GuiPreviewSizes.All.Count
            && GuiPreviewSizes.PixelsOf(GuiPreviewSize.PhonePortrait) == (1080f, 1920f));
        report.Check("GUI editor: the UI section has the Elements menu", ToolBench.ControlsOf(ToolBenchSection.UI).Contains(ToolbarControl.GuiAdd));

        var document = new GuiDocument();
        var panel = document.Add(new GuiFrame { Name = "Panel", CornerRadius = 6 });
        document.Add(new GuiSlider { Name = "Volume", MaxValue = 5 }, panel);
        var clip = GuiDocument.CopyDetached(panel);
        panel.CornerRadius = 1;
        var other = new GuiDocument();
        var pasted = other.Add(clip);
        report.Check("GUI editor: a copied element is independent of the original and pastes (with its children, fresh Ids) into any document",
            clip.Document == other && pasted.CornerRadius == 6 && pasted.Children is [GuiSlider { Name: "Volume", MaxValue: 5d } child] && child.Id != 0 && other.Count == 2);
        report.Check("GUI editor: inspector labels split property names into words", Wisko.Engine.UI.GuiPanel.Words("GradientRotation") == "Gradient Rotation"
            && Wisko.Engine.UI.GuiPanel.Words("MaxValue") == "Max Value" && Wisko.Engine.UI.GuiPanel.Words("Alpha") == "Alpha");
    }

    // ---- Generated documentation ----

    /// <summary>
    /// The checked-in docs/lua-api files are exactly what the engine's definitions generate (regenerate with
    /// --generate-lua-api-docs docs), and every generated member is documented in all three.
    /// </summary>
    public static void DocsDrift(TestReport report)
    {
        var root = RepositoryRoot();
        foreach (var (path, generate) in Wisko.Engine.Scripting.Api.LuaApiDocs.Files)
        {
            var file = Path.Combine(root, "docs", path.Replace('/', Path.DirectorySeparatorChar));
            var expected = generate();
            var actual = File.Exists(file) ? File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal) : null;
            var firstDifference = actual is null ? -1 : Enumerable.Range(0, System.Math.Min(actual.Length, expected.Length)).FirstOrDefault(i => actual[i] != expected[i], -1);
            report.Check($"Lua API docs: docs/{path} is up to date with the engine (regenerate: Wisko.Tests --generate-lua-api-docs docs)",
                actual == expected,
                actual is null ? "missing" : $"differs at character {(firstDifference < 0 ? System.Math.Min(actual.Length, expected.Length) : firstDifference)}");
        }

        var model = Wisko.Engine.Scripting.Api.LuaApiModel.Current;
        var markdown = Wisko.Engine.Scripting.Api.LuaApiDocs.Markdown();
        var definitions = Wisko.Engine.Scripting.Api.LuaApiDocs.LuaLs();
        var undocumented = new List<string>();
        foreach (var table in model.Tables)
        {
            foreach (var name in table.Functions.Select(f => f.Name).Concat(table.Properties.Select(p => p.Name)))
            {
                if (!markdown.Contains($"`{name}`", StringComparison.Ordinal) && !markdown.Contains($"{table.Name}.{name}(", StringComparison.Ordinal)
                    && !markdown.Contains($"{table.Name}:{name}(", StringComparison.Ordinal) || !definitions.Contains($"---@field {name} ", StringComparison.Ordinal))
                {
                    undocumented.Add($"{table.Name}.{name}");
                }
            }
        }

        report.Check($"Lua API docs: every generated member ({model.Tables.Sum(t => t.Functions.Count + t.Properties.Count)}) is in the reference and the LuaLS definitions",
            undocumented.Count == 0, string.Join(", ", undocumented.Take(20)));
        report.Check("Lua API docs: every generated enum and struct is in the definitions",
            model.Enums.All(e => definitions.Contains($"---@alias {e.Name} ", StringComparison.Ordinal)) && model.Structs.All(s => definitions.Contains($"---@class {s.Name}\n", StringComparison.Ordinal)));
        using (var validator = new Wisko.Engine.ScriptEditor.LuaSyntaxValidator())
        {
            var syntax = validator.Validate(definitions);
            report.Check("Lua API docs: the LuaLS definitions file is valid Lua", syntax is null, syntax?.ToString());
        }

        report.Check("Lua API docs: the docs name no user folder or machine path", !markdown.Contains(":\\Users\\", StringComparison.OrdinalIgnoreCase)
            && !definitions.Contains(":\\Users\\", StringComparison.OrdinalIgnoreCase));
    }

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Wisko.sln")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("the repository (Wisko.sln) was not found above the test binaries");
    }
}
