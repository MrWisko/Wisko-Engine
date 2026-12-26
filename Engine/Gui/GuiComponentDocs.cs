using System.Globalization;
using System.Text;
using Wisko.Engine.Scripting;

namespace Wisko.Engine.Gui;

/// <summary>
/// WISKO-GUI-COMPONENT-REFERENCE.md, generated from the GUI itself: every element type with its properties (from
/// <see cref="GuiPropertyRegistry"/>, with each type's real default), the members every element has (from the script
/// catalog) and the events. A check fails when the checked-in file differs, so it cannot fall behind the engine.
/// </summary>
public static class GuiComponentDocs
{
    private static readonly Dictionary<GuiElementType, string> Descriptions = new()
    {
        [GuiElementType.Frame] = "A rectangle: panels, backgrounds, bars, containers. Arranges its children with Layout (lists, grids) and can be Modal.",
        [GuiElementType.Text] = "A label: one line, or wrapped, sized to fit with AutoSize.",
        [GuiElementType.Button] = "A clickable label with hover, press and disabled colours; OnClick runs when it is clicked.",
        [GuiElementType.Image] = "A picture from the project's Assets (PNG or JPEG) or a camera feed, fitted with ScaleMode.",
        [GuiElementType.TextBox] = "A one-line text field: typing (keyboard layout, accents), placeholder, maximum length, paste; OnSubmit and OnTextChanged.",
        [GuiElementType.ScrollFrame] = "A clipped area whose content scrolls with the wheel or the scroll bar; AutomaticCanvasSize grows it with its children.",
        [GuiElementType.Toggle] = "A checkbox, switch or radio button with a label; radios with the same Group are exclusive.",
        [GuiElementType.Slider] = "A number chosen by dragging a knob, clicking the track or the arrow keys while selected.",
        [GuiElementType.ProgressBar] = "A bar filled from MinValue to Value (health, loading, experience), optionally with its percentage.",
        [GuiElementType.Dropdown] = "A button showing the chosen option; clicking opens the list of Options above everything else.",
    };

    public static string Markdown()
    {
        var text = new StringBuilder();
        text.Append("# Wisko GUI component reference\n\n");
        text.Append("Generated from the engine (`Engine/Gui/GuiComponentDocs.cs`, `Wisko.Tests --generate-lua-api-docs docs`); a check fails ");
        text.Append("when it is out of date. Scripts create elements with `UI.Create(type, options)` and change any property below ");
        text.Append("afterwards; the editor's Properties panel shows the same properties. Values: colours are `#RRGGBB`/`#RRGGBBAA` or ");
        text.Append("`Color.new(r, g, b, a)`; vectors are `Vector2.new(x, y)`; dimensions are `Dim2.new(xScale, xOffset, yScale, yOffset)` ");
        text.Append("or `{ xScale, xOffset, yScale, yOffset }`. See the [Lua API reference](WISKO-LUA-API-REFERENCE.md) for the functions.\n\n");
        text.Append("## Contents\n\n");
        foreach (var type in Enum.GetValues<GuiElementType>())
        {
            text.Append("- [").Append(type).Append("](#").Append(type.ToString().ToLowerInvariant()).Append(")\n");
        }

        text.Append("- [Every element](#every-element)\n- [Events](#events)\n");

        foreach (var type in Enum.GetValues<GuiElementType>())
        {
            var properties = GuiPropertyRegistry.For(type);
            text.Append("\n## ").Append(type).Append("\n\n").Append(Descriptions[type]).Append("\n\n");
            text.Append(properties.Count.ToString(CultureInfo.InvariantCulture)).Append(" properties besides the ones [every element](#every-element) has.\n\n");
            foreach (var category in properties.Select(p => p.Category).Distinct().OrderBy(c => c, StringComparer.Ordinal))
            {
                text.Append("### ").Append(type).Append(": ").Append(category).Append("\n\n| Property | Type | Default | Notes |\n|---|---|---|---|\n");
                foreach (var property in properties.Where(p => p.Category == category).OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    var notes = new List<string> { property.Summary };
                    if (property.ReadOnly)
                    {
                        notes.Add("Read-only.");
                    }

                    if (property.Tweenable)
                    {
                        notes.Add("Tweenable.");
                    }

                    if (Range(property) is { } range)
                    {
                        notes.Add(range);
                    }

                    text.Append("| `").Append(property.Name).Append("` | ").Append(TypeName(property.ValueType)).Append(" | ")
                        .Append(Cell(GuiPropertyRegistry.Format(GuiPropertyRegistry.DefaultOf(type, property)))).Append(" | ")
                        .Append(Cell(string.Join(" ", notes.Where(n => n.Length > 0)))).Append(" |\n");
                }

                text.Append('\n');
            }
        }

        var members = ScriptApiCatalog.GetMembers("GuiElement");
        text.Append("## Every element\n\nThe members every element has (some name the types they apply to).\n\n| Member | Notes |\n|---|---|\n");
        foreach (var member in members.Where(m => !m.Name.StartsWith("On", StringComparison.Ordinal)).OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            text.Append("| `").Append(Cell(member.Signature)).Append("` | ").Append(Cell(member.Summary)).Append(" |\n");
        }

        text.Append("\n## Events\n\nEach returns a Connection (`:Disconnect()`); at most 256 connections per element and event.\n\n| Event | Notes |\n|---|---|\n");
        foreach (var member in members.Where(m => m.Name.StartsWith("On", StringComparison.Ordinal)).OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            text.Append("| `").Append(Cell(member.Signature)).Append("` | ").Append(Cell(member.Summary)).Append(" |\n");
        }

        return text.ToString();
    }

    private static string? Range(GuiPropertyInfo property)
    {
        var hasMin = !double.IsNaN(property.Min) && !double.IsNegativeInfinity(property.Min) && property.Min != double.MinValue;
        var hasMax = !double.IsNaN(property.Max) && !double.IsPositiveInfinity(property.Max) && property.Max != double.MaxValue;
        static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
        return (hasMin, hasMax) switch
        {
            (true, true) => $"From {N(property.Min)} to {N(property.Max)}.",
            (true, false) => $"At least {N(property.Min)}.",
            (false, true) => $"At most {N(property.Max)}.",
            _ => null
        };
    }

    private static string TypeName(Type type)
    {
        if (type == typeof(GuiRgba) || type == typeof(GuiColor))
        {
            return "Color";
        }

        if (type == typeof(GuiVector2))
        {
            return "Vector2";
        }

        if (type == typeof(GuiDim2))
        {
            return "Dim2";
        }

        if (type == typeof(string[]) || type == typeof(IReadOnlyList<string>))
        {
            return "string[]";
        }

        if (type.IsEnum)
        {
            return string.Join(" \\| ", Enum.GetNames(type));
        }

        return type == typeof(bool) ? "boolean" : type == typeof(string) ? "string" : type == typeof(int) ? "integer" : "number";
    }

    private static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
