using System.Globalization;
using Wisko.Engine.Math;
using Wisko.Engine.Text;

namespace Wisko.Engine.UI;

/// <summary>What the Sprite panel shows.</summary>
internal readonly record struct SpritePanelView(
    string Selection,
    bool HasSelection,
    bool IsSprite,
    string Texture,
    string Text,
    string Facing,
    int Columns,
    int Rows,
    float Fps,
    float Opacity,
    ToggleState Additive,
    ToggleState Lit,
    ToggleState TextBackground,
    bool Editable,
    string Status,
    string DecalTexture = "",
    float DecalSize = 1f,
    bool Placing = false,
    int DecalCount = 0);

/// <summary>
/// The Sprite panel (ToolBench ▸ Sprite): shows the selected objects as 2D pictures or text in the world (Sprite2D,
/// Billboard2D, AnimatedSprite2D, Text2D): image, text, facing, atlas, animation speed, opacity, blending, lighting.
/// </summary>
internal sealed class SpritePanel : IDisposable
{
    public const float Width = WorldExplorerRenderer.SidebarWidth;

    private const float TitleHeight = 34f;
    private const float SidePadding = 10f;
    private const float RowHeight = 26f;
    private const float TextScale = 1.85f;
    private const float SmallTextScale = 1.6f;
    private const float CloseSize = 18f;
    private const float SelectionY = TitleHeight + 10f;
    private const float MakeRowY = SelectionY + 22f;
    private const float ImageRowY = MakeRowY + RowHeight + 8f;
    private const float TextRowY = ImageRowY + RowHeight;
    private const float FacingRowY = TextRowY + RowHeight;
    private const float ColumnsRowY = FacingRowY + RowHeight;
    private const float RowsRowY = ColumnsRowY + RowHeight;
    private const float FpsRowY = RowsRowY + RowHeight;
    private const float OpacityRowY = FpsRowY + RowHeight;
    private const float AdditiveRowY = OpacityRowY + RowHeight;
    private const float LitRowY = AdditiveRowY + RowHeight;
    private const float BackgroundRowY = LitRowY + RowHeight;
    private const float DecalHeaderY = BackgroundRowY + RowHeight + 12f;
    private const float DecalImageRowY = DecalHeaderY + 20f;
    private const float DecalSizeRowY = DecalImageRowY + RowHeight;
    private const float PlaceRowY = DecalSizeRowY + RowHeight;
    private const float ClearRowY = PlaceRowY + RowHeight + 4f;
    private const float StatusY = ClearRowY + RowHeight + 8f;

    /// <summary>Decal sizes the slider spans, in studs (logarithmic).</summary>
    public const float MinDecalSize = 0.1f;
    public const float MaxDecalSize = 20f;
    private const float LabelWidth = 78f;
    private const float CheckboxSize = 16f;

    private static readonly Vector3 Fill = new(0.12f, 0.13f, 0.15f);
    private static readonly Vector3 Separator = new(0.22f, 0.24f, 0.28f);
    private static readonly Vector3 TitleText = new(0.92f, 0.94f, 0.98f);
    private static readonly Vector3 Text = new(0.82f, 0.84f, 0.88f);
    private static readonly Vector3 Muted = new(0.58f, 0.62f, 0.68f);
    private static readonly Vector3 Hover = new(0.18f, 0.19f, 0.22f);
    private static readonly Vector3 ButtonFill = new(0.20f, 0.21f, 0.25f);
    private static readonly Vector3 ButtonBorder = new(0.26f, 0.28f, 0.32f);
    private static readonly Vector3 Accent = new(0.20f, 0.42f, 0.78f);
    private static readonly Vector3 AccentBorder = new(0.55f, 0.75f, 1.0f);
    private static readonly Vector3 Track = new(0.26f, 0.28f, 0.32f);

    private IUiRenderer _ui = null!;

    public void Initialize(IUiBackend ui) => _ui = ui.CreateRenderer();

    public static UiBox CloseButton(UiBox panel) =>
        new(panel.X + panel.Width - SidePadding - CloseSize, panel.Y + (TitleHeight - CloseSize) * 0.5f, CloseSize, CloseSize);

