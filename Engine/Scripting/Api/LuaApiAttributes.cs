namespace Wisko.Engine.Scripting.Api;

// The attributes that put C# code into Wisko's Lua API. Nothing is reachable from Lua because
// it is public C#: a member is bound only when its class is listed in LuaApiManifest AND the member carries one of these
// attributes. The same attributes are the documentation: the API reference, the LuaLS definitions and the editor's
// completion are generated from them (LuaApiModel), and tests fail when a generated file or the live sandbox disagrees
// with the model. See docs/lua-gui-expansion-v1/WISKO-LUA-BINDING-ARCHITECTURE.md.

/// <summary>Where a module's members are implemented.</summary>
public enum LuaImplementation
{
    /// <summary>C#: the members are bound by the binder (the default).</summary>
    Host,

    /// <summary>
    /// Pure Lua in a trusted engine chunk (value types and math, where a call into the host would cost more than the work):
    /// the C# class only declares the members for the documentation; a test checks that the live sandbox has exactly them.
    /// </summary>
    Lua
}

/// <summary>A global table scripts see (e.g. <c>Vector2</c>, <c>Tween</c>). On a class: its [LuaFunction] methods and
/// [LuaProperty] properties are the table's members.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LuaModuleAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public string Summary { get; init; } = string.Empty;

    public LuaImplementation Implementation { get; init; } = LuaImplementation.Host;

    /// <summary>Added to an existing table instead of making a new one (e.g. "math"): only its new members are listed here.</summary>
    public bool Extends { get; init; }
}

/// <summary>
/// A kind of value scripts hold (e.g. <c>Tween</c>, <c>InputAction</c>): on a class whose instances the host hands out
/// as handles. Its [LuaFunction] instance methods are methods (<c>value:Method()</c>) and its [LuaProperty] properties
/// are fields (<c>value.Property</c>). A handle is a locked userdata holding a number: when the C# object is gone the
/// handle says so instead of reaching it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, Inherited = false)]
public sealed class LuaTypeAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public string Summary { get; init; } = string.Empty;

    public LuaImplementation Implementation { get; init; } = LuaImplementation.Host;
}

/// <summary>
/// Adds members to a kind of value that already exists in the sandbox (e.g. "GuiElement", "ScriptObject"): on a static
/// class whose [LuaFunction] methods take that value as their first parameter (self).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class LuaExtendsAttribute(string typeName) : Attribute
{
    public string TypeName { get; } = typeName;
}

/// <summary>A function (on a module) or method (on a type). The C# method name is the Lua name unless <see cref="Name"/> is given.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class LuaFunctionAttribute : Attribute
{
    public LuaFunctionAttribute()
    {
    }

    public LuaFunctionAttribute(string summary)
    {
        Summary = summary;
    }

    public string? Name { get; init; }

    public string Summary { get; init; } = string.Empty;

    /// <summary>What a script gets back, in words (the types come from the C# signature).</summary>
    public string Returns { get; init; } = string.Empty;

    /// <summary>The documented result types when the C# type cannot say them (Lua-implemented members), comma-separated.</summary>
    public string? ReturnTypes { get; init; }

    /// <summary>Where it is implemented (default: as its table).</summary>
    public LuaImplementation? ImplementedIn { get; init; }
}

/// <summary>
/// A field of a module or type. Read-only when it has no public setter or <see cref="ReadOnly"/> is set. On the GUI
/// element classes it is also what the GUI editor's inspector shows (<see cref="Category"/> groups it there).
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class LuaPropertyAttribute : Attribute
{
    public LuaPropertyAttribute()
    {
    }

    public LuaPropertyAttribute(string summary)
    {
        Summary = summary;
    }

    /// <summary>Where it is implemented (default: as its table). Lua: the sandbox implements it (documented here only).</summary>
    public LuaImplementation? ImplementedIn { get; init; }

    /// <summary>The documented Lua type when the C# type cannot say it.</summary>
    public string? Type { get; init; }

    public string? Name { get; init; }

    public string Summary { get; init; } = string.Empty;

    public bool ReadOnly { get; init; }

    /// <summary>The inspector group (GUI elements): "Layout", "Appearance", "Text", "Behavior", ...</summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>Lowest accepted number (inclusive); NaN: none.</summary>
    public double Min { get; init; } = double.NaN;

    /// <summary>Highest accepted number (inclusive); NaN: none.</summary>
    public double Max { get; init; } = double.NaN;

    /// <summary>Not offered to the GUI editor's inspector (still a Lua property).</summary>
    public bool HideInInspector { get; init; }

    /// <summary>Whether <c>Tween</c> can animate it (numbers, colours, vectors and Dim2 values).</summary>
    public bool Tweenable { get; init; }
}

