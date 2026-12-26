using System.Globalization;
using Wisko.Engine.Math;
using Wisko.Engine.Text;

namespace Wisko.Engine.UI;

/// <summary>What the Audio panel shows.</summary>
internal readonly record struct AudioPanelView(
    IReadOnlyList<string> Sounds,
    int ChosenSound,
    int Scroll,
    bool Previewing,
    string Selection,
    bool HasSelection,
    string? PartClip,
    float Volume,
    float Pitch,
    float MaxDistance,
    ToggleState Loop,
    ToggleState PlayOnStart,
    ToggleState Spatial,
    string Bus,
    bool Editable,
    string Status);

/// <summary>
/// The Audio panel (ToolBench ▸ Audio): the project's sounds (preview, import), and the selected objects' sound
/// (assign the chosen sound, remove it; volume, pitch, range, loop, play on start, 3D, bus). Fixed rows (hit-testing
/// never depends on font metrics).
/// </summary>
internal sealed class AudioPanel : IDisposable
{
    public const float Width = WorldExplorerRenderer.SidebarWidth;
    public const int VisibleSounds = 7;

    private const float TitleHeight = 34f;
    private const float SidePadding = 10f;
    private const float RowHeight = 24f;
    private const float TextScale = 1.85f;
    private const float SmallTextScale = 1.6f;
    private const float CloseSize = 18f;
    private const float SoundsHeaderY = TitleHeight + 10f;
    private const float ListY = SoundsHeaderY + 20f;
    private const float ListButtonsY = ListY + VisibleSounds * RowHeight + 6f;
    private const float ObjectHeaderY = ListButtonsY + RowHeight + 14f;
    private const float SelectionY = ObjectHeaderY + 20f;
    private const float ClipRowY = SelectionY + 20f;
    private const float VolumeRowY = ClipRowY + RowHeight + 4f;
    private const float PitchRowY = VolumeRowY + RowHeight;
    private const float RangeRowY = PitchRowY + RowHeight;
    private const float LoopRowY = RangeRowY + RowHeight;
    private const float PlayOnStartRowY = LoopRowY + RowHeight;
    private const float SpatialRowY = PlayOnStartRowY + RowHeight;
    private const float BusRowY = SpatialRowY + RowHeight;
    private const float StatusY = BusRowY + RowHeight + 8f;
    private const float LabelWidth = 78f;
    private const float FieldWidth = 52f;
    private const float CheckboxSize = 16f;

    private static readonly Vector3 Fill = new(0.12f, 0.13f, 0.15f);
    private static readonly Vector3 Separator = new(0.22f, 0.24f, 0.28f);
    private static readonly Vector3 TitleText = new(0.92f, 0.94f, 0.98f);
    private static readonly Vector3 Text = new(0.82f, 0.84f, 0.88f);
    private static readonly Vector3 SectionText = new(0.70f, 0.74f, 0.80f);
    private static readonly Vector3 Muted = new(0.58f, 0.62f, 0.68f);
    private static readonly Vector3 Hover = new(0.18f, 0.19f, 0.22f);
    private static readonly Vector3 Chosen = new(0.20f, 0.30f, 0.48f);
    private static readonly Vector3 ButtonFill = new(0.20f, 0.21f, 0.25f);
    private static readonly Vector3 ButtonBorder = new(0.26f, 0.28f, 0.32f);
    private static readonly Vector3 Accent = new(0.20f, 0.42f, 0.78f);
    private static readonly Vector3 AccentBorder = new(0.55f, 0.75f, 1.0f);
    private static readonly Vector3 Track = new(0.26f, 0.28f, 0.32f);

    private IUiRenderer _ui = null!;

    public void Initialize(IUiBackend ui) => _ui = ui.CreateRenderer();

    // ---- where things are (logical pixels) ----

    public static UiBox CloseButton(UiBox panel) =>
        new(panel.X + panel.Width - SidePadding - CloseSize, panel.Y + (TitleHeight - CloseSize) * 0.5f, CloseSize, CloseSize);

    public static UiBox SoundRow(UiBox panel, int visibleIndex) =>
        new(panel.X + SidePadding * 0.5f, panel.Y + ListY + visibleIndex * RowHeight, panel.Width - SidePadding, RowHeight);

    public static UiBox ListArea(UiBox panel) =>
        new(panel.X, panel.Y + ListY, panel.Width, VisibleSounds * RowHeight);

    /// <summary>The ▶ at a sound row's right: preview it.</summary>
    public static UiBox PreviewButton(UiBox panel, int visibleIndex)
    {
        var row = SoundRow(panel, visibleIndex);
        return new UiBox(row.X + row.Width - 26f, row.Y + 2f, 22f, row.Height - 4f);
    }

    public static UiBox ImportButton(UiBox panel) => Button(panel, ListButtonsY, 0);

