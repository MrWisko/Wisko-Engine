using Wisko.Engine.Editor;
using Wisko.Engine.Input;
using Wisko.Engine.Math;
using Wisko.Engine.UI;
using Wisko.Engine.World;

namespace Wisko.Engine.Rendering;

// The Sprite panel: ToolBench ▸ Sprite. Every change is one undo step (Edit Mode only).
public sealed partial class Renderer
{
    private const string SpritePlayMessage = "Stop Play Mode to change sprites.";
    private readonly SpritePanel _spritePanel = new();
    private bool _spritePanelOn;
    private string _spriteStatus = string.Empty;
    private string? _spriteDrag;
    private Part[]? _spriteDragParts;
    private PartSnapshot[]? _spriteDragBefore;

    // Decal placing: the picture and size the next click puts on a surface.
    private string? _decalTexture;
    private float _decalSize = 1f;
    private bool _decalPlacing;

    /// <summary>Clicks in the 3D view place decals (the Sprite panel's "Place: click surfaces").</summary>
    internal bool DecalPlacing => _decalPlacing && SpritePanelVisible && !_playMode.IsPlaying;

    internal void SetDecalTool(string? texture, float size, bool placing)
    {
        _decalTexture = texture;
        _decalSize = size;
        _decalPlacing = placing;
    }

    /// <summary>Asks for the selected sprites' text (current text in, new text out; null: cancelled). Answered later through <see cref="ApplySpriteText"/>.</summary>
    internal Action<string>? SpriteTextRequested { get; set; }

    internal bool SpritePanelVisible => _spritePanelOn && _workspace is not null;

    private UiBox SpritePanelRect
    {
        get
        {
            var left = (PhysicsPanelVisible ? PhysicsPanelRect.Width : 0f) + (AnimationPanelVisible ? AnimationPanelRect.Width : 0f)
                + (AudioPanelVisible ? AudioPanelRect.Width : 0f);
            return new UiBox(left, ToolbarRenderer.ToolbarHeight, MathF.Min(SpritePanel.Width, MathF.Max(0f, _width - RightPanelWidth - left)),
                MathF.Max(0f, _height - ToolbarRenderer.ToolbarHeight));
        }
    }

    private bool IsOverSpritePanel(float x, float y) => SpritePanelVisible && SpritePanelRect.Contains(x, y);

    internal void OpenSpritePanel()
    {
        _spritePanelOn = true;
        Console.WriteLine("[Sprite] Panel open");
    }