/// <summary>
/// A property of an extended value kind, read by a static method of a [LuaExtends] class: <c>static T Get(Self self)</c>.
/// Pair it with [LuaSetter] of the same name to make it writable.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class LuaGetterAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public string Summary { get; init; } = string.Empty;

    public string Category { get; init; } = string.Empty;

    public double Min { get; init; } = double.NaN;

    public double Max { get; init; } = double.NaN;

    public bool Tweenable { get; init; }
}

/// <summary>The writer of a [LuaGetter] property: <c>static void Set(Self self, T value)</c>.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class LuaSetterAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>An event: on a method that takes a callback and returns a <c>Connection</c>.</summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class LuaEventAttribute : Attribute
{
    /// <summary>What the callback receives, e.g. "function(value)".</summary>
    public string Callback { get; init; } = "function()";
}

/// <summary>A parameter's description and limits (its name, type and default come from the C# signature).</summary>
[AttributeUsage(AttributeTargets.Parameter, Inherited = false)]
public sealed class LuaParamAttribute(string summary) : Attribute
{
    public string Summary { get; } = summary;

    /// <summary>Lowest accepted number (inclusive); NaN: none.</summary>
    public double Min { get; init; } = double.NaN;

    /// <summary>Highest accepted number (inclusive); NaN: none.</summary>
    public double Max { get; init; } = double.NaN;

    /// <summary>Longest accepted string, in bytes (0: no limit beyond the script memory limit).</summary>
    public int MaxLength { get; init; }

    /// <summary>NaN and infinities are accepted (by default a number must be finite).</summary>
    public bool AllowNonFinite { get; init; }

    /// <summary>The documented Lua type when the C# type cannot say it (Lua-implemented members: "number|Vector3").</summary>
    public string? Type { get; init; }
}

/// <summary>An example for the reference (Lua code, several lines allowed).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class LuaExampleAttribute(string code) : Attribute
{
    public string Code { get; } = code;
}

/// <summary>When the member raises an error, in words (argument errors are listed automatically).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, Inherited = false)]
public sealed class LuaErrorsAttribute(string text) : Attribute
{
    public string Text { get; } = text;
}

/// <summary>The Wisko version a member or module first appeared in (default: the module's, else 1.0.0).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Enum, Inherited = false)]
public sealed class LuaSinceAttribute(string version) : Attribute
{
    public string Version { get; } = version;
}

/// <summary>Still works, but should not be used in new scripts: the reference, the LuaLS definitions and the editor say so.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Property, Inherited = false)]
public sealed class LuaDeprecatedAttribute(string replacement) : Attribute
{
    public string Replacement { get; } = replacement;
}

/// <summary>
/// A C# enum scripts pass and receive as strings (its member names, exact case). Listed in the reference and as
/// <c>Enum.Name</c> tables of those strings, for discoverability.
/// </summary>
[AttributeUsage(AttributeTargets.Enum, Inherited = false)]
public sealed class LuaEnumAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public string Summary { get; init; } = string.Empty;
}

/// <summary>An enum member's description in the reference.</summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
public sealed class LuaEnumValueAttribute(string summary) : Attribute
{
    public string Summary { get; } = summary;
}

/// <summary>
/// Plain data passed by value as a Lua table (e.g. an options table, or a result with several named fields): its public
/// properties are the table's fields. Reading takes the listed fields only (an unknown field is an error, so a typo is
/// not silently ignored); a missing field keeps the C# default.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class LuaStructAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public string Summary { get; init; } = string.Empty;
}

/// <summary>A field of a [LuaStruct] (its description).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class LuaFieldAttribute(string summary) : Attribute
{
    public string Summary { get; } = summary;

    public double Min { get; init; } = double.NaN;

    public double Max { get; init; } = double.NaN;
}