    public static UiBox StopPreviewButton(UiBox panel) => Button(panel, ListButtonsY, 1);

    public static UiBox AssignButton(UiBox panel) => Button(panel, ClipRowY, 0, LabelWidth);

    public static UiBox RemoveButton(UiBox panel) => Button(panel, ClipRowY, 1, LabelWidth);

    public static UiBox VolumeTrack(UiBox panel) => SliderTrack(panel, VolumeRowY);

    public static UiBox PitchTrack(UiBox panel) => SliderTrack(panel, PitchRowY);

    public static UiBox RangeTrack(UiBox panel) => SliderTrack(panel, RangeRowY);

    public static UiBox LoopRow(UiBox panel) => Row(panel, LoopRowY);

    public static UiBox PlayOnStartRow(UiBox panel) => Row(panel, PlayOnStartRowY);

    public static UiBox SpatialRow(UiBox panel) => Row(panel, SpatialRowY);

    public static UiBox BusChoice(UiBox panel)
    {
        var row = Row(panel, BusRowY);
        return new UiBox(row.X + LabelWidth, row.Y + 2f, row.Width - LabelWidth - SidePadding * 0.5f, row.Height - 4f);
    }

    /// <summary>A slider value at x: the fraction along its track (0 to 1).</summary>
    public static float FractionAt(UiBox track, float x) => global::System.Math.Clamp((x - track.X) / MathF.Max(track.Width, 1f), 0f, 1f);

    // Volume 0..2 linear; Pitch 0.25..4 on a log scale (1 in the middle); Range 5..1000 studs on a log scale.
    public static float VolumeFrom(float f) => MathF.Round(f * 2f * 100f) / 100f;

    public static float VolumeFraction(float v) => global::System.Math.Clamp(v / 2f, 0f, 1f);

    public static float PitchFrom(float f) => MathF.Round(MathF.Pow(2f, f * 4f - 2f) * 100f) / 100f;

    public static float PitchFraction(float p) => global::System.Math.Clamp((MathF.Log2(MathF.Max(p, 0.01f)) + 2f) / 4f, 0f, 1f);

    public static float RangeFrom(float f) => MathF.Round(5f * MathF.Pow(200f, f));

    public static float RangeFraction(float r) => global::System.Math.Clamp(MathF.Log(MathF.Max(r, 5f) / 5f) / MathF.Log(200f), 0f, 1f);

    private static UiBox Row(UiBox panel, float y) => new(panel.X + SidePadding * 0.5f, panel.Y + y, panel.Width - SidePadding, RowHeight);

    private static UiBox Button(UiBox panel, float y, int index, float left = 0f)
    {
        var x0 = panel.X + SidePadding + left;
        var width = (panel.Width - SidePadding * 2f - left - 6f) / 2f;
        return new UiBox(x0 + index * (width + 6f), panel.Y + y + 2f, width, RowHeight - 4f);
    }

    private static UiBox SliderTrack(UiBox panel, float y)
    {
        var row = Row(panel, y);
        var x = row.X + LabelWidth;
        return new UiBox(x, row.Y, MathF.Max(20f, row.Width - LabelWidth - FieldWidth - 8f), row.Height);
    }

    // ---- drawing ----

