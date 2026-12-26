namespace Wisko.Engine.Gui;

/// <summary>Element types and their classes: one place for loading, scripts (UI.Create), the editor palette and the API.</summary>
public static class GuiElementFactory
{
    /// <summary>A new element of the type with its defaults.</summary>
    public static GuiElement Create(GuiElementType type) => type switch
    {
        GuiElementType.Frame => new GuiFrame(),
        GuiElementType.Text => new GuiText(),
        GuiElementType.Button => new GuiButton(),
        GuiElementType.Image => new GuiImage(),
        GuiElementType.TextBox => new GuiTextBox(),
        GuiElementType.ScrollFrame => new GuiScrollFrame(),
        GuiElementType.Toggle => new GuiToggle(),
        GuiElementType.Slider => new GuiSlider(),
        GuiElementType.ProgressBar => new GuiProgressBar(),
        GuiElementType.Dropdown => new GuiDropdown(),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "not an element type")
    };

    /// <summary>The class of an element type.</summary>
    public static Type ClrTypeOf(GuiElementType type) => type switch
    {
        GuiElementType.Frame => typeof(GuiFrame),
        GuiElementType.Text => typeof(GuiText),
        GuiElementType.Button => typeof(GuiButton),
        GuiElementType.Image => typeof(GuiImage),
        GuiElementType.TextBox => typeof(GuiTextBox),
        GuiElementType.ScrollFrame => typeof(GuiScrollFrame),
        GuiElementType.Toggle => typeof(GuiToggle),
        GuiElementType.Slider => typeof(GuiSlider),
        GuiElementType.ProgressBar => typeof(GuiProgressBar),
        GuiElementType.Dropdown => typeof(GuiDropdown),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "not an element type")
    };

    /// <summary>A type by its exact name ("Frame", "Slider"...); false for anything else.</summary>
    public static bool TryParse(string? name, out GuiElementType type) =>
        Enum.TryParse(name, ignoreCase: false, out type) && Enum.IsDefined(type) && type.ToString() == name;

    /// <summary>Every type's name, in order: "Frame", "Text", ...</summary>
    public static IReadOnlyList<string> Names { get; } = Enum.GetNames<GuiElementType>();
}