    public static UiBox MakeButton(UiBox panel) => Half(panel, MakeRowY, 0);

    public static UiBox RemoveButton(UiBox panel) => Half(panel, MakeRowY, 1);

    public static UiBox ImageButton(UiBox panel) => Field(panel, ImageRowY);

    public static UiBox TextButton(UiBox panel) => Field(panel, TextRowY);

    public static UiBox FacingChoice(UiBox panel) => Field(panel, FacingRowY);

    public static UiBox ColumnsChoice(UiBox panel) => Field(panel, ColumnsRowY);

    public static UiBox RowsChoice(UiBox panel) => Field(panel, RowsRowY);

    public static UiBox FpsTrack(UiBox panel) => Field(panel, FpsRowY) with { Width = Field(panel, FpsRowY).Width - 46f };

    public static UiBox OpacityTrack(UiBox panel) => Field(panel, OpacityRowY) with { Width = Field(panel, OpacityRowY).Width - 46f };

    public static UiBox AdditiveRow(UiBox panel) => Row(panel, AdditiveRowY);

    public static UiBox LitRow(UiBox panel) => Row(panel, LitRowY);

    public static UiBox BackgroundRow(UiBox panel) => Row(panel, BackgroundRowY);

    public static UiBox DecalImageButton(UiBox panel) => Field(panel, DecalImageRowY);

    public static UiBox DecalSizeTrack(UiBox panel) => Field(panel, DecalSizeRowY) with { Width = Field(panel, DecalSizeRowY).Width - 46f };

    public static UiBox PlaceRow(UiBox panel) => Row(panel, PlaceRowY);

    public static UiBox ClearDecalsButton(UiBox panel) => Half(panel, ClearRowY, 0);

    public static float DecalSizeFrom(float fraction) => MathF.Round(MinDecalSize * MathF.Pow(MaxDecalSize / MinDecalSize, fraction) * 100f) / 100f;

    public static float DecalSizeFraction(float size) =>
        global::System.Math.Clamp(MathF.Log(MathF.Max(size, MinDecalSize) / MinDecalSize) / MathF.Log(MaxDecalSize / MinDecalSize), 0f, 1f);

    public static float FractionAt(UiBox track, float x) => global::System.Math.Clamp((x - track.X) / MathF.Max(track.Width, 1f), 0f, 1f);

    private static UiBox Row(UiBox panel, float y) => new(panel.X + SidePadding * 0.5f, panel.Y + y, panel.Width - SidePadding, RowHeight);

    private static UiBox Field(UiBox panel, float y)
    {
        var row = Row(panel, y);
        return new UiBox(row.X + LabelWidth, row.Y + 2f, row.Width - LabelWidth - SidePadding * 0.5f, row.Height - 4f);
    }

    private static UiBox Half(UiBox panel, float y, int index)
    {
        var width = (panel.Width - SidePadding * 2f - 6f) / 2f;
        return new UiBox(panel.X + SidePadding + index * (width + 6f), panel.Y + y + 2f, width, RowHeight - 4f);
    }