    public void Render(UiBox panel, AudioPanelView view, float mouseX, float mouseY, int screenWidth, int screenHeight, float dpiScale)
    {
        _ui.BeginBatch(dpiScale);
        _ui.SetClip(new UiClip(panel.X, panel.Y, panel.Width, panel.Height));
        _ui.DrawRect(panel.X, panel.Y, panel.Width, panel.Height, Fill);
        _ui.DrawRect(panel.X + panel.Width - 1f, panel.Y, 1f, panel.Height, Separator);
        _ui.DrawString(panel.X + SidePadding, panel.Y + 10f, "Audio", TitleText, TextScale, FontWeight.SemiBold);
        var close = CloseButton(panel);
        UiIcons.DrawCross(_ui, close.X + close.Width * 0.5f, close.Y + close.Height * 0.5f, 8f, close.Contains(mouseX, mouseY) ? TitleText : Text);
        _ui.DrawRect(panel.X + SidePadding, panel.Y + TitleHeight, panel.Width - SidePadding * 2f, 1f, Separator);

        _ui.DrawString(panel.X + SidePadding, panel.Y + SoundsHeaderY, view.Sounds.Count == 0 ? "Project sounds: none yet" : $"Project sounds ({view.Sounds.Count})",
            SectionText, SmallTextScale, FontWeight.SemiBold);
        for (var i = 0; i < VisibleSounds; i++)
        {
            var index = view.Scroll + i;
            if (index >= view.Sounds.Count)
            {
                break;
            }

            var row = SoundRow(panel, i);
            if (index == view.ChosenSound)
            {
                _ui.DrawRect(row.X, row.Y, row.Width, row.Height, Chosen);
            }
            else if (row.Contains(mouseX, mouseY))
            {
                _ui.DrawRect(row.X, row.Y, row.Width, row.Height, Hover);
            }

            var name = Path.GetFileNameWithoutExtension(view.Sounds[index]);
            DrawLeft(row, Shorten(name, row.Width - 40f), Text);
            var play = PreviewButton(panel, i);
            _ui.DrawRect(play.X, play.Y, play.Width, play.Height, play.Contains(mouseX, mouseY) ? Accent : ButtonFill);
            UiIcons.DrawPlay(_ui, play.X + play.Width * 0.5f, play.Y + play.Height * 0.5f, 9f, TitleText);
        }

        DrawButton(ImportButton(panel), "Import…", view.Editable, mouseX, mouseY);
        DrawButton(StopPreviewButton(panel), "Stop preview", view.Previewing, mouseX, mouseY);

        _ui.DrawString(panel.X + SidePadding, panel.Y + ObjectHeaderY, "Selected object", SectionText, SmallTextScale, FontWeight.SemiBold);
        _ui.DrawString(panel.X + SidePadding, panel.Y + SelectionY, Shorten(view.Selection, panel.Width - SidePadding * 2f), view.HasSelection ? Text : Muted, SmallTextScale);
        if (view.HasSelection)
        {
            DrawLeft(Row(panel, ClipRowY), Shorten(view.PartClip is null ? "No sound" : Path.GetFileNameWithoutExtension(view.PartClip), LabelWidth - 6f), view.PartClip is null ? Muted : Text);
            DrawButton(AssignButton(panel), "Use chosen", view.Editable && view.ChosenSound >= 0, mouseX, mouseY);
            DrawButton(RemoveButton(panel), "Remove", view.Editable && view.PartClip is not null, mouseX, mouseY);
            if (view.PartClip is not null)
            {
                DrawSlider(panel, VolumeRowY, "Volume", VolumeFraction(view.Volume), view.Volume.ToString("0.00", CultureInfo.InvariantCulture), view.Editable);
                DrawSlider(panel, PitchRowY, "Pitch", PitchFraction(view.Pitch), view.Pitch.ToString("0.00", CultureInfo.InvariantCulture), view.Editable);
                DrawSlider(panel, RangeRowY, "Range", RangeFraction(view.MaxDistance), view.MaxDistance.ToString("0", CultureInfo.InvariantCulture), view.Editable);
                DrawCheck(LoopRow(panel), "Loop", view.Loop, view.Editable, mouseX, mouseY);
                DrawCheck(PlayOnStartRow(panel), "Play on Start", view.PlayOnStart, view.Editable, mouseX, mouseY);
                DrawCheck(SpatialRow(panel), "3D (heard from it)", view.Spatial, view.Editable, mouseX, mouseY);
                var bus = BusChoice(panel);
                DrawLeft(Row(panel, BusRowY), "Bus", view.Editable ? Text : Muted);
                _ui.DrawRect(bus.X, bus.Y, bus.Width, bus.Height, bus.Contains(mouseX, mouseY) && view.Editable ? Hover : ButtonFill);
                _ui.DrawBorderRect(bus.X, bus.Y, bus.Width, bus.Height, ButtonBorder, 1f);
                DrawCentered(bus, $"<  {view.Bus}  >", view.Editable ? Text : Muted);
            }
        }

        if (view.Status.Length > 0)
        {
            _ui.DrawString(panel.X + SidePadding, panel.Y + StatusY, Shorten(view.Status, panel.Width - SidePadding * 2f), Muted, SmallTextScale * 0.9f);
        }

        _ui.SetClip(null);
        _ui.Flush(screenWidth, screenHeight);
    }

    private void DrawSlider(UiBox panel, float y, string label, float fraction, string value, bool editable)
    {
        var row = Row(panel, y);
        DrawLeft(row, label, editable ? Text : Muted);
        var track = SliderTrack(panel, y);
        var mid = track.Y + track.Height * 0.5f;
        _ui.DrawRect(track.X, mid - 2f, track.Width, 4f, Track);
        _ui.DrawRect(track.X, mid - 2f, track.Width * fraction, 4f, editable ? Accent : Muted);
        var knob = track.X + track.Width * fraction;
        _ui.DrawRect(knob - 3f, mid - 6f, 6f, 12f, editable ? TitleText : Muted);
        var lineHeight = _ui.MeasureLineHeight(SmallTextScale);
        _ui.DrawString(track.X + track.Width + 8f, row.Y + (row.Height - lineHeight) * 0.5f, value, editable ? Text : Muted, SmallTextScale);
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
            _ui.DrawRect(box.X, box.Y, box.Width, box.Height, editable ? Accent : ButtonFill);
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
        DrawCentered(box, Shorten(label, box.Width - 6f), enabled ? Text : Muted);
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
