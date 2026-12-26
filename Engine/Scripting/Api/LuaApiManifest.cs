namespace Wisko.Engine.Scripting.Api;

/// <summary>
/// The approved Lua API: every class, enum and struct the binder may expose. Nothing else is reachable from Lua, however
/// public it is in C#; adding a module means adding it here (and a test then requires its documentation, definitions and
/// coverage entry to be regenerated). See WISKO-LUA-BINDING-ARCHITECTURE.md.
/// </summary>
public static class LuaApiManifest
{
    /// <summary>Modules, types and extensions.</summary>
    public static IReadOnlyList<Type> Tables { get; } =
    [
        typeof(Modules.LuaValueTypesDeclarations.Vector2Declaration),
        typeof(Modules.LuaValueTypesDeclarations.Vector4Declaration),
        typeof(Modules.LuaValueTypesDeclarations.QuaternionDeclaration),
        typeof(Modules.LuaValueTypesDeclarations.Matrix4Declaration),
        typeof(Modules.LuaValueTypesDeclarations.ColorDeclaration),
        typeof(Modules.LuaValueTypesDeclarations.Dim2Declaration),
        typeof(Modules.LuaValueTypesDeclarations.EasingDeclaration),
        typeof(Modules.LuaValueTypesDeclarations.MathAdditionsDeclaration),
        typeof(Modules.InputModule),
        typeof(Modules.UiModule),
        typeof(Modules.GuiElementEvents),
        typeof(Modules.TweenModule),
        typeof(Modules.GuiTween),
        typeof(Gui.GuiElement),
        typeof(Gui.GuiText),
        typeof(Gui.GuiButton),
        typeof(Gui.GuiImage),
        typeof(Gui.GuiTextBox),
        typeof(Gui.GuiScrollFrame),
        typeof(Gui.GuiToggle),
        typeof(Gui.GuiSlider),
        typeof(Gui.GuiProgressBar),
        typeof(Gui.GuiDropdown),
    ];

    /// <summary>Enums passed as strings.</summary>
    public static IReadOnlyList<Type> Enums { get; } =
    [
        typeof(Modules.GamepadButton),
        typeof(Modules.GamepadAxis),
        typeof(Modules.GamepadStick),
        typeof(Gui.GuiLayoutMode),
        typeof(Gui.GuiLayoutAlign),
        typeof(Gui.GuiLayoutJustify),
        typeof(Gui.GuiAutoSize),
        typeof(Gui.GuiScaleMode),
        typeof(Gui.GuiToggleStyle),
        typeof(Gui.GuiOrientation),
        typeof(Gui.GuiScrollDirection),
        typeof(Gui.GuiFontWeight),
    ];

    /// <summary>Plain data passed as tables.</summary>
    public static IReadOnlyList<Type> Structs { get; } =
    [
        typeof(Modules.TweenInfo),
    ];
}