    public void Render(UiBox panel, SpritePanelView view, float mouseX, float mouseY, int screenWidth, int screenHeight, float dpiScale)
    {
        _ui.BeginBatch(dpiScale);
        _ui.SetClip(new UiClip(panel.X, panel.Y, panel.Width, panel.Height));
        _ui.DrawRect(panel.X, panel.Y, panel.Width, panel.Height, Fill);
        _ui.DrawRect(panel.X + panel.Width - 1f, panel.Y, 1f, panel.Height, Separator);
        _ui.DrawString(panel.X + SidePadding, panel.Y + 10f, "Sprite", TitleText, TextScale, FontWeight.SemiBold);
        var close = CloseButton(panel);
        UiIcons.DrawCross(_ui, close.X + close.Width * 0.5f, close.Y + close.Height * 0.5f, 8f, close.Contains(mouseX, mouseY) ? TitleText : Text);
        _ui.DrawRect(panel.X + SidePadding, panel.Y + TitleHeight, panel.Width - SidePadding * 2f, 1f, Separator);
        _ui.DrawString(panel.X + SidePadding, panel.Y + SelectionY, Shorten(view.Selection, panel.Width - SidePadding * 2f), view.HasSelection ? Text : Muted, SmallTextScale);
        if (view.HasSelection)
        {
            DrawButton(MakeButton(panel), view.IsSprite ? "Is a sprite" : "Make sprite", view.Editable && !view.IsSprite, mouseX, mouseY);
            DrawButton(RemoveButton(panel), "Show shape", view.Editable && view.IsSprite, mouseX, mouseY);
            if (view.IsSprite)
            {
                DrawField(panel, ImageRowY, "Image", ImageButton(panel), view.Texture.Length == 0 ? "None (colour)" : Path.GetFileNameWithoutExtension(view.Texture), view, mouseX, mouseY);
                DrawField(panel, TextRowY, "Text", TextButton(panel), view.Text.Length == 0 ? "None" : view.Text.Replace('\n', ' '), view, mouseX, mouseY);
                DrawField(panel, FacingRowY, "Facing", FacingChoice(panel), $"<  {view.Facing}  >", view, mouseX, mouseY);
                DrawField(panel, ColumnsRowY, "Columns", ColumnsChoice(panel), $"<  {view.Columns}  >", view, mouseX, mouseY);
                DrawField(panel, RowsRowY, "Rows", RowsChoice(panel), $"<  {view.Rows}  >", view, mouseX, mouseY);
                DrawSlider(panel, FpsRowY, "Frames/s", FpsTrack(panel), view.Fps / 30f, view.Fps.ToString("0", CultureInfo.InvariantCulture), view.Editable);
                DrawSlider(panel, OpacityRowY, "Opacity", OpacityTrack(panel), view.Opacity, view.Opacity.ToString("0.00", CultureInfo.InvariantCulture), view.Editable);
                DrawCheck(AdditiveRow(panel), "Additive (glow)", view.Additive, view.Editable, mouseX, mouseY);
                DrawCheck(LitRow(panel), "Lit by the scene", view.Lit, view.Editable, mouseX, mouseY);
                DrawCheck(BackgroundRow(panel), "Text background", view.TextBackground, view.Editable, mouseX, mouseY);
            }
        }

        // Decals: on any selected object's surface, placed by clicking in the 3D view.
        _ui.DrawRect(panel.X + SidePadding, panel.Y + DecalHeaderY - 6f, panel.Width - SidePadding * 2f, 1f, Separator);
        _ui.DrawString(panel.X + SidePadding, panel.Y + DecalHeaderY, "Decals", TitleText, SmallTextScale, FontWeight.SemiBold);
        DrawField(panel, DecalImageRowY, "Image", DecalImageButton(panel), view.DecalTexture.Length == 0 ? "None (patch)" : Path.GetFileNameWithoutExtension(view.DecalTexture),
            view, mouseX, mouseY);
        DrawSlider(panel, DecalSizeRowY, "Size", DecalSizeTrack(panel), DecalSizeFraction(view.DecalSize), view.DecalSize.ToString("0.00", CultureInfo.InvariantCulture), view.Editable);
        DrawCheck(PlaceRow(panel), "Place: click surfaces", view.Placing ? ToggleState.On : ToggleState.Off, view.Editable, mouseX, mouseY);
        DrawButton(ClearDecalsButton(panel), view.DecalCount > 0 ? $"Clear ({view.DecalCount})" : "Clear", view.Editable && view.DecalCount > 0, mouseX, mouseY);

        if (view.Status.Length > 0)
        {
            _ui.DrawString(panel.X + SidePadding, panel.Y + StatusY, Shorten(view.Status, panel.Width - SidePadding * 2f), Muted, SmallTextScale * 0.9f);
        }

        _ui.SetClip(null);
        _ui.Flush(screenWidth, screenHeight);
    }

    private void DrawField(UiBox panel, float y, string label, UiBox field, string value, SpritePanelView view, float mouseX, float mouseY)
    {
        DrawLeft(Row(panel, y), label, view.Editable ? Text : Muted);
        _ui.DrawRect(field.X, field.Y, field.Width, field.Height, view.Editable && field.Contains(mouseX, mouseY) ? Hover : ButtonFill);
        _ui.DrawBorderRect(field.X, field.Y, field.Width, field.Height, ButtonBorder, 1f);
        DrawCentered(field, Shorten(value, field.Width - 8f), view.Editable ? Text : Muted);
    }