    private void HandleSpritePanel(InputManager input)
    {
        if (!SpritePanelVisible)
        {
            return;
        }

        var panel = SpritePanelRect;
        if (_spriteDrag is { } dragging)
        {
            _toolbarConsumedClick = true;
            if (input.IsLeftMouseHeld)
            {
                ApplySpriteSlider(dragging, input.MouseX, panel);
            }
            else
            {
                if (_spriteDragParts is { Length: > 0 } parts && _spriteDragBefore is { } before)
                {
                    RecordSpriteChange(dragging == "fps" ? "Sprite Frames/s" : "Sprite Opacity", parts, before);
                }

                _spriteDrag = null;
                _spriteDragParts = null;
                _spriteDragBefore = null;
            }

            return;
        }

        if (!panel.Contains(input.MouseX, input.MouseY))
        {
            return;
        }

        if (input.ScrollDelta != 0f)
        {
            _wheelConsumed = true;
        }

        if (_toolbarConsumedClick || !input.LeftMousePressed)
        {
            return;
        }

        _toolbarConsumedClick = true;
        var (x, y) = (input.MouseX, input.MouseY);
        if (SpritePanel.CloseButton(panel).Contains(x, y))
        {
            _spritePanelOn = false;
            return;
        }

        // Decal tools work whatever is selected.
        if (SpritePanel.DecalImageButton(panel).Contains(x, y))
        {
            if (!_playMode.IsPlaying && TextureRequested?.Invoke() is { } decalImage)
            {
                _decalTexture = decalImage;
                _spriteStatus = $"Decal image: {Path.GetFileName(decalImage)}";
            }

            return;
        }

        if (SpritePanel.DecalSizeTrack(panel).Contains(x, y))
        {
            _spriteDrag = "decalsize";
            _spriteDragParts = [];
            _spriteDragBefore = [];
            ApplySpriteSlider("decalsize", x, panel);
            return;
        }

        if (SpritePanel.PlaceRow(panel).Contains(x, y))
        {
            _decalPlacing = !_decalPlacing;
            _spriteStatus = _decalPlacing ? "Click surfaces in the 3D view to place decals" : string.Empty;
            return;
        }

        if (SpritePanel.ClearDecalsButton(panel).Contains(x, y))
        {
            var withDecals = SelectedPartsArray().Where(part => part.Decals is { Count: > 0 }).ToArray();
            if (withDecals.Length > 0)
            {
                ChangeSprite("Clear Decals", withDecals, part => part.Decals = null);
            }

            return;
        }

        if (SelectedPartsArray() is not { Length: > 0 } selected)
        {
            return;
        }

        if (SpritePanel.MakeButton(panel).Contains(x, y))
        {
            ChangeSprite("Make Sprite", selected, part => part.Sprite ??= new PartSprite());
            return;
        }

        if (SpritePanel.RemoveButton(panel).Contains(x, y))
        {
            ChangeSprite("Show Shape", selected, part => part.Sprite = null);
            return;
        }

        if (!selected.All(part => part.Sprite is not null))
        {
            return;
        }

        var first = selected[0].Sprite!;
        if (SpritePanel.ImageButton(panel).Contains(x, y))
        {
            if (!_playMode.IsPlaying && TextureRequested?.Invoke() is { } image)
            {
                ChangeSprite("Sprite Image", selected, part => part.Sprite = part.Sprite! with { Texture = image, Text = null });
            }
            else if (_playMode.IsPlaying)
            {
                _toast.Show(SpritePlayMessage);
            }
        }
        else if (SpritePanel.TextButton(panel).Contains(x, y))
        {
            if (_playMode.IsPlaying)
            {
                _toast.Show(SpritePlayMessage);
            }
            else
            {
                SpriteTextRequested?.Invoke(first.Text ?? string.Empty);
            }
        }
        else if (SpritePanel.FacingChoice(panel).Contains(x, y))
        {
            var facings = Enum.GetValues<SpriteFacing>();
            var step = x < SpritePanel.FacingChoice(panel).X + SpritePanel.FacingChoice(panel).Width * 0.5f ? -1 : 1;
            var next = facings[((int)first.Facing + step + facings.Length) % facings.Length];
            ChangeSprite("Sprite Facing", selected, part => part.Sprite = part.Sprite! with { Facing = next });
        }
        else if (SpritePanel.ColumnsChoice(panel).Contains(x, y))
        {
            var step = x < SpritePanel.ColumnsChoice(panel).X + SpritePanel.ColumnsChoice(panel).Width * 0.5f ? -1 : 1;
            ChangeSprite("Sprite Columns", selected, part => part.Sprite = part.Sprite! with { Columns = part.Sprite.Columns + step });
        }
        else if (SpritePanel.RowsChoice(panel).Contains(x, y))
        {
            var step = x < SpritePanel.RowsChoice(panel).X + SpritePanel.RowsChoice(panel).Width * 0.5f ? -1 : 1;
            ChangeSprite("Sprite Rows", selected, part => part.Sprite = part.Sprite! with { Rows = part.Sprite.Rows + step });
        }
        else if (SpritePanel.FpsTrack(panel).Contains(x, y) || SpritePanel.OpacityTrack(panel).Contains(x, y))
        {
            if (_playMode.IsPlaying)
            {
                _toast.Show(SpritePlayMessage);
                return;
            }

            _spriteDrag = SpritePanel.FpsTrack(panel).Contains(x, y) ? "fps" : "opacity";
            _spriteDragParts = selected;
            _spriteDragBefore = selected.Select(PartSnapshot.FromPart).ToArray();
            ApplySpriteSlider(_spriteDrag, x, panel);
        }
        else if (SpritePanel.AdditiveRow(panel).Contains(x, y))
        {
            var on = !selected.All(part => part.Sprite!.Additive);
            ChangeSprite("Sprite Additive", selected, part => part.Sprite = part.Sprite! with { Additive = on });
        }
        else if (SpritePanel.LitRow(panel).Contains(x, y))
        {
            var on = !selected.All(part => part.Sprite!.Lit);
            ChangeSprite("Sprite Lit", selected, part => part.Sprite = part.Sprite! with { Lit = on });
        }
        else if (SpritePanel.BackgroundRow(panel).Contains(x, y))
        {
            var on = !selected.All(part => part.Sprite!.TextBackground);
            ChangeSprite("Sprite Text Background", selected, part => part.Sprite = part.Sprite! with { TextBackground = on });
        }
    }

    /// <summary>Tests: selects exactly this Part (as a World panel click would).</summary>
    internal void SelectForTests(Part part)
    {
        _selection?.SelectMany([part]);
        SyncPartRendererSelection();
    }

    // ToolBench ▸ Reflection Probe: every selected Part becomes a probe area (or, when all are, none is).
    internal void ToggleReflectionProbe()
    {
        var selected = SelectedPartsArray();
        if (selected.Length == 0)
        {
            _toast.Show("Select the object whose box is the probe's area (an invisible box around a room or a car).");
            return;
        }

        var on = !selected.All(part => part.ReflectionProbe is not null);
        ChangeSprite(on ? "Add Reflection Probe" : "Remove Reflection Probe", selected,
            part => part.ReflectionProbe = on ? part.ReflectionProbe ?? new PartReflectionProbe() : null);
        _toast.Show(on
            ? (UsingUniversal ? "Reflection probe: shiny surfaces inside its box reflect the scene around them" : "Reflection probes need the Universal renderer")
            : "Reflection probe removed");
    }

    /// <summary>The text prompt's answer: the selected sprites show it (empty: their image again).</summary>
    internal void ApplySpriteText(string text)
    {
        var selected = SelectedPartsArray().Where(part => part.Sprite is not null).ToArray();
        if (selected.Length > 0)
        {
            ChangeSprite("Sprite Text", selected, part => part.Sprite = part.Sprite! with { Text = text.Length == 0 ? null : text.Replace("\\n", "\n") });
        }
    }

    private void ApplySpriteSlider(string key, float x, UiBox panel)
    {
        if (key == "decalsize")
        {
            _decalSize = SpritePanel.DecalSizeFrom(SpritePanel.FractionAt(SpritePanel.DecalSizeTrack(panel), x));
            return;
        }

        foreach (var part in _spriteDragParts ?? [])
        {
            if (part.Sprite is not { } sprite)
            {
                continue;
            }

            part.Sprite = (key == "fps"
                ? sprite with { Fps = MathF.Round(SpritePanel.FractionAt(SpritePanel.FpsTrack(panel), x) * 30f) }
                : sprite with { Opacity = MathF.Round(SpritePanel.FractionAt(SpritePanel.OpacityTrack(panel), x) * 100f) / 100f }).Sanitized();
        }
    }

    // A click in the 3D view while placing: the nearest surface under the mouse (any visible object, its real triangles)
    // gets a decal there; one undo step. True when the click was used.
    private bool TryPlaceDecal(Ray ray)
    {
        if (_workspace is null)
        {
            return false;
        }

        Part? best = null;
        var nearest = float.MaxValue;
        Vector3 point = default, normal = default;
        foreach (var part in _workspace.Parts)
        {
            if (!part.Visible || part.Sprite is not null)
            {
                continue;
            }

            if (Wisko.Engine.Graphics.Decals.TryRaycast(part, ray.Origin, ray.Direction, 5000f, out var distance, out var hit, out var surfaceNormal)
                && distance < nearest)
            {
                nearest = distance;
                best = part;
                point = hit;
                normal = surfaceNormal;
            }
        }

        if (best is null)
        {
            _spriteStatus = "No surface under the mouse";
            return true;
        }

        var target = best;
        var size = _decalSize;
        var texture = _decalTexture;
        ChangeSprite("Place Decal", [target], part =>
            Wisko.Engine.Graphics.Decals.Add(part, point, normal, size, size, MathF.Max(0.2f, size * 0.5f), 0f, texture, new Vector3(1f, 1f, 1f), 1f));
        Console.WriteLine($"[Decal] Placed on {target.Name} ({target.Decals?.Count ?? 0})");
        return true;
    }

    private void ChangeSprite(string label, Part[] parts, Action<Part> apply)
    {
        if (_playMode.IsPlaying)
        {
            _toast.Show(SpritePlayMessage);
            return;
        }

        var before = parts.Select(PartSnapshot.FromPart).ToArray();
        foreach (var part in parts)
        {
            apply(part);
            part.Sprite = part.Sprite?.Sanitized();
        }

        RecordSpriteChange(label, parts, before);
    }

    private void RecordSpriteChange(string label, Part[] parts, PartSnapshot[] before)
    {
        var after = parts.Select(PartSnapshot.FromPart).ToArray();
        if (before.Zip(after).All(pair => Equals(pair.First.Sprite, pair.Second.Sprite)
            && (pair.First.Decals ?? []).SequenceEqual(pair.Second.Decals ?? []) && Equals(pair.First.ReflectionProbe, pair.Second.ReflectionProbe)))
        {
            return;
        }

        _editorHistory.Push(EditorCommand.GraphicsChange(label, parts, before, after));
        _spriteStatus = label;
        Console.WriteLine($"[Sprite] {label}: {(parts.Length == 1 ? parts[0].Name : $"{parts.Length} parts")}");
    }

    private void RenderSpritePanel(float dpiScale)
    {
        if (!SpritePanelVisible)
        {
            return;
        }

        var selected = _selection?.SelectedParts ?? [];
        var sprite = selected.Count > 0 ? selected[0].Sprite : null;
        var view = new SpritePanelView(
            selected.Count switch { 0 => "Select an object to show it as a sprite", 1 => selected[0].Name, _ => $"{selected.Count} objects" },
            selected.Count > 0,
            selected.Count > 0 && selected.All(part => part.Sprite is not null),
            sprite?.Texture ?? string.Empty,
            sprite?.Text ?? string.Empty,
            (sprite?.Facing ?? SpriteFacing.Billboard).ToString(),
            sprite?.Columns ?? 1,
            sprite?.Rows ?? 1,
            sprite?.Fps ?? 0f,
            sprite?.Opacity ?? 1f,
            StateOf(selected, part => part.Sprite?.Additive == true),
            StateOf(selected, part => part.Sprite?.Lit == true),
            StateOf(selected, part => part.Sprite?.TextBackground == true),
            !_playMode.IsPlaying,
            _spriteStatus.Length > 0 ? _spriteStatus : (UsingUniversal ? string.Empty : "Sprites and decals are drawn by the Universal renderer"),
            _decalTexture ?? string.Empty,
            _decalSize,
            _decalPlacing,
            selected.Sum(part => part.Decals?.Count ?? 0));
        _spritePanel.Render(SpritePanelRect, view, _lastMouseX, _lastMouseY, _width, _height, dpiScale);
    }
}