    private void DrawSlider(UiBox panel, float y, string label, UiBox track, float fraction, string value, bool editable)
    {
        DrawLeft(Row(panel, y), label, editable ? Text : Muted);
        fraction = global::System.Math.Clamp(fraction, 0f, 1f);
        var mid = track.Y + track.Height * 0.5f;
        _ui.DrawRect(track.X, mid - 2f, track.Width, 4f, Track);
        _ui.DrawRect(track.X, mid - 2f, track.Width * fraction, 4f, editable ? Accent : Muted);
        _ui.DrawRect(track.X + track.Width * fraction - 3f, mid - 6f, 6f, 12f, editable ? TitleText : Muted);
        var lineHeight = _ui.MeasureLineHeight(SmallTextScale);
        _ui.DrawString(track.X + track.Width + 8f, track.Y + (track.Height - lineHeight) * 0.5f, value, editable ? Text : Muted, SmallTextScale);
    }

    private void DrawCheck(UiBox row, string label, ToggleState state, bool editable, float mouseX, float mouseY)
    {
        if (editable && row.Contains(mouseX, mouseY))
        {
            _ui.DrawRect(row.X, row.Y, row.Width, row.Height, Hover);
        }

        DrawLeft(row, label, editable ? Text : Muted);
        var box = new UiBox(row.X + row.Width - SidePadding * 0.5f - CheckboxSize, row.Y + (row.Height - CheckboxSize) * 0.5f, CheckboxSize, CheckboxSize);
        if (state == ToggleState.On)
        {
            _ui.DrawRect(box.X, box.Y, box.Width, box.Height, Accent);
            _ui.DrawBorderRect(box.X, box.Y, box.Width, box.Height, AccentBorder, 1f);
            UiIcons.DrawCheck(_ui, box.X + box.Width * 0.5f, box.Y + box.Height * 0.5f, 10f, TitleText);
        }
        else
        {
            _ui.DrawBorderRect(box.X, box.Y, box.Width, box.Height, ButtonBorder, 1.5f);
            if (state == ToggleState.Mixed)
            {
                _ui.DrawRect(box.X + 4f, box.Y + box.Height * 0.5f - 1f, box.Width - 8f, 2f, Text);
            }
        }
    }

    private void DrawButton(UiBox box, string label, bool enabled, float mouseX, float mouseY)
    {
        _ui.DrawRect(box.X, box.Y, box.Width, box.Height, enabled && box.Contains(mouseX, mouseY) ? Hover : ButtonFill);
        _ui.DrawBorderRect(box.X, box.Y, box.Width, box.Height, ButtonBorder, 1f);
        DrawCentered(box, label, enabled ? Text : Muted);
    }

    private void DrawLeft(UiBox row, string text, Vector3 color)
    {
        var lineHeight = _ui.MeasureLineHeight(SmallTextScale);
        _ui.DrawString(row.X + SidePadding * 0.5f, row.Y + (row.Height - lineHeight) * 0.5f, text, color, SmallTextScale);
    }

    private void DrawCentered(UiBox box, string text, Vector3 color)
    {
        var width = _ui.MeasureWidth(text, SmallTextScale);
        var lineHeight = _ui.MeasureLineHeight(SmallTextScale);
        _ui.DrawString(box.X + (box.Width - width) * 0.5f, box.Y + (box.Height - lineHeight) * 0.5f, text, color, SmallTextScale);
    }

    private string Shorten(string text, float width)
    {
        if (_ui.MeasureWidth(text, SmallTextScale) <= width)
        {
            return text;
        }

        for (var n = text.Length - 1; n > 0; n--)
        {
            var candidate = text[..n] + "…";
            if (_ui.MeasureWidth(candidate, SmallTextScale) <= width)
            {
                return candidate;
            }
        }

        return "…";
    }

    public void Dispose() => _ui?.Dispose();
}
